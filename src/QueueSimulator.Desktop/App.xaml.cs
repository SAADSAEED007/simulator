using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.DependencyInjection;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        MainWindow mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddQueueSimulatorEngine();

        // Share a single active engine instance across desktop views.
        services.AddSingleton<ISimulationEngine, DiscreteEventSimulationEngine>();

        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<SimulationRunStatus>();
        services.AddSingleton<CsvExportService>();
        services.AddSingleton<QueueCostCsvExportService>();
        services.AddSingleton<GoodnessOfFitCsvExportService>();

        services.AddSingleton<MainViewModel>();
        services.AddSingleton<DashboardViewModel>();
        services.AddTransient<SimulationSetupViewModel>();
        services.AddTransient<AnalyticsViewModel>();
        services.AddTransient<ResultsViewModel>();
        services.AddTransient<CostAnalysisViewModel>();
        services.AddTransient<GoodnessOfFitViewModel>();

        services.AddSingleton<MainWindow>();
    }
}
