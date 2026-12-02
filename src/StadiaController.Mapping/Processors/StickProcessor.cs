using StadiaController.Core.Enums;
using StadiaController.Core.Models;

namespace StadiaController.Mapping.Processors;

public static class StickProcessor
{
    public static (float X, float Y) Process(float rawX, float rawY, AxisProcessingConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        var x = ClampUnit(float.IsNaN(rawX) ? 0f : rawX);
        var y = ClampUnit(float.IsNaN(rawY) ? 0f : rawY);

        if (config.InvertX)
        {
            x = -x;
        }

        if (config.InvertY)
        {
            y = -y;
        }

        var inner = Math.Clamp(config.InnerDeadZone, 0f, 0.95f);
        var outer = Math.Clamp(config.OuterDeadZone, inner + 0.01f, 1.0f);
        var antiDeadZone = Math.Clamp(config.AntiDeadZone, 0f, 0.95f);
        var sensitivity = Math.Clamp(config.Sensitivity, 0.1f, 5.0f);

        float outX;
        float outY;

        if (config.DeadZoneShape == DeadZoneShape.Radial)
        {
            var magnitude = MathF.Sqrt((x * x) + (y * y));
            if (magnitude <= inner || magnitude <= 1e-6f)
            {
                return (0f, 0f);
            }

            var clampedMagnitude = Math.Min(magnitude, outer);
            var normalized = (clampedMagnitude - inner) / (outer - inner);
            normalized = Math.Clamp(normalized, 0f, 1f);

            var curved = ApplyCurve(normalized, config.Curve);
            var scaled = antiDeadZone + ((1f - antiDeadZone) * curved);
            scaled = Math.Clamp(scaled * sensitivity, 0f, 1f);

            var dirX = x / magnitude;
            var dirY = y / magnitude;
            outX = ClampUnit(dirX * scaled);
            outY = ClampUnit(dirY * scaled);
        }
        else
        {
            outX = ProcessSingleAxis(x, inner, outer, antiDeadZone, config.Curve, sensitivity);
            outY = ProcessSingleAxis(y, inner, outer, antiDeadZone, config.Curve, sensitivity);
        }

        return (outX, outY);
    }

    public static short ToInt16(float normalizedAxis)
    {
        var clamped = ClampUnit(normalizedAxis);
        if (clamped >= 0f)
        {
            return (short)Math.Round(clamped * short.MaxValue);
        }

        return (short)Math.Round(clamped * -(float)short.MinValue);
    }

    private static float ProcessSingleAxis(
        float value,
        float inner,
        float outer,
        float antiDeadZone,
        ResponseCurveType curve,
        float sensitivity)
    {
        var abs = MathF.Abs(value);
        if (abs <= inner)
        {
            return 0f;
        }

        var clamped = Math.Min(abs, outer);
        var normalized = Math.Clamp((clamped - inner) / (outer - inner), 0f, 1f);
        var curved = ApplyCurve(normalized, curve);
        var scaled = antiDeadZone + ((1f - antiDeadZone) * curved);
        var finalMag = Math.Clamp(scaled * sensitivity, 0f, 1f);

        return MathF.CopySign(finalMag, value);
    }

    internal static float ApplyCurve(float normalized, ResponseCurveType curve)
    {
        var t = Math.Clamp(normalized, 0f, 1f);
        return curve switch
        {
            ResponseCurveType.Linear => t,
            ResponseCurveType.Quadratic => t * t,
            ResponseCurveType.Cubic => t * t * t,
            ResponseCurveType.SCurve => t * t * (3f - (2f * t)),
            _ => t
        };
    }

    private static float ClampUnit(float value) => Math.Clamp(value, -1f, 1f);
}
