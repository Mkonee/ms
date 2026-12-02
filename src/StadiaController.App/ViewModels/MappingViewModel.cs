using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Mapping.Validation;

namespace StadiaController.App.ViewModels;

public sealed partial class ButtonMappingRow : ObservableObject
{
    public ButtonMappingRow(ControllerButton source, ControllerButton target)
    {
        Source = source;
        _target = target;
    }

    public ControllerButton Source { get; }

    [ObservableProperty]
    private ControllerButton _target;
}

public sealed partial class MappingViewModel : ObservableObject
{
    private readonly IProfileManager _profileManager;
    private readonly MappingValidator _validator;

    public MappingViewModel(IProfileManager profileManager, MappingValidator validator)
    {
        _profileManager = profileManager;
        _validator = validator;

        TargetButtonChoices = Enum.GetValues<ControllerButton>()
            .Where(b => b == ControllerButton.None || System.Numerics.BitOperations.PopCount((uint)b) == 1)
            .ToList();
        DeadZoneShapes = Enum.GetValues<DeadZoneShape>();
        ResponseCurves = Enum.GetValues<ResponseCurveType>();
        OutputTypes = Enum.GetValues<VirtualControllerType>();

        LoadFromProfile(_profileManager.ActiveProfile);
    }

    public IReadOnlyList<ControllerButton> TargetButtonChoices { get; }
    public IReadOnlyList<DeadZoneShape> DeadZoneShapes { get; }
    public IReadOnlyList<ResponseCurveType> ResponseCurves { get; }
    public IReadOnlyList<VirtualControllerType> OutputTypes { get; }

    public ObservableCollection<ButtonMappingRow> ButtonRows { get; } = new();
    public ObservableCollection<string> ValidationMessages { get; } = new();

    [ObservableProperty] private string _profileName = string.Empty;
    [ObservableProperty] private VirtualControllerType _targetOutput;

    // Left Stick
    [ObservableProperty] private DeadZoneShape _leftDeadZoneShape;
    [ObservableProperty] private float _leftInnerDeadZone;
    [ObservableProperty] private float _leftOuterDeadZone;
    [ObservableProperty] private float _leftSensitivity;
    [ObservableProperty] private ResponseCurveType _leftCurve;
    [ObservableProperty] private bool _leftInvertX;
    [ObservableProperty] private bool _leftInvertY;

    // Right Stick
    [ObservableProperty] private DeadZoneShape _rightDeadZoneShape;
    [ObservableProperty] private float _rightInnerDeadZone;
    [ObservableProperty] private float _rightOuterDeadZone;
    [ObservableProperty] private float _rightSensitivity;
    [ObservableProperty] private ResponseCurveType _rightCurve;
    [ObservableProperty] private bool _rightInvertX;
    [ObservableProperty] private bool _rightInvertY;

    // Triggers
    [ObservableProperty] private float _leftTriggerDeadZone;
    [ObservableProperty] private float _leftTriggerSensitivity;
    [ObservableProperty] private bool _leftTriggerHair;
    [ObservableProperty] private float _rightTriggerDeadZone;
    [ObservableProperty] private float _rightTriggerSensitivity;
    [ObservableProperty] private bool _rightTriggerHair;

    [ObservableProperty] private string _statusMessage = string.Empty;

    public void LoadFromProfile(ControllerProfile profile)
    {
        ProfileName = profile.Name;
        TargetOutput = profile.TargetOutput;

        ButtonRows.Clear();
        foreach (var btn in TargetButtonChoices.Where(b => b != ControllerButton.None && b != ControllerButton.Assistant && b != ControllerButton.Capture))
        {
            var mapped = profile.ButtonMappings.TryGetValue(btn, out var target) ? target : ControllerButton.None;
            ButtonRows.Add(new ButtonMappingRow(btn, mapped));
        }

        LeftDeadZoneShape = profile.LeftStick.DeadZoneShape;
        LeftInnerDeadZone = profile.LeftStick.InnerDeadZone;
        LeftOuterDeadZone = profile.LeftStick.OuterDeadZone;
        LeftSensitivity = profile.LeftStick.Sensitivity;
        LeftCurve = profile.LeftStick.Curve;
        LeftInvertX = profile.LeftStick.InvertX;
        LeftInvertY = profile.LeftStick.InvertY;

        RightDeadZoneShape = profile.RightStick.DeadZoneShape;
        RightInnerDeadZone = profile.RightStick.InnerDeadZone;
        RightOuterDeadZone = profile.RightStick.OuterDeadZone;
        RightSensitivity = profile.RightStick.Sensitivity;
        RightCurve = profile.RightStick.Curve;
        RightInvertX = profile.RightStick.InvertX;
        RightInvertY = profile.RightStick.InvertY;

        LeftTriggerDeadZone = profile.LeftTrigger.DeadZone;
        LeftTriggerSensitivity = profile.LeftTrigger.Sensitivity;
        LeftTriggerHair = profile.LeftTrigger.HairTrigger;

        RightTriggerDeadZone = profile.RightTrigger.DeadZone;
        RightTriggerSensitivity = profile.RightTrigger.Sensitivity;
        RightTriggerHair = profile.RightTrigger.HairTrigger;

        ValidationMessages.Clear();
        StatusMessage = string.Empty;
    }

    [RelayCommand]
    private async Task ApplyAndSaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            var current = _profileManager.ActiveProfile;
            var updated = current with
            {
                TargetOutput = TargetOutput,
                ButtonMappings = ButtonRows.ToDictionary(r => r.Source, r => r.Target),
                LeftStick = new AxisProcessingConfig
                {
                    DeadZoneShape = LeftDeadZoneShape,
                    InnerDeadZone = LeftInnerDeadZone,
                    OuterDeadZone = LeftOuterDeadZone,
                    Sensitivity = LeftSensitivity,
                    Curve = LeftCurve,
                    InvertX = LeftInvertX,
                    InvertY = LeftInvertY
                },
                RightStick = new AxisProcessingConfig
                {
                    DeadZoneShape = RightDeadZoneShape,
                    InnerDeadZone = RightInnerDeadZone,
                    OuterDeadZone = RightOuterDeadZone,
                    Sensitivity = RightSensitivity,
                    Curve = RightCurve,
                    InvertX = RightInvertX,
                    InvertY = RightInvertY
                },
                LeftTrigger = new TriggerProcessingConfig
                {
                    DeadZone = LeftTriggerDeadZone,
                    Sensitivity = LeftTriggerSensitivity,
                    HairTrigger = LeftTriggerHair
                },
                RightTrigger = new TriggerProcessingConfig
                {
                    DeadZone = RightTriggerDeadZone,
                    Sensitivity = RightTriggerSensitivity,
                    HairTrigger = RightTriggerHair
                }
            };

            var validation = _validator.Validate(updated);
            ValidationMessages.Clear();
            foreach (var issue in validation.Issues)
            {
                ValidationMessages.Add($"[{issue.Severity}] {issue.Field}: {issue.Message}");
            }

            if (!validation.IsValid)
            {
                StatusMessage = "Fix validation errors before saving.";
                return;
            }

            await _profileManager.SaveAsync(updated, confirmOverwrite: true, cancellationToken);
            StatusMessage = $"Saved mapping for '{updated.Name}'.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Save failed: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ResetToDefaults()
    {
        var defaults = ControllerProfile.CreateDefault() with
        {
            Id = _profileManager.ActiveProfile.Id,
            Name = _profileManager.ActiveProfile.Name
        };
        LoadFromProfile(defaults);
        StatusMessage = "Loaded default mappings (click Apply & Save to persist).";
    }
}
