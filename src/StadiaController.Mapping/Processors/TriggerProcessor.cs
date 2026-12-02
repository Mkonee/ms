using StadiaController.Core.Models;

namespace StadiaController.Mapping.Processors;

public static class TriggerProcessor
{
    public static float Process(float rawValue, TriggerProcessingConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var input = float.IsNaN(rawValue) ? 0f : Math.Clamp(rawValue, 0f, 1f);
        var deadZone = Math.Clamp(config.DeadZone, 0f, 0.95f);
        var maxThreshold = Math.Clamp(config.MaxThreshold, deadZone + 0.01f, 1.0f);

        if (input <= deadZone)
        {
            return 0f;
        }

        if (config.HairTrigger)
        {
            return 1f;
        }

        var normalized = Math.Clamp((Math.Min(input, maxThreshold) - deadZone) / (maxThreshold - deadZone), 0f, 1f);
        var curved = StickProcessor.ApplyCurve(normalized, config.Curve);
        var sensitivity = Math.Clamp(config.Sensitivity, 0.1f, 5.0f);

        return Math.Clamp(curved * sensitivity, 0f, 1f);
    }

    public static byte ToByte(float normalizedTrigger)
    {
        var clamped = Math.Clamp(normalizedTrigger, 0f, 1f);
        return (byte)Math.Round(clamped * byte.MaxValue);
    }
}
