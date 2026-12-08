using CommunityToolkit.Mvvm.ComponentModel;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class ManualCustomerInputRow : ObservableObject
{
    [ObservableProperty] private int _id;
    [ObservableProperty] private double _arrivalTime;
    [ObservableProperty] private double _serviceDuration = 1;
    [ObservableProperty] private int _priority = 1;

    public ManualCustomerInputRow() { }

    public ManualCustomerInputRow(int id, double arrival, double service, int priority = 1) =>
        (Id, ArrivalTime, ServiceDuration, Priority) = (id, arrival, service, priority);
}

public sealed record QueueingModelOption(QueueSimulator.Core.Enums.QueueingModelType ModelType, string DisplayName);

public sealed record TimeUnitOption(string Name, double SecondsPerUnit)
{
    public override string ToString() => Name;
}

public sealed record ManualExampleOption(string Name, string Description, int ServerCount,
    QueueSimulator.Core.Enums.QueueingModelType ModelType,
    QueueSimulator.Core.Enums.SchedulingDiscipline Discipline,
    IReadOnlyList<QueueSimulator.Core.Models.ManualCustomerRecord> Customers);
