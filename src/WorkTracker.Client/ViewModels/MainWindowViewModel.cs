using System.Collections.ObjectModel;
using System.Windows;
using WorkTracker.Client.Api;
using WorkTracker.Client.Services;
using WorkTracker.Client.Tracking;
using WorkTracker.Contracts;

namespace WorkTracker.Client.ViewModels;

public sealed class MainWindowViewModel : ObservableObject
{
    private readonly WorkTrackerApiClient _apiClient;
    private readonly TrackingCoordinator _trackingCoordinator;
    private readonly InstalledApplicationFinder _appFinder = new();

    private string _apiBaseUrl = "http://localhost:5000";
    private string _email = "admin@example.com";
    private string _password = "Password123!";
    private string _statusMessage = "Inicia la API y luego ingresa.";
    private string _trackingState = "Detenido";
    private string? _activeProcessName;
    private string _newProjectName = string.Empty;
    private bool _isAuthenticated;
    private bool _isBusy;
    private ProjectDto? _selectedProject;
    private ProductiveApplicationRow? _selectedApplication;
    private ProjectMemberDto? _selectedMember;
    private string _newMemberEmail = string.Empty;
    private string _appSearchQuery = string.Empty;

    public MainWindowViewModel(WorkTrackerApiClient apiClient, TrackingCoordinator trackingCoordinator)
    {
        _apiClient = apiClient;
        _trackingCoordinator = trackingCoordinator;
        _trackingCoordinator.StatusChanged += OnTrackingStatusChanged;

        LoginCommand              = new AsyncRelayCommand(LoginAsync, () => !IsBusy);
        RefreshCommand            = new AsyncRelayCommand(LoadWorkspaceAsync, () => IsAuthenticated && !IsBusy);
        CreateProjectCommand      = new AsyncRelayCommand(CreateProjectAsync, () => IsAuthenticated && !IsBusy);
        DeleteProjectCommand      = new AsyncRelayCommand(DeleteProjectAsync, () => IsAuthenticated && SelectedProject is not null && !IsBusy);
        StartTrackingCommand      = new AsyncRelayCommand(StartTrackingAsync, () => IsAuthenticated && SelectedProject is not null && !IsBusy);
        PauseTrackingCommand      = new AsyncRelayCommand(PauseTrackingAsync, () => IsAuthenticated && !IsBusy);
        StopTrackingCommand       = new AsyncRelayCommand(StopTrackingAsync, () => IsAuthenticated && !IsBusy);
        AddApplicationCommand     = new AsyncRelayCommand(AddApplicationAsync, () => IsAuthenticated && !IsBusy);
        SaveApplicationCommand    = new AsyncRelayCommand(SaveApplicationAsync, () => IsAuthenticated && SelectedApplication is not null && !IsBusy);
        DeleteApplicationCommand  = new AsyncRelayCommand(DeleteApplicationAsync, () => IsAuthenticated && SelectedApplication is not null && SelectedApplication.Id != Guid.Empty && !IsBusy);
        SearchAppsCommand         = new AsyncRelayCommand(SearchAppsAsync, () => IsAuthenticated && !IsBusy);
        UseFoundAppCommand        = new AsyncRelayCommand(UseFoundAppAsync, () => SelectedFoundApp is not null && !IsBusy);
        AddMemberCommand          = new AsyncRelayCommand(AddMemberAsync, () => IsAuthenticated && SelectedProject is not null && !IsBusy);
        RemoveMemberCommand       = new AsyncRelayCommand(RemoveMemberAsync, () => IsAuthenticated && SelectedMember is not null && SelectedProject is not null && !IsBusy);
        LoadMembersCommand        = new AsyncRelayCommand(LoadMembersAsync, () => IsAuthenticated && SelectedProject is not null && !IsBusy);
    }

    // ── Colecciones ───────────────────────────────────────────────────────

    public ObservableCollection<ProjectDto>              Projects              { get; } = [];
    public ObservableCollection<ProductiveApplicationRow> ProductiveApplications { get; } = [];
    public ObservableCollection<TimeReportRowDto>        ReportRows            { get; } = [];
    public ObservableCollection<ProjectMemberDto>        ProjectMembers        { get; } = [];
    public ObservableCollection<InstalledAppInfo>        FoundApps             { get; } = [];

    // ── Comandos ──────────────────────────────────────────────────────────

