using System;
using System.IO;
using System.IO.Pipes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Tube.Contracts;
using Tube.Transport;

namespace Tube.Worker
{
    internal static class PipeServer
    {
        internal static async Task RunAsync(string name, JobCoordinator jobs)
        {
            if (!Regex.IsMatch(name, "^TubeWorks_[a-f0-9]{32}$")) throw new ProtocolException("InvalidPipeName", "Expected a unique TubeWorks session pipe name.");
            using (var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
            {
                using (var connectTimeout = new CancellationTokenSource(30000)) await pipe.WaitForConnectionAsync(connectTimeout.Token).ConfigureAwait(false);
                bool handshake = false;
                while (pipe.IsConnected)
                {
                    string body;
                    try { body = await FrameCodec.ReadAsync(pipe).ConfigureAwait(false); }
                    catch (EndOfStreamException) { break; }
                    var request = JsonCodec.Deserialize<ProtocolEnvelope>(body);
                    var response = new ProtocolEnvelope { RequestId = request.RequestId, Operation = request.Operation, JobId = request.JobId };
                    try
                    {
                        request.Validate();
                        if (!handshake && request.Operation != "GetCapabilities") throw new ProtocolException("HandshakeRequired", "GetCapabilities must be the first request.");
                        switch (request.Operation)
                        {
                            case "GetCapabilities": response.PayloadJson = JsonCodec.Serialize(Program.Capabilities()); handshake = true; break;
                            case "SubmitJob": response.PayloadJson = JsonCodec.Serialize(jobs.Submit(request.JobId, JsonCodec.Deserialize<JobRequest>(request.PayloadJson))); break;
                            case "GetStatus": response.PayloadJson = JsonCodec.Serialize(jobs.GetStatus(request.JobId)); break;
                            case "CancelJob": response.PayloadJson = JsonCodec.Serialize(jobs.Cancel(request.JobId)); break;
                            case "GetResult": response.PayloadJson = JsonCodec.Serialize(jobs.GetResult(request.JobId)); break;
                        }
                    }
                    catch (ProtocolException error) { response.Error = new JobError { Code = error.Code, Message = error.Message, RequestId = request.RequestId, JobId = request.JobId }; }
                    await FrameCodec.WriteAsync(pipe, JsonCodec.Serialize(response)).ConfigureAwait(false);
                }
            }
        }
    }
}
