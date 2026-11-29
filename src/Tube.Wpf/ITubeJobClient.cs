using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Tube.Client;
using Tube.Contracts;

namespace Tube.Wpf
{
    public interface ITubeJobClient : IDisposable
    {
        string SessionDirectory { get; }
        int WorkerProcessId { get; }
        WorkerCapabilities Capabilities { get; }
        Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default);
        Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default);
        Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default);
        Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default);
    }

    public interface ITubeSessionFactory
    {
        Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default);
    }

    public sealed class TubeClientSessionFactory : ITubeSessionFactory
    {
        private readonly Func<WorkerOptions> _optionsProvider;

        public TubeClientSessionFactory(WorkerOptions baseOptions)
        {
            if (baseOptions == null) throw new ArgumentNullException(nameof(baseOptions));
            _optionsProvider = () => new WorkerOptions
            {
                WorkerPath = baseOptions.WorkerPath,
                DotnetRoot = baseOptions.DotnetRoot,
                SessionDirectory = Path.Combine(baseOptions.SessionDirectory, "session-" + Guid.NewGuid().ToString("N").Substring(0, 12)),
                RequestTimeoutMs = baseOptions.RequestTimeoutMs > 0 ? baseOptions.RequestTimeoutMs : 30000,
                MaxJobsPerSession = baseOptions.MaxJobsPerSession > 0 ? baseOptions.MaxJobsPerSession : 64
            };
        }

        public TubeClientSessionFactory(Func<WorkerOptions> optionsProvider)
        {
            _optionsProvider = optionsProvider ?? throw new ArgumentNullException(nameof(optionsProvider));
        }

        public async Task<ITubeJobClient> StartClientAsync(CancellationToken cancellation = default)
        {
            var options = _optionsProvider();
            Directory.CreateDirectory(options.SessionDirectory);
            var client = await TubeClient.StartAsync(options, cancellation).ConfigureAwait(false);
            return new TubeJobClientAdapter(client, options.SessionDirectory);
        }

        private sealed class TubeJobClientAdapter : ITubeJobClient
        {
            private readonly TubeClient _inner;
            public string SessionDirectory { get; }
            public int WorkerProcessId => _inner.WorkerProcessId;
            public WorkerCapabilities Capabilities => _inner.Capabilities;

            public TubeJobClientAdapter(TubeClient inner, string sessionDirectory)
            {
                _inner = inner;
                SessionDirectory = Path.GetFullPath(sessionDirectory);
            }

            public Task<JobStatus> SubmitAsync(JobRequest request, CancellationToken cancellation = default) =>
                _inner.SubmitAsync(request, cancellation);

            public Task<JobStatus> GetStatusAsync(string jobId, CancellationToken cancellation = default) =>
                _inner.GetStatusAsync(jobId, cancellation);

            public Task<JobStatus> CancelAsync(string jobId, CancellationToken cancellation = default) =>
                _inner.CancelAsync(jobId, cancellation);

            public Task<JobResult> GetResultAsync(string jobId, CancellationToken cancellation = default) =>
                _inner.GetResultAsync(jobId, cancellation);

            public void Dispose() => _inner.Dispose();
        }
    }

    public enum StraightViewportDisplayMode
    {
        SingleTube = 0,
        BomRack = 1
    }

    public sealed class StraightRackItem
    {
        public int RepresentativeSolidIndex { get; set; }
        public string BomGroupId { get; set; }
        public string CleanPartName { get; set; }
        public int Quantity { get; set; }
        public string HeaderText { get; set; }
        public PreviewArtifact Artifact { get; set; }
    }

    public sealed class JobPreparationPackage
    {
        public string JobId { get; set; }
        public string InputPath { get; set; }
        public string InputSha256 { get; set; }
        public int? AssemblySolidIndex { get; set; }
        public string OutputStepPath { get; set; }
        public string OutputStepSha256 { get; set; }
        public string StartEndId { get; set; }
        public double AngularOffsetDegrees { get; set; }
        public double OuterDiameterMm { get; set; }
        public double InnerDiameterMm { get; set; }
        public bool IsSolidCoreOrigin { get; set; }
        public double? AssumedWallThicknessMm { get; set; }
        public double DevelopedLengthMm { get; set; }
        public string CertificationStatus { get; set; }
        public double? ComposedErrorUpperBoundMm { get; set; }
        public int AdoptedFaceCount { get; set; }
        public int TotalEvaluatedFaceCount { get; set; }
        public YbcRowDto[] YbcRows { get; set; }
        public string ReportPath { get; set; }
        public string[] Limitations { get; set; }
    }
}
