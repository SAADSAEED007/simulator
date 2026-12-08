using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using QueueSimulator.Desktop.ViewModels;

namespace QueueSimulator.Desktop.Views;

public partial class SimulationSetupView : UserControl
{
    private SimulationSetupViewModel? _setup;

    public SimulationSetupView()
    {
        InitializeComponent();
    }

    private void Setup_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_setup is not null) _setup.PropertyChanged -= Setup_PropertyChanged;
        _setup = e.NewValue as SimulationSetupViewModel;
        if (_setup is not null) _setup.PropertyChanged += Setup_PropertyChanged;
        UpdatePriorityColumn();
        UpdateManualColumnHeaders();
    }

    private void Setup_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SimulationSetupViewModel.ShowPriorityInputs) or nameof(SimulationSetupViewModel.SelectedDiscipline))
            UpdatePriorityColumn();
        if (e.PropertyName is nameof(SimulationSetupViewModel.SelectedTimeUnit) or nameof(SimulationSetupViewModel.ArrivalTimeColumnHeader) or nameof(SimulationSetupViewModel.ServiceDurationColumnHeader))
            UpdateManualColumnHeaders();
    }

    private void UpdatePriorityColumn()
    {
        if (FindName("ManualCustomersGrid") is not DataGrid grid || grid.Columns.Count < 4) return;
        grid.Columns[3].Visibility = _setup?.ShowPriorityInputs == true ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
    }

    private void UpdateManualColumnHeaders()
    {
        if (FindName("ManualCustomersGrid") is not DataGrid grid || grid.Columns.Count < 3 || _setup is null) return;
        grid.Columns[1].Header = _setup.ArrivalTimeColumnHeader;
        grid.Columns[2].Header = _setup.ServiceDurationColumnHeader;
    }

    private void PrepareSimulation_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        if (FindName("ManualCustomersGrid") is DataGrid grid)
        {
            bool cellCommitted = grid.CommitEdit(DataGridEditingUnit.Cell, true);
            bool rowCommitted = cellCommitted && grid.CommitEdit(DataGridEditingUnit.Row, true);
            if (!cellCommitted || !rowCommitted)
            {
                if (_setup is not null)
                {
                    _setup.IsConfigurationValid = false;
                    _setup.ValidationMessage = "Finish correcting the current customer cell before preparing the simulation.";
                }
                e.Handled = true;
                return;
            }
        }
        if (HasInvalidInput(this))
        {
            if (_setup is not null)
            {
                _setup.IsConfigurationValid = false;
                _setup.ValidationMessage = "Correct the invalid input before preparing the simulation.";
            }
            e.Handled = true;
            return;
        }
        _setup?.InitializeSimulationCommand.Execute(null);
        e.Handled = true;
    }

    private static bool HasInvalidInput(DependencyObject parent)
    {
        if (Validation.GetHasError(parent)) return true;
        int count = VisualTreeHelper.GetChildrenCount(parent);
        for (int index = 0; index < count; index++)
        {
            if (HasInvalidInput(VisualTreeHelper.GetChild(parent, index))) return true;
        }
        return false;
    }
}

