using System.Text.Json.Serialization;
using StadiaController.Core.Enums;

namespace StadiaController.Core.Models;

public sealed record AxisProcessingConfig
{
    public DeadZoneShape DeadZoneShape { get; init; } = DeadZoneShape.Radial;
    public float InnerDeadZone { get; init; } = 0.08f;
    public float OuterDeadZone { get; init; } = 0.98f;
    public float AntiDeadZone { get; init; } = 0.0f;
    public float Sensitivity { get; init; } = 1.0f;
    public ResponseCurveType Curve { get; init; } = ResponseCurveType.Linear;
    public bool InvertX { get; init; }
    public bool InvertY { get; init; }
}

public sealed record TriggerProcessingConfig
{
    public float DeadZone { get; init; } = 0.02f;
    public float MaxThreshold { get; init; } = 1.0f;
    public float Sensitivity { get; init; } = 1.0f;
    public ResponseCurveType Curve { get; init; } = ResponseCurveType.Linear;
    public bool HairTrigger { get; init; }
}

public sealed record SpecialButtonBinding
{
    public ControllerButton SourceButton { get; init; }
    public SpecialActionType OnPressedAction { get; init; } = SpecialActionType.None;
    public string OnPressedArgument { get; init; } = string.Empty;
    public SpecialActionType OnReleasedAction { get; init; } = SpecialActionType.None;
    public string OnReleasedArgument { get; init; } = string.Empty;
    public string Shell { get; init; } = "pwsh";
}

public sealed record ControllerProfile
{
    public const int CurrentSchemaVersion = 1;

    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public string Id { get; init; } = "default";
    public string Name { get; init; } = "Default Xbox 360 Mapping";
    public string Description { get; init; } = "Standard 1:1 mapping for Stadia and DualShock 4 controllers.";
    public VirtualControllerType TargetOutput { get; init; } = VirtualControllerType.Xbox360;
    public Dictionary<ControllerButton, ControllerButton> ButtonMappings { get; init; } = new();
    public AxisProcessingConfig LeftStick { get; init; } = new();
    public AxisProcessingConfig RightStick { get; init; } = new();
    public TriggerProcessingConfig LeftTrigger { get; init; } = new();
    public TriggerProcessingConfig RightTrigger { get; init; } = new();
    public List<SpecialButtonBinding> SpecialBindings { get; init; } = new();
    public DateTimeOffset UpdatedUtc { get; init; } = DateTimeOffset.UtcNow;

    public static ControllerProfile CreateDefault() => new()
    {
        SchemaVersion = CurrentSchemaVersion,
        Id = "default",
        Name = "Default Xbox 360 Mapping",
        Description = "1:1 physical-to-virtual mapping with balanced dead-zones.",
        TargetOutput = VirtualControllerType.Xbox360,
        ButtonMappings = new Dictionary<ControllerButton, ControllerButton>
        {
            [ControllerButton.South] = ControllerButton.South,
            [ControllerButton.East] = ControllerButton.East,
            [ControllerButton.West] = ControllerButton.West,
            [ControllerButton.North] = ControllerButton.North,
            [ControllerButton.LeftShoulder] = ControllerButton.LeftShoulder,
            [ControllerButton.RightShoulder] = ControllerButton.RightShoulder,
            [ControllerButton.LeftThumb] = ControllerButton.LeftThumb,
            [ControllerButton.RightThumb] = ControllerButton.RightThumb,
            [ControllerButton.Back] = ControllerButton.Back,
            [ControllerButton.Start] = ControllerButton.Start,
            [ControllerButton.Guide] = ControllerButton.Guide,
            [ControllerButton.DpadUp] = ControllerButton.DpadUp,
            [ControllerButton.DpadDown] = ControllerButton.DpadDown,
            [ControllerButton.DpadLeft] = ControllerButton.DpadLeft,
            [ControllerButton.DpadRight] = ControllerButton.DpadRight,
            [ControllerButton.TouchpadClick] = ControllerButton.TouchpadClick
        }
    };
}

public enum ValidationSeverity
{
    Warning = 0,
    Error = 1
}

public sealed record MappingValidationIssue(
    ValidationSeverity Severity,
    string Field,
    string Message);

public sealed record MappingValidationResult(
    bool IsValid,
    IReadOnlyList<MappingValidationIssue> Issues)
{
    public static MappingValidationResult Success { get; } =
        new(true, Array.Empty<MappingValidationIssue>());
}
