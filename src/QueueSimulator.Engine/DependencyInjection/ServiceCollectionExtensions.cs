using Microsoft.Extensions.DependencyInjection;
using QueueSimulator.Core.Abstractions;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;
using QueueSimulator.Engine.Visualization;

namespace QueueSimulator.Engine.DependencyInjection;

/// <summary>
/// Dependency injection registration helpers for the simulation engine.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddQueueSimulatorEngine(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddTransient<ISimulationClock, SimulationClock>();
        services.AddTransient<IFutureEventList, FutureEventList>();
        services.AddTransient<ICustomerQueue>(_ => new CustomerQueue());
        services.AddTransient<IServerPool, ServerPool>();
        services.AddTransient<IStatisticsCollector, StatisticsCollector>();
        services.AddTransient<ISimulationEngine, DiscreteEventSimulationEngine>();
        services.AddSingleton<IQueueingAnalysisService, QueueingAnalysisService>();
        services.AddSingleton<IQueueingCostAnalysisService, QueueingCostAnalysisService>();
        services.AddSingleton<IDistributionCdfService, DistributionCdfService>();
        services.AddSingleton<IGoodnessOfFitService, GoodnessOfFitService>();
        services.AddSingleton<IKolmogorovSmirnovTestService, KolmogorovSmirnovTestService>();
        services.AddSingleton<ISimulationVisualizationDataService, SimulationVisualizationDataService>();

        return services;
    }
}

