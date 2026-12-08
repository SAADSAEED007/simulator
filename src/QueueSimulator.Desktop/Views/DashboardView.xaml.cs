using System.Windows.Controls;
using System.ComponentModel;
using System.Windows;
using QueueSimulator.Desktop.ViewModels;

namespace QueueSimulator.Desktop.Views;

public partial class DashboardView : UserControl
{
    private DashboardViewModel? _viewModel;
    private bool _isLoaded;

    public DashboardView()
    {
        InitializeComponent();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_isLoaded && _viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = e.NewValue as DashboardViewModel;
        if (_isLoaded && _viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdatePriorityColumnVisibility();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = true;
        if (_viewModel is not null) _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        UpdatePriorityColumnVisibility();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _isLoaded = false;
        if (_viewModel is not null) _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DashboardViewModel.IsPriorityRun)) UpdatePriorityColumnVisibility();
    }

    private void UpdatePriorityColumnVisibility()
    {
        if (FutureEventGrid.Columns.Count > 0)
            FutureEventGrid.Columns[^1].Visibility = _viewModel?.IsPriorityRun == true
                ? Visibility.Visible
                : Visibility.Collapsed;
    }
}

