using QueueSimulator.Core.Enums;
using QueueSimulator.Core.Models;

namespace QueueSimulator.Tests;

public sealed class CoreModelsTests
{
    [Fact]
    public void SimulationConfiguration_ValidMM1_PassesValidation()
    {
        var config = new SimulationConfiguration
        {
            ModelType = QueueingModelType.MM1,
            ServerCount = 1,
            MaxSimulationTime = 50.0
        };

        config.Validate();
    }

    [Theory]
    [InlineData(QueueingModelType.MM1)]
    [InlineData(QueueingModelType.MG1)]
    [InlineData(QueueingModelType.GG1)]
    public void SimulationConfiguration_SingleServerModelWithMultipleServers_Throws(QueueingModelType modelType)
    {
        var config = new SimulationConfiguration
        {
            ModelType = modelType,
            ServerCount = 2,
            MaxSimulationTime = 50.0
        };

        Assert.Throws<ArgumentException>(() => config.Validate());
    }

    [Fact]
    public void SimulationConfiguration_NoTerminationCriteria_Throws()
    {
        var config = new SimulationConfiguration
        {
            MaxSimulationTime = null,
            MaxCustomers = null
        };

        Assert.Throws<ArgumentException>(() => config.Validate());
    }

    [Fact]
    public void Customer_CompleteWithoutPreemption_ComputesWaitingAndTurnaroundTime()
    {
        var customer = new Customer(id: 1, arrivalTime: 2.0, serviceDuration: 5.0);

        customer.StartOrResumeService(4.5);
        customer.Complete(9.5);

        Assert.Equal(CustomerStatus.Completed, customer.Status);
        Assert.Equal(7.5, customer.TurnaroundTime!.Value, precision: 6);
        Assert.Equal(2.5, customer.WaitingTime!.Value, precision: 6);
        Assert.Equal(0.0, customer.RemainingServiceTime, precision: 6);
    }

    [Fact]
    public void Customer_PreemptAndResume_TracksRemainingTimeAndPreemptionCount()
    {
        var customer = new Customer(id: 2, arrivalTime: 1.0, serviceDuration: 6.0, priority: 2);

        customer.StartOrResumeService(1.0);
        customer.Preempt(3.0);

        Assert.Equal(CustomerStatus.Preempted, customer.Status);
        Assert.Equal(4.0, customer.RemainingServiceTime, precision: 6);
        Assert.Equal(1, customer.PreemptionCount);

        customer.StartOrResumeService(5.0);
        customer.Complete(9.0);

        Assert.Equal(8.0, customer.TurnaroundTime!.Value, precision: 6);
        Assert.Equal(2.0, customer.WaitingTime!.Value, precision: 6);
    }

    [Fact]
    public void Server_AssignAndRelease_AccumulatesBusyTime()
    {
        var server = new Server(1);
        var customer = new Customer(1, arrivalTime: 0.0, serviceDuration: 3.5);

        server.AssignCustomer(customer, 1.0);
        Assert.False(server.IsIdle);

        Customer released = server.ReleaseCustomer(4.5);
        Assert.Same(customer, released);
        Assert.True(server.IsIdle);
        Assert.Equal(3.5, server.TotalBusyTime, precision: 6);
    }
}

