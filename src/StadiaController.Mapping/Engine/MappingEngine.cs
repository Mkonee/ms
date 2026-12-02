using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;
using StadiaController.Mapping.Processors;
using StadiaController.Mapping.Validation;

namespace StadiaController.Mapping.Engine;

public sealed class MappingEngine : IMappingEngine
{
    private readonly Lock _sync = new();
    private readonly MappingValidator _validator;
    private ControllerProfile _activeProfile;
    private ControllerButton _previousButtons = ControllerButton.None;

    public MappingEngine(MappingValidator validator)
    {
        _validator = validator ?? throw new ArgumentNullException(nameof(validator));
        _activeProfile = ControllerProfile.CreateDefault();
    }

    public ControllerProfile ActiveProfile
    {
        get
        {
            lock (_sync)
            {
                return _activeProfile;
            }
        }
    }

    public void SetProfile(ControllerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var validation = _validator.Validate(profile);
        if (!validation.IsValid)
        {
            var summary = string.Join(
                "; ",
                validation.Issues
                    .Where(i => i.Severity == ValidationSeverity.Error)
                    .Select(i => $"{i.Field}: {i.Message}"));
            throw new ArgumentException($"Invalid controller profile '{profile.Id}': {summary}", nameof(profile));
        }

        lock (_sync)
        {
            _activeProfile = profile;
            _previousButtons = ControllerButton.None;
        }
    }

    public void ResetEdgeState()
    {
        lock (_sync)
        {
            _previousButtons = ControllerButton.None;
        }
    }

    public MappedControllerOutput Process(ControllerState inputState)
    {
        ArgumentNullException.ThrowIfNull(inputState);

        ControllerProfile profile;
        ControllerButton previousButtons;

        lock (_sync)
        {
            profile = _activeProfile;

            if (!inputState.IsConnected)
            {
                _previousButtons = ControllerButton.None;
                return MappedControllerOutput.Neutral(profile.TargetOutput);
            }

            previousButtons = _previousButtons;
            _previousButtons = inputState.Buttons;
        }

        var mappedButtons = ControllerButton.None;
        foreach (var (source, target) in profile.ButtonMappings)
        {
            if (target != ControllerButton.None && inputState.Buttons.HasFlag(source))
            {
                mappedButtons |= target;
            }
        }

        var (lx, ly) = StickProcessor.Process(inputState.LeftStickX, inputState.LeftStickY, profile.LeftStick);
        var (rx, ry) = StickProcessor.Process(inputState.RightStickX, inputState.RightStickY, profile.RightStick);
        var lt = TriggerProcessor.Process(inputState.LeftTrigger, profile.LeftTrigger);
        var rt = TriggerProcessor.Process(inputState.RightTrigger, profile.RightTrigger);

        List<TriggeredSpecialAction>? triggered = null;

        if (profile.SpecialBindings.Count > 0)
        {
            foreach (var binding in profile.SpecialBindings)
            {
                var wasPressed = previousButtons.HasFlag(binding.SourceButton);
                var isPressed = inputState.Buttons.HasFlag(binding.SourceButton);

                if (!wasPressed && isPressed && binding.OnPressedAction != SpecialActionType.None)
                {
                    triggered ??= new List<TriggeredSpecialAction>(2);
                    triggered.Add(new TriggeredSpecialAction(
                        binding.SourceButton,
                        IsPressedEvent: true,
                        binding.OnPressedAction,
                        binding.OnPressedArgument,
                        binding.Shell));
                }
                else if (wasPressed && !isPressed && binding.OnReleasedAction != SpecialActionType.None)
                {
                    triggered ??= new List<TriggeredSpecialAction>(2);
                    triggered.Add(new TriggeredSpecialAction(
                        binding.SourceButton,
                        IsPressedEvent: false,
                        binding.OnReleasedAction,
                        binding.OnReleasedArgument,
                        binding.Shell));
                }
            }
        }

        return new MappedControllerOutput(
            profile.TargetOutput,
            IsActive: true,
            mappedButtons,
            lx,
            ly,
            rx,
            ry,
            lt,
            rt,
            triggered is null ? Array.Empty<TriggeredSpecialAction>() : triggered);
    }
}
