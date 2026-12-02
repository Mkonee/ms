using System.Numerics;
using StadiaController.Core.Enums;
using StadiaController.Core.Models;

namespace StadiaController.Mapping.Validation;

public sealed class MappingValidator
{
    public MappingValidationResult Validate(ControllerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var issues = new List<MappingValidationIssue>();

        if (profile.SchemaVersion < 1 || profile.SchemaVersion > ControllerProfile.CurrentSchemaVersion)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                nameof(profile.SchemaVersion),
                $"Unsupported schemaVersion {profile.SchemaVersion}. Expected 1..{ControllerProfile.CurrentSchemaVersion}."));
        }

        if (string.IsNullOrWhiteSpace(profile.Id))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                nameof(profile.Id),
                "Profile Id cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(profile.Name))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                nameof(profile.Name),
                "Profile Name cannot be empty."));
        }

        if (!Enum.IsDefined(profile.TargetOutput))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                nameof(profile.TargetOutput),
                $"Unsupported virtual output type '{profile.TargetOutput}'."));
        }

        ValidateAxisConfig(profile.LeftStick, nameof(profile.LeftStick), issues);
        ValidateAxisConfig(profile.RightStick, nameof(profile.RightStick), issues);
        ValidateTriggerConfig(profile.LeftTrigger, nameof(profile.LeftTrigger), issues);
        ValidateTriggerConfig(profile.RightTrigger, nameof(profile.RightTrigger), issues);
        ValidateButtonMappings(profile.ButtonMappings, issues);
        ValidateSpecialBindings(profile.SpecialBindings, issues);

        var hasErrors = issues.Any(i => i.Severity == ValidationSeverity.Error);
        return new MappingValidationResult(!hasErrors, issues);
    }

    private static void ValidateAxisConfig(
        AxisProcessingConfig config,
        string prefix,
        List<MappingValidationIssue> issues)
    {
        if (config is null)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                prefix,
                $"{prefix} configuration is required."));
            return;
        }

        if (!float.IsFinite(config.InnerDeadZone) || config.InnerDeadZone < 0f || config.InnerDeadZone >= 0.95f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.InnerDeadZone)}",
                "InnerDeadZone must be between 0.0 and 0.95."));
        }

        if (!float.IsFinite(config.OuterDeadZone) || config.OuterDeadZone <= config.InnerDeadZone || config.OuterDeadZone > 1.0f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.OuterDeadZone)}",
                "OuterDeadZone must be greater than InnerDeadZone and <= 1.0."));
        }

        if (!float.IsFinite(config.AntiDeadZone) || config.AntiDeadZone < 0f || config.AntiDeadZone >= 1.0f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.AntiDeadZone)}",
                "AntiDeadZone must be in [0.0, 1.0)."));
        }

        if (!float.IsFinite(config.Sensitivity) || config.Sensitivity < 0.1f || config.Sensitivity > 5.0f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.Sensitivity)}",
                "Sensitivity must be between 0.1 and 5.0."));
        }

        if (!Enum.IsDefined(config.DeadZoneShape))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.DeadZoneShape)}",
                $"Invalid DeadZoneShape '{config.DeadZoneShape}'."));
        }

        if (!Enum.IsDefined(config.Curve))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.Curve)}",
                $"Invalid ResponseCurveType '{config.Curve}'."));
        }
    }

    private static void ValidateTriggerConfig(
        TriggerProcessingConfig config,
        string prefix,
        List<MappingValidationIssue> issues)
    {
        if (config is null)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                prefix,
                $"{prefix} configuration is required."));
            return;
        }

        if (!float.IsFinite(config.DeadZone) || config.DeadZone < 0f || config.DeadZone >= 0.95f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.DeadZone)}",
                "Trigger DeadZone must be between 0.0 and 0.95."));
        }

        if (!float.IsFinite(config.MaxThreshold) || config.MaxThreshold <= config.DeadZone || config.MaxThreshold > 1.0f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.MaxThreshold)}",
                "Trigger MaxThreshold must be greater than DeadZone and <= 1.0."));
        }

        if (!float.IsFinite(config.Sensitivity) || config.Sensitivity < 0.1f || config.Sensitivity > 5.0f)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.Sensitivity)}",
                "Trigger Sensitivity must be between 0.1 and 5.0."));
        }

        if (!Enum.IsDefined(config.Curve))
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                $"{prefix}.{nameof(config.Curve)}",
                $"Invalid ResponseCurveType '{config.Curve}'."));
        }
    }

    private static void ValidateButtonMappings(
        Dictionary<ControllerButton, ControllerButton> mappings,
        List<MappingValidationIssue> issues)
    {
        if (mappings is null)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Error,
                nameof(ControllerProfile.ButtonMappings),
                "ButtonMappings dictionary cannot be null."));
            return;
        }

        if (mappings.Count == 0)
        {
            issues.Add(new MappingValidationIssue(
                ValidationSeverity.Warning,
                nameof(ControllerProfile.ButtonMappings),
                "ButtonMappings is empty; no buttons will be forwarded to the virtual controller."));
            return;
        }

        var targetCounts = new Dictionary<ControllerButton, int>();

        foreach (var (source, target) in mappings)
        {
            if (!IsSingleValidButton(source))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Error,
                    nameof(ControllerProfile.ButtonMappings),
                    $"Invalid source button flag '{source}'. Each mapping key must be a single defined button."));
            }

            if (target != ControllerButton.None && !IsSingleValidButton(target))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Error,
                    nameof(ControllerProfile.ButtonMappings),
                    $"Invalid target button flag '{target}' for source '{source}'."));
            }

            if (target != ControllerButton.None)
            {
                targetCounts[target] = targetCounts.GetValueOrDefault(target) + 1;
            }
        }

        foreach (var (target, count) in targetCounts)
        {
            if (count > 1)
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Warning,
                    nameof(ControllerProfile.ButtonMappings),
                    $"Multiple physical buttons map to virtual target '{target}' ({count} bindings)."));
            }
        }
    }

    private static void ValidateSpecialBindings(
        List<SpecialButtonBinding> bindings,
        List<MappingValidationIssue> issues)
    {
        if (bindings is null)
        {
            return;
        }

        var seenSources = new HashSet<ControllerButton>();

        for (var i = 0; i < bindings.Count; i++)
        {
            var binding = bindings[i];
            var prefix = $"{nameof(ControllerProfile.SpecialBindings)}[{i}]";

            if (!IsSingleValidButton(binding.SourceButton))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Error,
                    $"{prefix}.{nameof(binding.SourceButton)}",
                    $"Special binding source '{binding.SourceButton}' must be a single defined button."));
            }
            else if (!seenSources.Add(binding.SourceButton))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Warning,
                    $"{prefix}.{nameof(binding.SourceButton)}",
                    $"Duplicate special binding for button '{binding.SourceButton}'."));
            }

            if (binding.OnPressedAction == SpecialActionType.LaunchCommand &&
                string.IsNullOrWhiteSpace(binding.OnPressedArgument))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Error,
                    $"{prefix}.{nameof(binding.OnPressedArgument)}",
                    "LaunchCommand action on press requires a non-empty command argument."));
            }

            if (binding.OnReleasedAction == SpecialActionType.LaunchCommand &&
                string.IsNullOrWhiteSpace(binding.OnReleasedArgument))
            {
                issues.Add(new MappingValidationIssue(
                    ValidationSeverity.Error,
                    $"{prefix}.{nameof(binding.OnReleasedArgument)}",
                    "LaunchCommand action on release requires a non-empty command argument."));
            }
        }
    }

    private static bool IsSingleValidButton(ControllerButton button)
    {
        var raw = (uint)button;
        return raw != 0 && BitOperations.PopCount(raw) == 1 && Enum.IsDefined(button);
    }
}
