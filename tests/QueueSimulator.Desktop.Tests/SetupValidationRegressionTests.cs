using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;
using QueueSimulator.Desktop.ViewModels;
using QueueSimulator.Engine.Analysis;
using QueueSimulator.Engine.Simulation;

namespace QueueSimulator.Desktop.Tests;

public sealed class SetupValidationRegressionTests
{
    [Fact]
    public void SwitchingToExponentialOnlyModelReplacesDistributionAndExplainsTheChange()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.MGC;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Gamma;
        setup.ServiceDistributionEditor.Mean = 4;
        setup.ServiceDistributionEditor.Variance = 2;
        setup.ServiceDistributionEditor.Rate = .25;

        setup.SelectedModelType = QueueingModelType.MMC;

        Assert.Equal(DistributionType.Exponential, setup.ServiceDistributionEditor.DistributionType);
        Assert.Contains(DistributionType.Exponential, setup.ServiceDistributionEditor.AvailableDistributions);
        Assert.DoesNotContain(DistributionType.Gamma, setup.ServiceDistributionEditor.AvailableDistributions);
        Assert.True(setup.IsConfigurationValid);
        Assert.Contains("service distribution was changed to Exponential", setup.ModelInstruction);
        Assert.Contains("Other distribution parameters were retained", setup.ModelInstruction);
        Assert.Equal(4, setup.ServiceDistributionEditor.Mean);
        Assert.Equal(2, setup.ServiceDistributionEditor.Variance);
        Assert.Equal(.25, setup.ServiceDistributionEditor.Rate);

