using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using QueueSimulator.Desktop.Services;
using QueueSimulator.Desktop.ViewModels;

namespace QueueSimulator.Desktop;

public partial class MainWindow : Window
{
    private readonly SimulationRunStatus _runStatus;
    private bool _closeAfterRunStops;

    public MainWindow(MainViewModel viewModel, SimulationRunStatus runStatus)
    {
        InitializeComponent();
        DataContext = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        _runStatus = runStatus ?? throw new ArgumentNullException(nameof(runStatus));
        Closing += OnClosing;
        _runStatus.ActiveStateChanged += OnRunActiveStateChanged;
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_runStatus.IsActive) return;
        MessageBoxResult choice = MessageBox.Show(
            "A simulation is running. Stop after the current event and close QueueSimulator? The partial results will not be saved.",
            "Simulation in progress", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (choice != MessageBoxResult.Yes)
        {
            e.Cancel = true;
            return;
        }

        e.Cancel = true;
        _closeAfterRunStops = true;
        _runStatus.RequestShutdownStop();
        if (!_runStatus.IsActive) Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.Background);
    }

    private void OnRunActiveStateChanged()
    {
        if (_closeAfterRunStops && !_runStatus.IsActive)
            Dispatcher.BeginInvoke(new Action(Close), DispatcherPriority.Background);
    }
}
