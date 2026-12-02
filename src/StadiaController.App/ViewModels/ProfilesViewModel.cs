using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.App.Services;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.App.ViewModels;

public sealed partial class ProfilesViewModel : ObservableObject
{
    private readonly IProfileManager _profileManager;
    private readonly IApplicationSettingsService _settingsService;
    private readonly IUserInteractionService _ui;

    public ProfilesViewModel(
        IProfileManager profileManager,
        IApplicationSettingsService settingsService,
        IUserInteractionService ui)
    {
        _profileManager = profileManager;
        _settingsService = settingsService;
        _ui = ui;
    }

    public ObservableCollection<ControllerProfile> Profiles { get; } = new();

    [ObservableProperty] private ControllerProfile? _selectedProfile;
    [ObservableProperty] private string _newProfileName = string.Empty;
    [ObservableProperty] private string _renameText = string.Empty;
    [ObservableProperty] private string _defaultProfileId = "default";
    [ObservableProperty] private string _activeProfileId = "default";
    [ObservableProperty] private string _statusMessage = string.Empty;

    partial void OnSelectedProfileChanged(ControllerProfile? value)
    {
        RenameText = value?.Name ?? string.Empty;
    }

    [RelayCommand]
    public async Task LoadProfilesAsync(CancellationToken cancellationToken)
    {
        try
        {
            var all = await _profileManager.LoadAllAsync(cancellationToken);
            Profiles.Clear();
            foreach (var p in all)
            {
                Profiles.Add(p);
            }

            ActiveProfileId = _profileManager.ActiveProfile.Id;
            DefaultProfileId = _settingsService.Current.DefaultProfileId;
            SelectedProfile ??= Profiles.FirstOrDefault(p => p.Id == ActiveProfileId) ?? Profiles.FirstOrDefault();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error loading profiles: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task CreateProfileAsync(CancellationToken cancellationToken)
    {
        try
        {
            var name = NewProfileName.Trim();
            if (string.IsNullOrWhiteSpace(name))
            {
                StatusMessage = "Enter a profile name first.";
                return;
            }

            var id = GenerateSlug(name);
            var profile = ControllerProfile.CreateDefault() with { Id = id, Name = name };
            await _profileManager.SaveAsync(profile, confirmOverwrite: false, cancellationToken);
            NewProfileName = string.Empty;
            await LoadProfilesAsync(cancellationToken);
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == id);
            StatusMessage = $"Created profile '{name}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Create failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task RenameProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        try
        {
            var trimmed = RenameText.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                StatusMessage = "Profile name cannot be empty.";
                return;
            }

            var updated = SelectedProfile with { Name = trimmed };
            await _profileManager.SaveAsync(updated, confirmOverwrite: true, cancellationToken);
            await LoadProfilesAsync(cancellationToken);
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == updated.Id);
            StatusMessage = $"Renamed profile to '{trimmed}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Rename failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DuplicateProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        try
        {
            var copyName = $"{SelectedProfile.Name} Copy";
            var copyId = $"{SelectedProfile.Id}_copy_{DateTime.UtcNow:HHmmss}";
            var duplicated = SelectedProfile with { Id = copyId, Name = copyName };
            await _profileManager.SaveAsync(duplicated, confirmOverwrite: false, cancellationToken);
            await LoadProfilesAsync(cancellationToken);
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == copyId);
            StatusMessage = $"Duplicated '{SelectedProfile?.Name}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Duplicate failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task DeleteProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        if (string.Equals(SelectedProfile.Id, "default", StringComparison.OrdinalIgnoreCase))
        {
            StatusMessage = "The built-in default profile cannot be deleted.";
            return;
        }

        if (!_ui.Confirm("Delete Profile", $"Delete profile '{SelectedProfile.Name}' permanently?"))
        {
            return;
        }

        try
        {
            await _profileManager.DeleteAsync(SelectedProfile.Id, cancellationToken);
            await LoadProfilesAsync(cancellationToken);
            StatusMessage = "Profile deleted.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Delete failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ActivateProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        try
        {
            await _profileManager.SetActiveProfileAsync(SelectedProfile.Id, cancellationToken);
            ActiveProfileId = SelectedProfile.Id;
            await _settingsService.SaveAsync(_settingsService.Current with { ActiveProfileId = SelectedProfile.Id }, cancellationToken);
            StatusMessage = $"Activated '{SelectedProfile.Name}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Activation failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task SetDefaultProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        try
        {
            await _settingsService.SaveAsync(_settingsService.Current with { DefaultProfileId = SelectedProfile.Id }, cancellationToken);
            DefaultProfileId = SelectedProfile.Id;
            StatusMessage = $"'{SelectedProfile.Name}' set as startup default.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Failed setting default profile: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ImportProfileAsync(CancellationToken cancellationToken)
    {
        var path = _ui.ShowOpenJsonDialog("Import Controller Profile JSON");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            ControllerProfile imported;
            try
            {
                imported = await _profileManager.ImportProfileAsync(path, confirmOverwrite: false, cancellationToken);
            }
            catch (IOException)
            {
                if (!_ui.Confirm("Overwrite Existing Profile", "A profile with the same ID already exists. Overwrite it?"))
                {
                    return;
                }
                imported = await _profileManager.ImportProfileAsync(path, confirmOverwrite: true, cancellationToken);
            }

            await LoadProfilesAsync(cancellationToken);
            SelectedProfile = Profiles.FirstOrDefault(p => p.Id == imported.Id);
            StatusMessage = $"Imported profile '{imported.Name}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Import failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private async Task ExportProfileAsync(CancellationToken cancellationToken)
    {
        if (SelectedProfile is null) return;
        var path = _ui.ShowSaveJsonDialog("Export Controller Profile JSON", $"{SelectedProfile.Id}.json");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            await _profileManager.ExportProfileAsync(SelectedProfile.Id, path, confirmOverwrite: true, cancellationToken);
            StatusMessage = $"Exported '{SelectedProfile.Name}' to {path}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Export failed: {ex.Message}";
        }
    }

    private static string GenerateSlug(string name)
    {
        var chars = name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '_').ToArray();
        var slug = new string(chars).Trim('_');
        return string.IsNullOrWhiteSpace(slug) ? $"profile_{DateTime.UtcNow:HHmmss}" : slug;
    }
}
