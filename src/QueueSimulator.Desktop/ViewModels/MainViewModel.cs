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
        _navigationService.CurrentViewModelChanged += OnCurrentViewModelChanged;
        _navigationService.NavigateTo<SimulationSetupViewModel>();
    }

    public ObservableObject CurrentViewModel => _navigationService.CurrentViewModel;

    public bool IsSetupCurrent => CurrentViewModel is SimulationSetupViewModel;
    public bool IsDashboardCurrent => CurrentViewModel is DashboardViewModel;
    public bool IsResultsCurrent => CurrentViewModel is ResultsViewModel;
    public bool IsAnalyticsCurrent => CurrentViewModel is AnalyticsViewModel;

    private void OnCurrentViewModelChanged()
    {
        OnPropertyChanged(nameof(CurrentViewModel));
        OnPropertyChanged(nameof(IsSetupCurrent));
        OnPropertyChanged(nameof(IsDashboardCurrent));
        OnPropertyChanged(nameof(IsResultsCurrent));
        OnPropertyChanged(nameof(IsAnalyticsCurrent));
    }

    [RelayCommand]
    private void NavigateDashboard()
    {
        _navigationService.NavigateTo<DashboardViewModel>();
        if (_navigationService.CurrentViewModel is DashboardViewModel dashboard)
            dashboard.RefreshFromEngine();
    }

    [RelayCommand]
    private void NavigateSetup() => _navigationService.NavigateTo<SimulationSetupViewModel>();

    [RelayCommand]
    private void NavigateResults() => _navigationService.NavigateTo<ResultsViewModel>();

    [RelayCommand]
    private void NavigateAnalytics() => _navigationService.NavigateTo<AnalyticsViewModel>();
}

