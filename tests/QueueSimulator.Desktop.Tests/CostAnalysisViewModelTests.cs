using System.Globalization;
using System.IO;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop.Tests;

public sealed class CostAnalysisViewModelTests
{
    [Fact]
    public void DefaultHelpDeskCalculationDisplaysBoundedRecommendationAndAlternatives()
    {
        CostAnalysisViewModel viewModel = CreateViewModel();

        viewModel.CalculateCommand.Execute(null);

        Assert.Equal(5, viewModel.CandidateResults.Count);
        Assert.Equal(2, Assert.Single(viewModel.Optimization!.MinimumCostServerCounts));
        QueueCostCandidateResult two = Assert.Single(viewModel.CandidateResults, row => row.ServerCount == 2);
        Assert.NotNull(two.MeanQueueLength);
        Assert.Equal(16d / 105, two.MeanQueueLength.Value, 11);
        Assert.NotNull(two.TotalCostRate);
        Assert.Equal(500 + 1000 * 16d / 105, two.TotalCostRate.Value, 10);
        Assert.Equal(2, viewModel.CostSeries.Length);
        Assert.Contains("bounded search", viewModel.ScopeDescription, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not a global optimum", viewModel.ScopeDescription, StringComparison.OrdinalIgnoreCase);

        viewModel.AddAlternativeCommand.Execute(null);
        Assert.Single(viewModel.Alternatives);
        viewModel.Alternatives[0].Name = "Gamma station";
        viewModel.Alternatives[0].ModelType = QueueingModelType.MGC;
        viewModel.Alternatives[0].ServerCount = 2;
        viewModel.Alternatives[0].ServiceDistribution.DistributionType = DistributionType.Gamma;
        viewModel.Alternatives[0].ServiceDistribution.Mean = .1;
        viewModel.Alternatives[0].ServiceDistribution.Variance = .0025;

        viewModel.CalculateCommand.Execute(null);

        QueueCostAlternativeResult alternative = Assert.Single(viewModel.AlternativeResults);
        Assert.Equal("Gamma station", alternative.Name);
        Assert.Equal(AnalysisValueStatus.Approximate, alternative.Classification);
        Assert.NotNull(alternative.TotalCostRate);
    }

    [Fact]
    public void RecalculationClearsObservedCostFromPreviousInputs()
    {
        CostAnalysisViewModel viewModel = CreateViewModel();

        viewModel.CalculateObservedCostCommand.Execute(null);

        // The command requires a completed simulation, so the first call is
        // expected to leave no observed result. This assertion also documents
        // the initial state before a later theoretical recalculation.
        Assert.Null(viewModel.ObservedCost);

        // Seed the property through the public observable-object surface to
        // model an earlier successful observed-cost calculation.
        viewModel.ObservedCost = new ObservedQueueCostResult(
            10, 20, 50, 5000, 20000, 50000, 20000, 25000, 2500, "CU", "Hours");

        viewModel.CalculateCommand.Execute(null);

        Assert.Null(viewModel.ObservedCost);
    }

    [Fact]
    public void CsvExportUsesInvariantCultureAndQuotesFields()
    {
        QueueCostCandidateResult candidate = new(2, .4, QueueStabilityStatus.Stable,
            .1523809523809524, .2523809523809524, 16d / 105, .9523809523809523,
            500, 152.3809523809524, 652.3809523809524, AnalysisValueStatus.Exact,
            true, "Erlang-C", ["warn, with comma"]);
        var optimization = new QueueCostOptimizationResult(
            new QueueCostParameters(QueueCostMode.QueueWaiting, 250, 1000, 0, "CU", "Hours"),
            [candidate], candidate.TotalCostRate, [2], "bounded range 1..5", "C=2");
        var observed = new ObservedQueueCostResult(10, 20, 50, 5000, 20000, 50000,
            20000, 25000, 2500, "CU", "Hours");
        string path = Path.Combine(Path.GetTempPath(), $"queue-cost-{Guid.NewGuid():N}.csv");
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            new QueueCostCsvExportService().Export(path, optimization, [], observed);
            string[] rows = File.ReadAllLines(path);

            Assert.Equal(3, rows.Length);
            Assert.Contains("0.152380952", rows[1]);
            Assert.DoesNotContain("0,152380952", rows[1]);
            Assert.Contains("\"warn, with comma\"", rows[1]);
            Assert.Contains("\"CU\",\"Hours\"", rows[1]);
            Assert.Contains("Observation duration,Queue area,System area", rows[0]);
            Assert.EndsWith(",10,20,50,5000,20000,50000,20000,25000,2500", rows[2]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static CostAnalysisViewModel CreateViewModel()
    {
        ISimulationEngine engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        var setup = new SimulationSetupViewModel(engine, new QueueingAnalysisService());
        return new CostAnalysisViewModel(setup,
            new QueueingCostAnalysisService(new QueueingAnalysisService()), engine,
            new QueueCostCsvExportService());
    }
}
