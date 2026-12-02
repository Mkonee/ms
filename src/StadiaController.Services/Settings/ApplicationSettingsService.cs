using Microsoft.Extensions.Logging;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Storage;

namespace StadiaController.Services.Settings;

public sealed class ApplicationSettingsService : IApplicationSettingsService
{
    private readonly ILogger<ApplicationSettingsService> _logger;
    private readonly string _settingsPath;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    private ApplicationSettings _current = new();

    public ApplicationSettingsService(
        ILogger<ApplicationSettingsService> logger,
        string? settingsFilePath = null)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _settingsPath = string.IsNullOrWhiteSpace(settingsFilePath)
            ? Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "settings.json")
            : settingsFilePath;
    }

    public ApplicationSettings Current => _current;

    public event EventHandler<ApplicationSettings>? SettingsChanged;

    public async Task<ApplicationSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await AtomicJsonFileStore.ReadAsync<ApplicationSettings>(_settingsPath, cancellationToken)
                .ConfigureAwait(false);

            if (loaded is null)
            {
                _current = new ApplicationSettings();
                await AtomicJsonFileStore.WriteAtomicAsync(_settingsPath, _current, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                _current = loaded.SchemaVersion <= 0
                    ? loaded with { SchemaVersion = ApplicationSettings.CurrentSchemaVersion }
                    : loaded;
            }

            return _current;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed loading application settings; falling back to defaults.");
            _current = new ApplicationSettings();
            return _current;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var normalized = settings with { SchemaVersion = ApplicationSettings.CurrentSchemaVersion };
            await AtomicJsonFileStore.WriteAtomicAsync(_settingsPath, normalized, cancellationToken)
                .ConfigureAwait(false);

            _current = normalized;
            SettingsChanged?.Invoke(this, normalized);
        }
        finally
        {
            _ioLock.Release();
        }
    }
}
