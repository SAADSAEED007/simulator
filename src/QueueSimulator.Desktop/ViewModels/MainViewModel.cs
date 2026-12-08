using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QueueSimulator.Desktop.Services;

namespace QueueSimulator.Desktop.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly INavigationService _navigationService;

    public MainViewModel(INavigationService navigationService)
    {
        _navigationService = navigationService ?? throw new ArgumentNullException(nameof(navigationService));
        _navigationService.CurrentViewModelChanged += () => OnPropertyChanged(nameof(CurrentViewModel));
        _navigationService.NavigateTo<DashboardViewModel>();
    }

    public ObservableObject CurrentViewModel => _navigationService.CurrentViewModel;

    [RelayCommand]
    private void NavigateDashboard() => _navigationService.NavigateTo<DashboardViewModel>();

    [RelayCommand]
    private void NavigateSetup() => _navigationService.NavigateTo<SimulationSetupViewModel>();

    [RelayCommand]
    private void NavigateResults() => _navigationService.NavigateTo<ResultsViewModel>();

    [RelayCommand]
    private void NavigateCostAnalysis() => _navigationService.NavigateTo<CostAnalysisViewModel>();

    [RelayCommand]
    private void NavigateGoodnessOfFit() => _navigationService.NavigateTo<GoodnessOfFitViewModel>();

    [RelayCommand]
    private void NavigateAnalytics() => _navigationService.NavigateTo<AnalyticsViewModel>();
}

