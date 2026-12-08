using QueueSimulator.Core.Models;

namespace QueueSimulator.Core.Abstractions;

public interface IGoodnessOfFitService
{
    GoodnessOfFitTestResult Test(GoodnessOfFitTestRequest request);
    IReadOnlyList<double> GenerateIndependentSample(GoodnessOfFitDistribution distribution, int sampleSize, int seed);
}