    public AsyncRelayCommand LoginCommand             { get; }
    public AsyncRelayCommand RefreshCommand           { get; }
    public AsyncRelayCommand CreateProjectCommand     { get; }
    public AsyncRelayCommand DeleteProjectCommand     { get; }
    public AsyncRelayCommand StartTrackingCommand     { get; }
    public AsyncRelayCommand PauseTrackingCommand     { get; }
    public AsyncRelayCommand StopTrackingCommand      { get; }
    public AsyncRelayCommand AddApplicationCommand    { get; }
    public AsyncRelayCommand SaveApplicationCommand   { get; }
    public AsyncRelayCommand DeleteApplicationCommand { get; }
    public AsyncRelayCommand SearchAppsCommand        { get; }
    public AsyncRelayCommand UseFoundAppCommand       { get; }
    public AsyncRelayCommand AddMemberCommand         { get; }
    public AsyncRelayCommand RemoveMemberCommand      { get; }
    public AsyncRelayCommand LoadMembersCommand       { get; }

    // ── Propiedades observables ───────────────────────────────────────────

    public string ApiBaseUrl
    {
        get => _apiBaseUrl;
        set => SetProperty(ref _apiBaseUrl, value);
    }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    public string TrackingState
    {
        get => _trackingState;
        set => SetProperty(ref _trackingState, value);
    }

    public string? ActiveProcessName
    {
        get => _activeProcessName;
        set => SetProperty(ref _activeProcessName, value);
    }

    public string NewProjectName
    {
        get => _newProjectName;
        set => SetProperty(ref _newProjectName, value);
    }

    public string NewMemberEmail
    {
        get => _newMemberEmail;
        set => SetProperty(ref _newMemberEmail, value);
    }

    public string AppSearchQuery
    {
        get => _appSearchQuery;
        set => SetProperty(ref _appSearchQuery, value);
    }

    public bool IsAuthenticated
    {
        get => _isAuthenticated;
        set { if (SetProperty(ref _isAuthenticated, value)) RefreshCommandStates(); }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set { if (SetProperty(ref _isBusy, value)) RefreshCommandStates(); }
    }

    public ProjectDto? SelectedProject
    {
        get => _selectedProject;
        set
        {
            if (SetProperty(ref _selectedProject, value))
            {
                RefreshCommandStates();
                if (value is not null && IsAuthenticated)
                {
                    _ = LoadMembersAsync();
                }
            }
        }
    }

    public ProductiveApplicationRow? SelectedApplication
    {
        get => _selectedApplication;
        set { if (SetProperty(ref _selectedApplication, value)) RefreshCommandStates(); }
    }

    public ProjectMemberDto? SelectedMember
    {
        get => _selectedMember;
        set { if (SetProperty(ref _selectedMember, value)) RefreshCommandStates(); }
    }

    private InstalledAppInfo? _selectedFoundApp;
    public InstalledAppInfo? SelectedFoundApp
    {
        get => _selectedFoundApp;
        set { if (SetProperty(ref _selectedFoundApp, value)) RefreshCommandStates(); }
    }

    // ── Ciclo de vida ─────────────────────────────────────────────────────

    public async Task StopTrackingForShutdownAsync()
    {
        await _trackingCoordinator.StopAsync(CancellationToken.None);
    }

    // ── Implementación de comandos ────────────────────────────────────────

