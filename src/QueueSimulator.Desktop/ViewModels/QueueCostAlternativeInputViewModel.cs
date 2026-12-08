using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulator.Core.Enums;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class QueueCostAlternativeInputViewModel : ObservableObject
{
    public IReadOnlyList<QueueingModelOption> AvailableModels { get; } =
    [
        new(QueueingModelType.MM1, "M/M/1"), new(QueueingModelType.MG1, "M/G/1"),
        new(QueueingModelType.GG1, "G/G/1"), new(QueueingModelType.MMC, "M/M/C"),
        new(QueueingModelType.MGC, "M/G/C"), new(QueueingModelType.GGC, "G/G/C")
    ];

    public DistributionEditorViewModel ServiceDistribution { get; }

    [ObservableProperty] private string _name = "Alternative service system";
    [ObservableProperty] private QueueingModelType _modelType = QueueingModelType.MMC;
    [ObservableProperty] private int _serverCount = 2;
    [ObservableProperty] private double _totalOperatingCostPerTimeUnit = 500;

    public QueueCostAlternativeInputViewModel(DistributionEditorViewModel serviceDistribution)
    {
        ServiceDistribution = serviceDistribution ?? throw new ArgumentNullException(nameof(serviceDistribution));
        OnModelTypeChanged(ModelType);
    }

    partial void OnModelTypeChanged(QueueingModelType value)
    {
        bool singleServer = value is QueueingModelType.MM1 or QueueingModelType.MG1 or QueueingModelType.GG1;
        if (singleServer) ServerCount = 1;
        ServiceDistribution.SetAllowed(value is QueueingModelType.MG1 or QueueingModelType.MGC or
            QueueingModelType.GG1 or QueueingModelType.GGC
            ? Enum.GetValues<DistributionType>().Where(type => type != DistributionType.General)
            : [DistributionType.Exponential]);
    }
}

public sealed record QueueCostModeOption(QueueCostMode Mode, string DisplayName);
