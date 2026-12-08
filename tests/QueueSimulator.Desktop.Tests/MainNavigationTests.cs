using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Desktop.Tests;

public sealed class MainNavigationTests
{
    [Fact]
    public void StartsOnSetupAndExposesExactlyFourPrimaryNavigationCommands()
    {
        var navigation = CreateNavigation();
        var viewModel = new MainViewModel(navigation);

        Assert.IsType<SimulationSetupViewModel>(viewModel.CurrentViewModel);
        Assert.True(viewModel.IsSetupCurrent);
        Assert.False(viewModel.IsDashboardCurrent);
        Assert.False(viewModel.IsResultsCurrent);
        Assert.False(viewModel.IsAnalyticsCurrent);
        Assert.NotNull(typeof(MainViewModel).GetProperty(nameof(MainViewModel.NavigateSetupCommand)));
        Assert.NotNull(typeof(MainViewModel).GetProperty(nameof(MainViewModel.NavigateDashboardCommand)));
        Assert.NotNull(typeof(MainViewModel).GetProperty(nameof(MainViewModel.NavigateResultsCommand)));
        Assert.NotNull(typeof(MainViewModel).GetProperty(nameof(MainViewModel.NavigateAnalyticsCommand)));
        Assert.Null(typeof(MainViewModel).GetProperty("NavigateCostAnalysisCommand"));
        Assert.Null(typeof(MainViewModel).GetProperty("NavigateGoodnessOfFitCommand"));
    }

    [Fact]
    public void PrimaryNavigationCommandsUpdateCurrentPageSelection()
    {
        var viewModel = new MainViewModel(CreateNavigation());

        viewModel.NavigateDashboardCommand.Execute(null);
        Assert.True(viewModel.IsDashboardCurrent);
        viewModel.NavigateResultsCommand.Execute(null);
        Assert.True(viewModel.IsResultsCurrent);
        viewModel.NavigateAnalyticsCommand.Execute(null);
        Assert.True(viewModel.IsAnalyticsCurrent);
        viewModel.NavigateSetupCommand.Execute(null);
        Assert.True(viewModel.IsSetupCurrent);
    }

    private static TestNavigationService CreateNavigation()
    {
        var engine = new DiscreteEventSimulationEngine(
            new SimulationClock(), new FutureEventList(), new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        var analysis = new QueueingAnalysisService();
        var visualization = new SimulationVisualizationDataService();
        var csv = new CsvExportService();
        return new TestNavigationService(type => type == typeof(SimulationSetupViewModel)
            ? new SimulationSetupViewModel(engine, analysis)
            : type == typeof(DashboardViewModel)
                ? new DashboardViewModel(engine)
                : type == typeof(ResultsViewModel)
                    ? new ResultsViewModel(engine, csv)
                    : type == typeof(AnalyticsViewModel)
                        ? new AnalyticsViewModel(engine, visualization, analysis)
                        : throw new InvalidOperationException($"Unexpected navigable view model {type.Name}."));
    }

    private sealed class TestNavigationService(Func<Type, ObservableObject> factory) : INavigationService
    {
        public ObservableObject CurrentViewModel { get; private set; } = null!;
        public event Action? CurrentViewModelChanged;

        public void NavigateTo<TViewModel>() where TViewModel : ObservableObject
        {
            CurrentViewModel = factory(typeof(TViewModel));
            CurrentViewModelChanged?.Invoke();
        }
    }
}
