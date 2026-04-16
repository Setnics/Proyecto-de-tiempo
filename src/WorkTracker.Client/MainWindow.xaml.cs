using System.Windows;
using WorkTracker.Client.Api;
using WorkTracker.Client.Infrastructure;
using WorkTracker.Client.Services;
using WorkTracker.Client.Tracking;
using WorkTracker.Client.ViewModels;

namespace WorkTracker.Client;

public partial class MainWindow : Window
{
    private readonly TrayIconService _trayIconService;
    private readonly MainWindowViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        var apiClient = new WorkTrackerApiClient();
        var activeWindowProvider = new WindowsActiveWindowProvider();
        var pendingSampleQueue = new PendingSampleQueue();
        var trackingCoordinator = new TrackingCoordinator(apiClient, activeWindowProvider, pendingSampleQueue);

        _viewModel = new MainWindowViewModel(apiClient, trackingCoordinator);
        DataContext = _viewModel;
        _trayIconService = new TrayIconService(this);
    }

    private void PasswordBox_OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.PasswordBox passwordBox)
        {
            _viewModel.Password = passwordBox.Password;
        }
    }

    protected override async void OnClosed(EventArgs e)
    {
        _trayIconService.Dispose();
        await _viewModel.StopTrackingForShutdownAsync();
        base.OnClosed(e);
    }
}
