using Microsoft.Extensions.Logging;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Infrastructure.Storage;
using StadiaController.Mapping.Validation;

namespace StadiaController.Services.Profiles;

public sealed class ProfileManager : IProfileManager
{
    private readonly MappingValidator _validator;
    private readonly ILogger<ProfileManager> _logger;
    private readonly string _profilesDirectory;
    private readonly SemaphoreSlim _ioLock = new(1, 1);

    private ControllerProfile _activeProfile = ControllerProfile.CreateDefault();

    public ProfileManager(
        MappingValidator validator,
        ILogger<ProfileManager> logger,
        string? profilesDirectory = null)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _profilesDirectory = string.IsNullOrWhiteSpace(profilesDirectory)
            ? Path.Combine(AtomicJsonFileStore.GetAppDataDirectory(), "profiles")
            : profilesDirectory;
    }

    public ControllerProfile ActiveProfile => _activeProfile;

    public event EventHandler<ControllerProfile>? ActiveProfileChanged;

    public async Task<IReadOnlyList<ControllerProfile>> LoadAllAsync(CancellationToken cancellationToken = default)
    {
        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Directory.CreateDirectory(_profilesDirectory);
            await SeedBundledProfilesAsync(cancellationToken).ConfigureAwait(false);
            var profiles = new List<ControllerProfile>();

            foreach (var file in Directory.EnumerateFiles(_profilesDirectory, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var loaded = await AtomicJsonFileStore.ReadAsync<ControllerProfile>(file, cancellationToken)
                        .ConfigureAwait(false);
                    if (loaded is null)
                    {
                        continue;
                    }

                    var migrated = MigrateSchemaIfNeeded(loaded);
                    var validation = _validator.Validate(migrated);
                    if (validation.IsValid)
                    {
                        profiles.Add(migrated);
                    }
                    else
                    {
                        _logger.LogWarning("Skipped invalid profile file '{FilePath}'.", file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed reading profile file '{FilePath}'.", file);
                }
            }

            if (profiles.All(p => !string.Equals(p.Id, "default", StringComparison.OrdinalIgnoreCase)))
            {
                var def = ControllerProfile.CreateDefault();
                await AtomicJsonFileStore.WriteAtomicAsync(GetProfilePath(def.Id), def, cancellationToken)
                    .ConfigureAwait(false);
                profiles.Insert(0, def);
            }

            return profiles.OrderBy(p => p.Id == "default" ? 0 : 1).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task<ControllerProfile> SaveAsync(
        ControllerProfile profile,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var migrated = MigrateSchemaIfNeeded(profile) with { UpdatedUtc = DateTimeOffset.UtcNow };
        EnsureValidOrThrow(migrated);

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = GetProfilePath(migrated.Id);
            if (File.Exists(path) && !confirmOverwrite)
            {
                throw new IOException($"Profile '{migrated.Id}' already exists. Explicit overwrite confirmation is required.");
            }

            await AtomicJsonFileStore.WriteAtomicAsync(path, migrated, cancellationToken).ConfigureAwait(false);

            if (string.Equals(_activeProfile.Id, migrated.Id, StringComparison.OrdinalIgnoreCase))
            {
                _activeProfile = migrated;
                ActiveProfileChanged?.Invoke(this, migrated);
            }

            _logger.LogInformation("Saved profile '{ProfileId}' ({ProfileName}).", migrated.Id, migrated.Name);
            return migrated;
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task DeleteAsync(string profileId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            throw new ArgumentException("Profile ID cannot be empty.", nameof(profileId));
        }

        if (string.Equals(profileId, "default", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The built-in default profile cannot be deleted.");
        }

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var path = GetProfilePath(profileId);
            if (File.Exists(path))
            {
                File.Delete(path);
                _logger.LogInformation("Deleted profile '{ProfileId}'.", profileId);
            }

            if (string.Equals(_activeProfile.Id, profileId, StringComparison.OrdinalIgnoreCase))
            {
                _activeProfile = ControllerProfile.CreateDefault();
                ActiveProfileChanged?.Invoke(this, _activeProfile);
            }
        }
        finally
        {
            _ioLock.Release();
        }
    }

    public async Task SetActiveProfileAsync(string profileId, CancellationToken cancellationToken = default)
    {
        var all = await LoadAllAsync(cancellationToken).ConfigureAwait(false);
        var match = all.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Profile '{profileId}' was not found.");

        _activeProfile = match;
        ActiveProfileChanged?.Invoke(this, match);
        _logger.LogInformation("Activated profile '{ProfileId}'.", match.Id);
    }

    public async Task<ControllerProfile> ImportProfileAsync(
        string sourceFilePath,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceFilePath);

        var loaded = await AtomicJsonFileStore.ReadAsync<ControllerProfile>(sourceFilePath, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidDataException($"File '{sourceFilePath}' did not contain a valid controller profile.");

        var migrated = MigrateSchemaIfNeeded(loaded);
        EnsureValidOrThrow(migrated);

        return await SaveAsync(migrated, confirmOverwrite, cancellationToken).ConfigureAwait(false);
    }

    public async Task ExportProfileAsync(
        string profileId,
        string destinationFilePath,
        bool confirmOverwrite = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(profileId);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationFilePath);

        if (File.Exists(destinationFilePath) && !confirmOverwrite)
        {
            throw new IOException($"Destination file '{destinationFilePath}' already exists. Explicit overwrite confirmation is required.");
        }

        var all = await LoadAllAsync(cancellationToken).ConfigureAwait(false);
        var match = all.FirstOrDefault(p => string.Equals(p.Id, profileId, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"Profile '{profileId}' was not found.");

        await AtomicJsonFileStore.WriteAtomicAsync(destinationFilePath, match, cancellationToken)
            .ConfigureAwait(false);
    }

    private void EnsureValidOrThrow(ControllerProfile profile)
    {
        var result = _validator.Validate(profile);
        if (!result.IsValid)
        {
            var errors = string.Join(
                "; ",
                result.Issues.Where(i => i.Severity == ValidationSeverity.Error).Select(i => $"{i.Field}: {i.Message}"));
            throw new InvalidDataException($"Profile validation failed: {errors}");
        }
    }

    private static ControllerProfile MigrateSchemaIfNeeded(ControllerProfile profile)
    {
        if (profile.SchemaVersion <= 0)
        {
            return profile with { SchemaVersion = ControllerProfile.CurrentSchemaVersion };
        }

        return profile;
    }

    private async Task SeedBundledProfilesAsync(CancellationToken cancellationToken)
    {
        var bundledDir = Path.Combine(AppContext.BaseDirectory, "profiles");
        if (Directory.Exists(bundledDir))
        {
            foreach (var sourceFile in Directory.EnumerateFiles(bundledDir, "*.json"))
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    var loaded = await AtomicJsonFileStore.ReadAsync<ControllerProfile>(sourceFile, cancellationToken)
                        .ConfigureAwait(false);
                    if (loaded is null || string.IsNullOrWhiteSpace(loaded.Id))
                    {
                        continue;
                    }

                    var migrated = MigrateSchemaIfNeeded(loaded);
                    if (!_validator.Validate(migrated).IsValid)
                    {
                        continue;
                    }

                    var targetPath = GetProfilePath(migrated.Id);
                    if (!File.Exists(targetPath))
                    {
                        await AtomicJsonFileStore.WriteAtomicAsync(targetPath, migrated, cancellationToken)
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Skipped seeding bundled profile '{FilePath}'.", sourceFile);
                }
            }
        }

        // Guarantee both starter presets exist even if standalone single-file exe is launched without adjacent profiles/
        var defaultXboxPath = GetProfilePath("default");
        if (!File.Exists(defaultXboxPath))
        {
            await AtomicJsonFileStore.WriteAtomicAsync(defaultXboxPath, ControllerProfile.CreateDefault(), cancellationToken)
                .ConfigureAwait(false);
        }

        var defaultDs4Path = GetProfilePath("default_ds4");
        if (!File.Exists(defaultDs4Path))
        {
            var ds4Preset = ControllerProfile.CreateDefault() with
            {
                Id = "default_ds4",
                Name = "Default DualShock 4 Mapping",
                Description = "Maps physical input to a virtual DualShock 4 target (unsupported touchpad/motion fields stay neutral).",
                TargetOutput = Core.Enums.VirtualControllerType.DualShock4
            };
            await AtomicJsonFileStore.WriteAtomicAsync(defaultDs4Path, ds4Preset, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private string GetProfilePath(string profileId)
    {
        var safeId = string.Concat(profileId.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        if (string.IsNullOrWhiteSpace(safeId))
        {
            throw new ArgumentException("Profile ID contains no valid filename characters.", nameof(profileId));
        }
        return Path.Combine(_profilesDirectory, $"{safeId}.json");
    }
}
