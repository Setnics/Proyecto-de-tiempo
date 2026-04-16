using WorkTracker.Contracts;

namespace WorkTracker.Client.ViewModels;

public sealed class ProductiveApplicationRow : ObservableObject
{
    private string _displayName = string.Empty;
    private string _processName = string.Empty;
    private string? _executablePath;
    private bool _isActive = true;

    public Guid Id { get; set; }

    public string DisplayName
    {
        get => _displayName;
        set => SetProperty(ref _displayName, value);
    }

    public string ProcessName
    {
        get => _processName;
        set => SetProperty(ref _processName, value);
    }

    public string? ExecutablePath
    {
        get => _executablePath;
        set => SetProperty(ref _executablePath, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }

    public static ProductiveApplicationRow FromDto(ProductiveApplicationDto dto)
    {
        return new ProductiveApplicationRow
        {
            Id = dto.Id,
            DisplayName = dto.DisplayName,
            ProcessName = dto.ProcessName,
            ExecutablePath = dto.ExecutablePath,
            IsActive = dto.IsActive
        };
    }

    public SaveProductiveApplicationRequest ToRequest()
    {
        return new SaveProductiveApplicationRequest(DisplayName, ProcessName, ExecutablePath, IsActive);
    }
}
