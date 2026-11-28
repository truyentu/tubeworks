using System;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Pipes;
using System.Threading;
using System.Threading.Tasks;
using Tube.Contracts;
using Tube.Transport;

namespace Tube.Client
{
    public sealed class TubeClient : IDisposable
    {
        private readonly WorkerProcess worker;
        private readonly NamedPipeClientStream pipe;
        private readonly WorkerOptions options;
        private readonly SemaphoreSlim requests = new SemaphoreSlim(1, 1);
        private readonly ConcurrentDictionary<string, string> identities = new ConcurrentDictionary<string, string>();
        private int disposed;
        public WorkerCapabilities Capabilities { get; private set; }
        public int WorkerProcessId => worker.ProcessId;
        private TubeClient(WorkerOptions options)
        {
            this.options = new WorkerOptions
            {
                WorkerPath = options.WorkerPath,
                DotnetRoot = options.DotnetRoot,
                SessionDirectory = options.SessionDirectory,
                RequestTimeoutMs = options.RequestTimeoutMs,
                MaxJobsPerSession = options.MaxJobsPerSession
            };
            worker = new WorkerProcess(this.options);
            pipe = new NamedPipeClientStream(".", worker.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        }
        public static async Task<TubeClient> StartAsync(WorkerOptions options, CancellationToken cancellation = default)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            var client = new TubeClient(options);
            try
            {
                await client.pipe.ConnectAsync(client.options.RequestTimeoutMs, cancellation).ConfigureAwait(false);
                client.Capabilities = await client.RequestAsync<WorkerCapabilities>("GetCapabilities", null, null, cancellation).ConfigureAwait(false);
                if (client.Capabilities.ProtocolMajor != 1) throw new ProtocolException("ProtocolVersionMismatch", "Worker capabilities use an incompatible protocol.");
                return client;
            }
            catch { client.Dispose(); throw; }
        }
        public async Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default)
        {
            request.Validate(); var id = Guid.NewGuid().ToString("N");
            var status = await RequestAsync<JobStatus>("SubmitJob", id, JsonCodec.Serialize(request), cancellation).ConfigureAwait(false);
            VerifyIdentity(id, request.InputSha256, status.JobId, status.InputSha256);
            identities[id] = request.InputSha256;
            return status;
        }
        public async Task<JobStatus> GetStatusAsync(string id, CancellationToken cancellation = default)
        {
            var expected = HashFor(id);
            var status = await RequestAsync<JobStatus>("GetStatus", id, null, cancellation).ConfigureAwait(false);
            VerifyIdentity(id, expected, status.JobId, status.InputSha256); return status;
        }
        public async Task<JobStatus> CancelAsync(string id, CancellationToken cancellation = default)
        {
            var expected = HashFor(id);
            var status = await RequestAsync<JobStatus>("CancelJob", id, null, cancellation).ConfigureAwait(false);
            VerifyIdentity(id, expected, status.JobId, status.InputSha256); return status;
        }
        public async Task<JobResult> GetResultAsync(string id, CancellationToken cancellation = default)
        {
            var expected = HashFor(id);
            var result = await RequestAsync<JobResult>("GetResult", id, null, cancellation).ConfigureAwait(false);
            VerifyIdentity(id, expected, result.JobId, result.InputSha256);
            if (!JobStates.IsTerminal(result.State)) throw new ProtocolException("InvalidJobState", "Result state is not terminal.");
            if (result.ReportPath != null && !string.Equals(Path.GetFullPath(result.ReportPath), Path.Combine(Path.GetFullPath(options.SessionDirectory), id, "report.json"), StringComparison.OrdinalIgnoreCase)) throw new ProtocolException("InvalidArtifactPath", "Worker report is outside this session/job directory.");
            return result;
        }
        private async Task<T> RequestAsync<T>(string operation, string id, string payload, CancellationToken cancellation)
        {
            if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(TubeClient));
            await requests.WaitAsync(cancellation).ConfigureAwait(false);
            bool responseValidated = false;
            bool timedOut = false;
            bool wireTouched = false;
            try
            {
                if (Volatile.Read(ref disposed) != 0) throw new ObjectDisposedException(nameof(TubeClient));
                cancellation.ThrowIfCancellationRequested();
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation))
                {
                    timeout.CancelAfter(options.RequestTimeoutMs);
                    wireTouched = true;
                    using (timeout.Token.Register(() =>
                    {
                        if (!cancellation.IsCancellationRequested)
                            timedOut = true;
                        pipe.Dispose();
                    }))
                    {
                        var request = new ProtocolEnvelope { RequestId = Guid.NewGuid().ToString("N"), JobId = id, Operation = operation, PayloadJson = payload };
                        request.Validate();
                        await FrameCodec.WriteAsync(pipe, JsonCodec.Serialize(request), timeout.Token).ConfigureAwait(false);
                        var response = JsonCodec.Deserialize<ProtocolEnvelope>(await FrameCodec.ReadAsync(pipe, timeout.Token).ConfigureAwait(false));
                        response.Validate(); response.ValidateReplyTo(request);
                        responseValidated = true;
                        if (response.Error != null) throw new ProtocolException(response.Error.Code, response.Error.Message);
                        return JsonCodec.Deserialize<T>(response.PayloadJson);
                    }
                }
            }
            catch (Exception error) when (timedOut && !cancellation.IsCancellationRequested && (error is IOException || error is ObjectDisposedException || error is OperationCanceledException))
            {
                Dispose();
                throw new ProtocolException("RequestTimeout", "Worker IPC request exceeded timeout; session closed.", error);
            }
            catch (IOException error) { Dispose(); throw new ProtocolException("WorkerDisconnected", "Worker pipe closed; start a new session before retrying.", error); }
            catch (OperationCanceledException) { if (wireTouched) Dispose(); throw; }
            catch (ObjectDisposedException) { Dispose(); throw; }
            catch (ProtocolException) { if (!responseValidated) Dispose(); throw; }
            finally { requests.Release(); }
        }
        private string HashFor(string id) { if (id == null || !identities.TryGetValue(id, out var hash)) throw new ProtocolException("UnknownJobIdentity", "This job does not belong to the client session."); return hash; }
        private static void VerifyIdentity(string expectedId, string expectedHash, string actualId, string actualHash)
        {
            if (expectedId != actualId || !string.Equals(expectedHash, actualHash, StringComparison.OrdinalIgnoreCase)) throw new ProtocolException("JobIdentityMismatch", "Worker result is stale or belongs to a different input.");
        }
        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            pipe.Dispose(); worker.Dispose();
        }
        public Task StopAsync() => Task.Run(() => Dispose());
    }
}
