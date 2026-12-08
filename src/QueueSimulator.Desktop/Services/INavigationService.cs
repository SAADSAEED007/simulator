using CommunityToolkit.Mvvm.ComponentModel;

namespace QueueSimulator.Desktop.Services;

public interface INavigationService
{
    ObservableObject CurrentViewModel { get; }

    event Action? CurrentViewModelChanged;

    void NavigateTo<TViewModel>() where TViewModel : ObservableObject;
}