    private async Task LoginAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _apiClient.LoginAsync(ApiBaseUrl, Email, Password, CancellationToken.None);
            IsAuthenticated = true;
            StatusMessage = $"Sesión iniciada como {_apiClient.CurrentUser?.DisplayName}.";
            await LoadWorkspaceAsync();
        });
    }

    private async Task LoadWorkspaceAsync()
    {
        await RunBusyAsync(async () =>
        {
            var projects     = await _apiClient.GetProjectsAsync(CancellationToken.None);
            var applications = await _apiClient.GetProductiveApplicationsAsync(CancellationToken.None);
            var reportRows   = await _apiClient.GetTimeReportAsync(CancellationToken.None);

            Replace(Projects, projects);
            Replace(ProductiveApplications, applications.Select(ProductiveApplicationRow.FromDto));
            Replace(ReportRows, reportRows);

            SelectedProject ??= Projects.FirstOrDefault();
            StatusMessage = "Espacio de trabajo cargado.";
        });
    }

    private async Task CreateProjectAsync()
    {
        if (string.IsNullOrWhiteSpace(NewProjectName))
        {
            StatusMessage = "El nombre del proyecto es requerido.";
            return;
        }

        await RunBusyAsync(async () =>
        {
            var project = await _apiClient.CreateProjectAsync(NewProjectName, CancellationToken.None);
            Projects.Add(project);
            SelectedProject = project;
            NewProjectName = string.Empty;
            StatusMessage = "Proyecto creado.";
        });
    }

    private async Task DeleteProjectAsync()
    {
        if (SelectedProject is null) return;

        var confirmed = System.Windows.MessageBox.Show(
            $"¿Eliminar el proyecto \"{SelectedProject.Name}\"?\nSe eliminarán todas sus sesiones y muestras.",
            "Confirmar eliminación",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning) == MessageBoxResult.Yes;

        if (!confirmed) return;

        await RunBusyAsync(async () =>
        {
            var id = SelectedProject.Id;
            await _apiClient.DeleteProjectAsync(id, CancellationToken.None);
            var removed = Projects.FirstOrDefault(p => p.Id == id);
            if (removed is not null) Projects.Remove(removed);
            SelectedProject = Projects.FirstOrDefault();
            ProjectMembers.Clear();
            StatusMessage = "Proyecto eliminado.";
        });
    }

    // ── Membresía ─────────────────────────────────────────────────────────

    private async Task LoadMembersAsync()
    {
        if (SelectedProject is null) return;
        await RunBusyAsync(async () =>
        {
            var members = await _apiClient.GetProjectMembersAsync(SelectedProject.Id, CancellationToken.None);
            Replace(ProjectMembers, members);
        });
    }

    private async Task AddMemberAsync()
    {
        if (SelectedProject is null || string.IsNullOrWhiteSpace(NewMemberEmail)) return;

        await RunBusyAsync(async () =>
        {
            var member = await _apiClient.AddProjectMemberAsync(SelectedProject.Id, NewMemberEmail, CancellationToken.None);
            ProjectMembers.Add(member);
            NewMemberEmail = string.Empty;
            StatusMessage = $"Usuario {member.DisplayName} asignado al proyecto.";
        });
    }

    private async Task RemoveMemberAsync()
    {
        if (SelectedProject is null || SelectedMember is null) return;

        var confirmed = System.Windows.MessageBox.Show(
            $"¿Quitar a {SelectedMember.DisplayName} del proyecto?",
            "Confirmar",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;

        if (!confirmed) return;

        await RunBusyAsync(async () =>
        {
            await _apiClient.RemoveProjectMemberAsync(SelectedProject.Id, SelectedMember.UserId, CancellationToken.None);
            ProjectMembers.Remove(SelectedMember);
            SelectedMember = null;
            StatusMessage = "Miembro removido.";
        });
    }

    // ── Apps productivas ──────────────────────────────────────────────────

    private Task AddApplicationAsync()
    {
        var row = new ProductiveApplicationRow { DisplayName = "Nueva app", ProcessName = "app.exe", IsActive = true };
        ProductiveApplications.Add(row);
        SelectedApplication = row;
        StatusMessage = "Edita la fila y presiona Guardar.";
        return Task.CompletedTask;
    }

    private async Task SaveApplicationAsync()
    {
        if (SelectedApplication is null) return;

        await RunBusyAsync(async () =>
        {
            var saved = await _apiClient.SaveProductiveApplicationAsync(
                SelectedApplication.Id == Guid.Empty ? null : SelectedApplication.Id,
                SelectedApplication.ToRequest(),
                CancellationToken.None);

            var index = ProductiveApplications.IndexOf(SelectedApplication);
            var row   = ProductiveApplicationRow.FromDto(saved);
            ProductiveApplications[index] = row;
            SelectedApplication = row;
            StatusMessage = "Aplicación guardada.";
        });
    }

    private async Task DeleteApplicationAsync()
    {
        if (SelectedApplication is null || SelectedApplication.Id == Guid.Empty) return;

        var confirmed = System.Windows.MessageBox.Show(
            $"¿Eliminar \"{SelectedApplication.DisplayName}\" de las apps productivas?",
            "Confirmar eliminación",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning) == MessageBoxResult.Yes;

        if (!confirmed) return;

        await RunBusyAsync(async () =>
        {
            await _apiClient.DeleteProductiveApplicationAsync(SelectedApplication.Id, CancellationToken.None);
            ProductiveApplications.Remove(SelectedApplication);
            SelectedApplication = null;
            StatusMessage = "Aplicación eliminada.";
        });
    }

    // ── Buscador de apps instaladas ───────────────────────────────────────

    private Task SearchAppsAsync()
    {
        if (string.IsNullOrWhiteSpace(AppSearchQuery) || AppSearchQuery.Trim().Length < 2)
        {
            StatusMessage = "Escribe al menos 2 caracteres para buscar.";
            return Task.CompletedTask;
        }

        // La búsqueda es CPU-bound (registro + procesos), se ejecuta en hilo de fondo
        return RunBusyAsync(async () =>
        {
            var results = await Task.Run(() => _appFinder.Search(AppSearchQuery));
            Replace(FoundApps, results);
            StatusMessage = results.Count == 0
                ? "No se encontraron aplicaciones."
                : $"{results.Count} app(s) encontrada(s).";
        });
    }

    private Task UseFoundAppAsync()
    {
        if (SelectedFoundApp is null) return Task.CompletedTask;

        var row = new ProductiveApplicationRow
        {
            DisplayName     = SelectedFoundApp.DisplayName,
            ProcessName     = SelectedFoundApp.ProcessName,
            ExecutablePath  = SelectedFoundApp.ExecutablePath ?? string.Empty,
            IsActive        = true
        };

        ProductiveApplications.Add(row);
        SelectedApplication = row;
        FoundApps.Clear();
        AppSearchQuery = string.Empty;
        StatusMessage = $"App \"{row.DisplayName}\" lista para guardar.";
        return Task.CompletedTask;
    }

    // ── Tracking ──────────────────────────────────────────────────────────

    private async Task StartTrackingAsync()
    {
        if (SelectedProject is null) { StatusMessage = "Selecciona un proyecto primero."; return; }

        await RunBusyAsync(async () =>
        {
            await _trackingCoordinator.StartAsync(SelectedProject.Id, CancellationToken.None);
            TrackingState = "Activo";
        });
    }

    private async Task PauseTrackingAsync()
    {
        await _trackingCoordinator.PauseAsync();
        TrackingState = "Pausado";
    }

    private async Task StopTrackingAsync()
    {
        await RunBusyAsync(async () =>
        {
            await _trackingCoordinator.StopAsync(CancellationToken.None);
            TrackingState = "Detenido";
            var reportRows = await _apiClient.GetTimeReportAsync(CancellationToken.None);
            Replace(ReportRows, reportRows);
        });
    }

    // ── Infraestructura ───────────────────────────────────────────────────

    private async Task RunBusyAsync(Func<Task> action)
    {
        try
        {
            IsBusy = true;
            await action();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void OnTrackingStatusChanged(object? sender, TrackingStatusChangedEventArgs args)
    {
        System.Windows.Application.Current.Dispatcher.Invoke(() =>
        {
            TrackingState      = args.State;
            ActiveProcessName  = args.ActiveProcessName;
            StatusMessage      = args.PendingSamples > 0
                ? $"{args.Message} Muestras pendientes: {args.PendingSamples}."
                : args.Message;
        });
    }

    private void RefreshCommandStates()
    {
        LoginCommand.RaiseCanExecuteChanged();
        RefreshCommand.RaiseCanExecuteChanged();
        CreateProjectCommand.RaiseCanExecuteChanged();
        DeleteProjectCommand.RaiseCanExecuteChanged();
        StartTrackingCommand.RaiseCanExecuteChanged();
        PauseTrackingCommand.RaiseCanExecuteChanged();
        StopTrackingCommand.RaiseCanExecuteChanged();
        AddApplicationCommand.RaiseCanExecuteChanged();
        SaveApplicationCommand.RaiseCanExecuteChanged();
        DeleteApplicationCommand.RaiseCanExecuteChanged();
        SearchAppsCommand.RaiseCanExecuteChanged();
        UseFoundAppCommand.RaiseCanExecuteChanged();
        AddMemberCommand.RaiseCanExecuteChanged();
        RemoveMemberCommand.RaiseCanExecuteChanged();
        LoadMembersCommand.RaiseCanExecuteChanged();
    }

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items) target.Add(item);
    }
}