        setup.SelectedModelType = QueueingModelType.MGC;
        Assert.Equal(DistributionType.Exponential, setup.ServiceDistributionEditor.DistributionType);
        Assert.Equal(.25, setup.BuildConfiguration().ServiceDistribution.Rate);
    }

    [Fact]
    public void SwitchingBetweenSchedulingDisciplinesDoesNotChangeModelOrDistribution()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.GGC;
        setup.ArrivalDistributionEditor.DistributionType = DistributionType.Gamma;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Empirical;

        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.SelectedDiscipline = SchedulingDiscipline.FirstComeFirstServed;

        Assert.Equal(QueueingModelType.GGC, setup.SelectedModelType);
        Assert.Equal(DistributionType.Gamma, setup.ArrivalDistributionEditor.DistributionType);
        Assert.Equal(DistributionType.Empirical, setup.ServiceDistributionEditor.DistributionType);
        Assert.True(setup.IsConfigurationValid);
    }

    [Fact]
    public void FCFSDoesNotValidateUnusedPriorityProbabilitiesButPriorityDoes()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.Priority1Probability = .4;
        setup.Priority2Probability = .4;
        setup.Priority3Probability = .4;

        setup.ValidateConfigurationCommand.Execute(null);
        Assert.True(setup.IsConfigurationValid);

        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.ValidateConfigurationCommand.Execute(null);
        Assert.False(setup.IsConfigurationValid);
        Assert.Contains("total of 1", setup.ValidationMessage);
    }

    [Fact]
    public void ManualRowsRunWithInvalidUnusedDistributionsAndPriorityWeightsThenStochasticModeRejectsThem()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.UseManualDataset = true;
        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.ManualCustomers.Add(new ManualCustomerInputRow(1, 0, 2, 1));
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Gamma;
        setup.ServiceDistributionEditor.Mean = double.NaN;
        setup.Priority1Probability = .4;
        setup.Priority2Probability = .4;
        setup.Priority3Probability = .4;

        setup.ValidateConfigurationCommand.Execute(null);
        Assert.True(setup.IsConfigurationValid, setup.ValidationMessage);
        SimulationConfiguration manual = setup.BuildConfiguration();
        Assert.True(double.IsNaN(manual.ServiceDistribution.Mean));

        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        engine.Initialize(manual);
        SimulationStatistics result = engine.RunToCompletion();
        Assert.Equal(1, result.TotalArrivals);
        Assert.Equal(1, result.CompletedCustomers);

        setup.UseManualDataset = false;
        setup.ValidateConfigurationCommand.Execute(null);
        Assert.False(setup.IsConfigurationValid);
        Assert.NotEmpty(setup.ValidationMessage);
    }

    [Fact]
    public void DistributionTimeUnitConversionPreservesGammaErlangAndEmpiricalParameters()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.GGC;
        setup.ArrivalDistributionEditor.DistributionType = DistributionType.Gamma;
        setup.ArrivalDistributionEditor.Mean = 12;
        setup.ArrivalDistributionEditor.Variance = 36;
        setup.ServiceDistributionEditor.DistributionType = DistributionType.Erlang;
        setup.ServiceDistributionEditor.Shape = 3;
        setup.ServiceDistributionEditor.Rate = 2;

        setup.SelectedTimeUnit = Assert.Single(setup.TimeUnits, unit => unit.Name == "Hours");

        Assert.Equal(.2, setup.ArrivalDistributionEditor.Mean, 12);
        Assert.Equal(.01, setup.ArrivalDistributionEditor.Variance, 12);
        Assert.Equal(120, setup.ServiceDistributionEditor.Rate, 12);

        setup.ServiceDistributionEditor.DistributionType = DistributionType.Empirical;
        setup.ServiceDistributionEditor.ObservationsText = "60, 120";
        setup.SelectedTimeUnit = Assert.Single(setup.TimeUnits, unit => unit.Name == "Minutes");
        Assert.Equal("3600, 7200", setup.ServiceDistributionEditor.ObservationsText);
    }

    [Fact]
    public void ManualModeAllowsExplicitServerCountAndRestoresStochasticModelWhenSwitchedBack()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedModelType = QueueingModelType.MMC;
        setup.ServerCount = 4;
        setup.UseManualDataset = true;
        setup.ManualServerCount = 3;
        setup.ManualCustomers.Add(new ManualCustomerInputRow(1, 0, 2, 0));
        SimulationConfiguration manual = setup.BuildConfiguration();
        Assert.Equal(3, manual.ServerCount);
        Assert.Equal(QueueingModelType.MMC, manual.ModelType);

        setup.UseManualDataset = false;
        Assert.Equal(QueueingModelType.MMC, setup.SelectedModelType);
        Assert.Equal(4, setup.ServerCount);
        Assert.True(setup.IsConfigurationValid);
    }

    [Fact]
    public void PriorityProbabilitiesAcceptCultureIndependentDecimalWeightsOnlyWhenTheySumToOne()
    {
        SimulationSetupViewModel setup = CreateSetup();
        setup.SelectedDiscipline = SchedulingDiscipline.PreemptivePriority;
        setup.Priority1Probability = .1;
        setup.Priority2Probability = .2;
        setup.Priority3Probability = .7;
        Assert.True(setup.IsConfigurationValid, setup.ValidationMessage);

        setup.Priority3Probability = .69;
        Assert.False(setup.IsConfigurationValid);
        Assert.Contains("total of 1", setup.ValidationMessage);
    }

    [Fact]
    public void ArrivalAndServiceExponentialLabelsRemainDistinct()
    {
        var arrival = new DistributionEditorViewModel("Arrival", .1, isArrivalDistribution: true);
        var service = new DistributionEditorViewModel("Service", .125);

        Assert.Equal("Exponential (Poisson arrivals)", arrival.DistributionOptions.Single(option => option.Type == DistributionType.Exponential).DisplayName);
        Assert.Equal("Exponential", service.DistributionOptions.Single(option => option.Type == DistributionType.Exponential).DisplayName);
        Assert.Equal(.1, arrival.Rate);
        Assert.Equal(.125, service.Rate);
        Assert.Equal("Preemptive priority", CreateSetup().SchedulingOptions
            .Single(option => option.Discipline == SchedulingDiscipline.PreemptivePriority).DisplayName);
    }

    private static SimulationSetupViewModel CreateSetup()
    {
        var engine = new DiscreteEventSimulationEngine(new SimulationClock(), new FutureEventList(),
            new CustomerQueue(), new ServerPool(), new StatisticsCollector());
        return new SimulationSetupViewModel(engine, new QueueingAnalysisService());
    }
}
