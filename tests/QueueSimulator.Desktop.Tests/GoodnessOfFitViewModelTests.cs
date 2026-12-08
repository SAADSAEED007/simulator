using System.IO;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop.Tests;

public sealed class GoodnessOfFitViewModelTests
{
    [Fact]
    public void DefaultFiveCategoryCaseCalculatesAndPopulatesDetailedResultsAndChart()
    {
        GoodnessOfFitViewModel vm = CreateViewModel();
        vm.CalculateCommand.Execute(null);

        Assert.NotNull(vm.Result);
        Assert.Equal(2, vm.Result.ChiSquareStatistic, 12);
        Assert.Equal(4, vm.Result.DegreesOfFreedom);
        Assert.NotNull(vm.Result.PValue);
        Assert.Equal(0.7357588823428847, vm.Result.PValue.Value, 12);
        Assert.Equal("Fail to reject the null hypothesis.", vm.Result.Decision);
        Assert.Equal(5, vm.Result.Bins.Count);
        Assert.Equal(2, vm.FrequencySeries.Length);
        Assert.Contains("Valid", vm.StatusMessage);
    }

    [Fact]
    public void ViewModelGeneratesRepeatableIndependentSampleAndExportsDetailedCsv()
    {
        GoodnessOfFitViewModel vm = CreateViewModel();
        vm.SelectedInputMode = Assert.Single(vm.InputModes, option => option.Mode == GoodnessOfFitInputMode.IndependentlyGenerated);
        vm.SampleSizeText = "1000";
        vm.SelectedDistribution = Assert.Single(vm.Distributions, option => option.Type == GoodnessOfFitDistributionType.Exponential);
        vm.RateText = "2";
        vm.CalculateCommand.Execute(null);
        long[] first = vm.Result!.Bins.Select(row => row.ObservedFrequency).ToArray();
        vm.CalculateCommand.Execute(null);
        Assert.Equal(first, vm.Result!.Bins.Select(row => row.ObservedFrequency));
        Assert.Contains(vm.Result.AssumptionsAndWarnings, warning => warning.Contains("separate goodness-of-fit random stream"));

        string path = Path.Combine(Path.GetTempPath(), $"gof-{Guid.NewGuid():N}.csv");
        try
        {
            new GoodnessOfFitCsvExportService().Export(path, vm.Result);
            string[] lines = File.ReadAllLines(path);
            Assert.Equal(vm.Result.Bins.Count + 2, lines.Length);
            Assert.Contains("Theoretical probability,Expected frequency", lines[0]);
            Assert.Contains("Summary", lines[^1]);
            Assert.Contains("N=1000", lines[^1]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ViewModelRunsKolmogorovSmirnovModeAndShowsContinuousResult()
    {
        GoodnessOfFitViewModel vm = CreateViewModel();
        vm.SelectedTestMode = Assert.Single(vm.TestModes, option => option.Mode == GoodnessOfFitTestMode.KolmogorovSmirnov);
        vm.SelectedDistribution = Assert.Single(vm.Distributions, option => option.Type == GoodnessOfFitDistributionType.Uniform);
        vm.SelectedInputMode = Assert.Single(vm.InputModes, option => option.Mode == GoodnessOfFitInputMode.RawObservations);
        vm.ObservationsText = ".1,.3,.5,.7,.9";

        vm.CalculateCommand.Execute(null);

        Assert.Null(vm.Result);
        Assert.NotNull(vm.KsResult);
        Assert.Equal(.1, vm.KsResult!.Statistic, 12);
        Assert.Equal(1, vm.KsResult.PValue!.Value, 12);
        Assert.True(vm.HasKsResult);
        Assert.True(vm.HasKsPoints);
        Assert.False(vm.HasChiSquareResult);
        Assert.False(vm.HasBootstrapCalibration);
        Assert.Equal(4, vm.KsSeries.Length);
        Assert.Equal(5, vm.KsCalculationRows.Count);
        Assert.All(vm.KsCalculationRows, row =>
        {
            Assert.True(row.IsDPlusMaximum);
            Assert.True(row.IsDMinusMaximum);
        });
        Assert.Single(vm.KsSeries.OfType<LiveChartsCore.SkiaSharpView.LineSeries<LiveChartsCore.Defaults.ObservablePoint>>(),
            series => series.Name == "D+ maximum");
        Assert.Single(vm.KsSeries.OfType<LiveChartsCore.SkiaSharpView.LineSeries<LiveChartsCore.Defaults.ObservablePoint>>(),
            series => series.Name == "D− maximum");
        Assert.Contains(vm.KsResult.AssumptionsAndWarnings, warning => warning.Contains("IID", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Fail to reject", vm.StatusMessage);
    }

    [Fact]
    public void EstimatedNormalKsShowsBootstrapCalibrationSummary()
    {
        GoodnessOfFitViewModel vm = CreateViewModel();
        vm.SelectedTestMode = Assert.Single(vm.TestModes, option => option.Mode == GoodnessOfFitTestMode.KolmogorovSmirnov);
        vm.SelectedDistribution = Assert.Single(vm.Distributions, option => option.Type == GoodnessOfFitDistributionType.Normal);
        vm.SelectedInputMode = Assert.Single(vm.InputModes, option => option.Mode == GoodnessOfFitInputMode.RawObservations);
        vm.ParameterMode = GoodnessOfFitParameterMode.EstimatedFromSample;
        vm.BootstrapReplicationsText = "99";
        vm.ObservationsText = "-1.8,-1.2,-0.9,-0.5,-0.2,0.1,0.2,0.4,0.7,1.1,1.4,2.2";

        vm.CalculateCommand.Execute(null);

        Assert.NotNull(vm.KsResult);
        Assert.True(vm.HasBootstrapCalibration);
        Assert.Equal(99, vm.KsResult!.BootstrapReplications);
        Assert.NotNull(vm.KsResult.MonteCarloStandardError);
        Assert.True(double.IsFinite(vm.KsResult.MonteCarloStandardError.Value));
        Assert.Contains("refitted", vm.KsResult.Method, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(vm.KsResult.RejectNullHypothesis);

        string path = Path.Combine(Path.GetTempPath(), $"ks-bootstrap-{Guid.NewGuid():N}.csv");
        try
        {
            new GoodnessOfFitCsvExportService().Export(path, vm.KsResult);
            using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(path)
            {
                TextFieldType = Microsoft.VisualBasic.FileIO.FieldType.Delimited,
                HasFieldsEnclosedInQuotes = true
            };
            parser.SetDelimiters(",");
            string[] header = parser.ReadFields()!;
            string[] summary = [];
            while (!parser.EndOfData) summary = parser.ReadFields()!;
            Dictionary<string, string> fields = header.Select((name, index) => (name, index))
                .ToDictionary(item => item.name, item => summary[item.index]);
            Assert.Equal("99", fields["Bootstrap replications"]);
            Assert.True(double.IsFinite(double.Parse(fields["Monte Carlo standard error"], System.Globalization.CultureInfo.InvariantCulture)));
            Assert.Contains("refitted", fields["Method"], StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Normal", fields["Distribution"]);
            Assert.Contains("standard deviation=", fields["Parameters"]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void KolmogorovSmirnovCsvExportsEveryPointAndSummaryInvariantly()
    {
        GoodnessOfFitViewModel vm = CreateViewModel();
        vm.SelectedTestMode = Assert.Single(vm.TestModes, option => option.Mode == GoodnessOfFitTestMode.KolmogorovSmirnov);
        vm.SelectedDistribution = Assert.Single(vm.Distributions, option => option.Type == GoodnessOfFitDistributionType.Uniform);
        vm.SelectedInputMode = Assert.Single(vm.InputModes, option => option.Mode == GoodnessOfFitInputMode.RawObservations);
        vm.ObservationsText = ".1,.3,.5,.7,.9";
        vm.CalculateCommand.Execute(null);
        string path = Path.Combine(Path.GetTempPath(), $"ks-{Guid.NewGuid():N}.csv");
        var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            new GoodnessOfFitCsvExportService().Export(path, vm.KsResult!);
            using var parser = new Microsoft.VisualBasic.FileIO.TextFieldParser(path)
            {
                TextFieldType = Microsoft.VisualBasic.FileIO.FieldType.Delimited,
                HasFieldsEnclosedInQuotes = true
            };
            parser.SetDelimiters(",");
            string[] header = parser.ReadFields()!;
            string[][] records = [];
            while (!parser.EndOfData) records = [.. records, parser.ReadFields()!];
            Assert.Equal(7, records.Length + 1);
            Assert.Equal(header.Length, records[0].Length);
            Dictionary<string, string> first = header.Select((name, index) => (name, index))
                .ToDictionary(item => item.name, item => records[0][item.index]);
            Assert.Equal("Observation", first["Record"]);
            Assert.Equal("0.1", first["Observation"]);
            Assert.Equal("0.1", first["Theoretical CDF"]);
            Assert.Equal("0.2", first["Empirical CDF at"]);
            Assert.True(bool.Parse(first["D+ maximum"]));
            Assert.True(bool.Parse(first["D- maximum"]));
            Assert.Equal("Uniform", first["Distribution"]);
            Assert.Equal("minimum=0; maximum=1", first["Parameters"]);
            Assert.Equal(1, double.Parse(first["P-value"], System.Globalization.CultureInfo.InvariantCulture));
            Dictionary<string, string> summary = header.Select((name, index) => (name, index))
                .ToDictionary(item => item.name, item => records[^1][item.index]);
            Assert.Equal("Summary", summary["Record"]);
            Assert.Equal("1", summary["P-value"]);
            Assert.Contains("Fail to reject the null hypothesis", summary["Decision"]);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previousCulture;
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static GoodnessOfFitViewModel CreateViewModel()
    {
        ISimulationEngine engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        return new GoodnessOfFitViewModel(new GoodnessOfFitService(new DistributionCdfService()),
            new KolmogorovSmirnovTestService(new DistributionCdfService(), new GoodnessOfFitService(new DistributionCdfService())),
            new DistributionCdfService(),
            engine, new GoodnessOfFitCsvExportService());
    }
}
