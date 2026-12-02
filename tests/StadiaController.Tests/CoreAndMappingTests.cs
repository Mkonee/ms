using StadiaController.Core.Enums;
using StadiaController.Core.Models;
using StadiaController.Mapping.Engine;
using StadiaController.Mapping.Processors;
using StadiaController.Mapping.Validation;
using Xunit;

namespace StadiaController.Tests;

[Trait("Category", "SyntheticFixture")]
public sealed class CoreAndMappingTests
{
    [Fact]
    public void StickProcessor_RadialDeadZone_ZeroesWithinInnerAndScalesSmoothly()
    {
        var config = new AxisProcessingConfig
        {
            DeadZoneShape = DeadZoneShape.Radial,
            InnerDeadZone = 0.20f,
            OuterDeadZone = 1.00f,
            Sensitivity = 1.0f,
            Curve = ResponseCurveType.Linear
        };

        var (insideX, insideY) = StickProcessor.Process(0.10f, -0.10f, config);
        Assert.Equal(0f, insideX);
        Assert.Equal(0f, insideY);

        var (midX, midY) = StickProcessor.Process(0.60f, 0.0f, config);
        Assert.InRange(midX, 0.49f, 0.51f);
        Assert.Equal(0f, midY);

        var (invX, invY) = StickProcessor.Process(0.60f, -0.80f, config with { InvertX = true, InvertY = true });
        Assert.True(invX < 0f);
        Assert.True(invY > 0f);
    }

    [Fact]
    public void StickProcessor_AxialDeadZone_FiltersEachAxisIndependently()
    {
        var config = new AxisProcessingConfig
        {
            DeadZoneShape = DeadZoneShape.Axial,
            InnerDeadZone = 0.15f,
            OuterDeadZone = 0.95f
        };

        var (x, y) = StickProcessor.Process(0.10f, 0.96f, config);
        Assert.Equal(0f, x);
        Assert.Equal(1f, y);
    }

    [Fact]
    public void TriggerProcessor_HairTriggerAndDeadZone_BehavesAsConfigured()
    {
        var normal = new TriggerProcessingConfig { DeadZone = 0.10f, MaxThreshold = 0.90f };
        Assert.Equal(0f, TriggerProcessor.Process(0.05f, normal));
        Assert.Equal(1f, TriggerProcessor.Process(0.95f, normal));

        var hair = normal with { HairTrigger = true };
        Assert.Equal(0f, TriggerProcessor.Process(0.08f, hair));
        Assert.Equal(1f, TriggerProcessor.Process(0.12f, hair));
    }

    [Fact]
    public void MappingValidator_RejectsInvalidSchemaAndDeadZoneBounds()
    {
        var validator = new MappingValidator();
        var invalid = ControllerProfile.CreateDefault() with
        {
            SchemaVersion = 99,
            LeftStick = new AxisProcessingConfig { InnerDeadZone = 0.9f, OuterDeadZone = 0.5f }
        };

        var result = validator.Validate(invalid);
        Assert.False(result.IsValid);
        Assert.Contains(result.Issues, i => i.Field == nameof(ControllerProfile.SchemaVersion));
        Assert.Contains(result.Issues, i => i.Field.Contains(nameof(AxisProcessingConfig.OuterDeadZone)));
    }

    [Fact]
    public void MappingEngine_DisconnectResetsToNeutralAndSpecialBindingsTriggerOnEdges()
    {
        var validator = new MappingValidator();
        var engine = new MappingEngine(validator);

        var profile = ControllerProfile.CreateDefault() with
        {
            TargetOutput = VirtualControllerType.DualShock4,
            SpecialBindings =
            [
                new SpecialButtonBinding
                {
                    SourceButton = ControllerButton.Capture,
                    OnPressedAction = SpecialActionType.ToggleVirtualOutput,
                    OnReleasedAction = SpecialActionType.None
                }
            ]
        };
        engine.SetProfile(profile);

        var pressed = new ControllerState(
            ControllerType.Stadia,
            ConnectionTransport.Usb,
            IsConnected: true,
            ControllerButton.South | ControllerButton.Capture,
            LeftStickX: 0.5f,
            LeftStickY: -0.5f,
            RightStickX: 0f,
            RightStickY: 0f,
            LeftTrigger: 0.8f,
            RightTrigger: 0f,
            BatteryPercentage: null,
            IsCharging: false,
            DateTimeOffset.UtcNow);

        var firstOut = engine.Process(pressed);
        Assert.True(firstOut.IsActive);
        Assert.Equal(VirtualControllerType.DualShock4, firstOut.TargetType);
        Assert.True(firstOut.Buttons.HasFlag(ControllerButton.South));
        Assert.Single(firstOut.TriggeredActions);

        // Holding Capture on next frame should NOT re-fire edge trigger
        var heldOut = engine.Process(pressed);
        Assert.Empty(heldOut.TriggeredActions);

        // Disconnect must return neutral output regardless of previous buttons
        var disconnectedOut = engine.Process(ControllerState.Neutral);
        Assert.False(disconnectedOut.IsActive);
        Assert.Equal(ControllerButton.None, disconnectedOut.Buttons);
        Assert.Equal(0f, disconnectedOut.LeftStickX);
        Assert.Equal(0f, disconnectedOut.LeftTrigger);
    }
}
