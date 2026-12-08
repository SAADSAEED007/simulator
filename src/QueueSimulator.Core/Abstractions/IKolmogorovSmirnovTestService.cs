using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

public interface IKolmogorovSmirnovTestService
{
    Task<KolmogorovSmirnovTestResult> TestAsync(
        KolmogorovSmirnovTestRequest request,
        CancellationToken cancellationToken = default,
        IProgress<KolmogorovSmirnovBootstrapProgress>? progress = null);
}
