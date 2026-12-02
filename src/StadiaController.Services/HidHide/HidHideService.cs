using System.Diagnostics;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Services.HidHide;

/// <summary>
/// Optional HidHide integration via HidHideCLI.exe.
/// Enforces explicit user consent, never auto-hides all devices, never hides virtual
/// ViGEm controllers, and supports deterministic unhide / undo operations.
/// </summary>
public sealed class HidHideService(ILogger<HidHideService> logger) : IHidHideService
{
    private static readonly string[] CandidateCliPaths =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nefarius Software Solutions", "HidHide", "x64", "HidHideCLI.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Nefarius Software Solutions", "HidHide", "HidHideCLI.exe")
    ];

    public async Task<HidHideStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var cliPath = FindHidHideCliPath();
        if (cliPath is null)
        {
            return new HidHideStatus(
                HidHideAvailabilityState.NotInstalled,
                CliPath: null,
                IsCloakingActive: false,
                HiddenDeviceInstanceIds: Array.Empty<string>(),
                Message: "HidHide is not installed. Physical controllers remain visible alongside virtual outputs (optional).",
                Warnings: Array.Empty<string>());
        }

        var warnings = new List<string>();
        var cloakRes = await RunCliAsync(cliPath, "--cloak-state", cancellationToken).ConfigureAwait(false);
        var listRes = await RunCliAsync(cliPath, "--dev-list", cancellationToken).ConfigureAwait(false);

        if (cloakRes.ExitCode != 0 || listRes.ExitCode != 0)
        {
            return new HidHideStatus(
                HidHideAvailabilityState.Error,
                cliPath,
                IsCloakingActive: false,
                HiddenDeviceInstanceIds: Array.Empty<string>(),
                Message: "HidHide CLI returned an error (administrator privileges may be required to query/modify HidHide).",
                Warnings: new[] { cloakRes.StdErr, listRes.StdErr }.Where(s => !string.IsNullOrWhiteSpace(s)).ToArray());
        }

        var isCloakingActive = cloakRes.StdOut.Contains("on", StringComparison.OrdinalIgnoreCase) ||
                               cloakRes.StdOut.Contains("enabled", StringComparison.OrdinalIgnoreCase);

        var hiddenIds = ParseInstanceIds(listRes.StdOut);

        if (isCloakingActive && hiddenIds.Count > 0)
        {
            warnings.Add("HidHide cloaking is active; only whitelisted applications (including this app) can see hidden physical controllers.");
        }

        return new HidHideStatus(
            isCloakingActive ? HidHideAvailabilityState.Active : HidHideAvailabilityState.Available,
            cliPath,
            isCloakingActive,
            hiddenIds,
            isCloakingActive
                ? $"HidHide is active ({hiddenIds.Count} hidden device instance(s))."
                : "HidHide is installed and ready (cloaking currently off).",
            warnings);
    }

    public async Task<bool> IsDeviceHiddenAsync(string deviceInstanceId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId))
        {
            return false;
        }

        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return status.HiddenDeviceInstanceIds.Any(id =>
            string.Equals(id, deviceInstanceId, StringComparison.OrdinalIgnoreCase));
    }

    public async Task HideDeviceAsync(
        string deviceInstanceId,
        bool userConfirmedConsent,
        CancellationToken cancellationToken = default)
    {
        if (!userConfirmedConsent)
        {
            throw new InvalidOperationException(
                "Explicit user confirmation is required before hiding a physical controller with HidHide.");
        }

        ValidateSafePhysicalInstanceId(deviceInstanceId);

        var cliPath = FindHidHideCliPath()
            ?? throw new InvalidOperationException("HidHideCLI.exe is not installed on this system.");

        // Ensure this application itself is registered on HidHide's allow-list so it never blinds itself
        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            _ = await RunCliAsync(cliPath, $"--app-reg \"{exePath}\"", cancellationToken).ConfigureAwait(false);
        }

        var hideRes = await RunCliAsync(cliPath, $"--dev-hide \"{deviceInstanceId}\"", cancellationToken).ConfigureAwait(false);
        if (hideRes.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"HidHide failed to hide device '{deviceInstanceId}': {hideRes.StdErr}".Trim());
        }

        var cloakRes = await RunCliAsync(cliPath, "--cloak-on", cancellationToken).ConfigureAwait(false);
        if (cloakRes.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"HidHide added device but failed enabling cloak: {cloakRes.StdErr}".Trim());
        }

        logger.LogInformation("HidHide hid physical device instance '{InstanceId}' with user consent.", deviceInstanceId);
    }

    public async Task UnhideDeviceAsync(string deviceInstanceId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId))
        {
            return;
        }

        var cliPath = FindHidHideCliPath();
        if (cliPath is null)
        {
            return;
        }

        var res = await RunCliAsync(cliPath, $"--dev-unhide \"{deviceInstanceId}\"", cancellationToken).ConfigureAwait(false);
        if (res.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"HidHide failed to unhide '{deviceInstanceId}': {res.StdErr}".Trim());
        }

        logger.LogInformation("HidHide unhid physical device instance '{InstanceId}'.", deviceInstanceId);
    }

    public async Task UnhideAllAsync(CancellationToken cancellationToken = default)
    {
        var cliPath = FindHidHideCliPath();
        if (cliPath is null)
        {
            return;
        }

        var status = await GetStatusAsync(cancellationToken).ConfigureAwait(false);
        foreach (var id in status.HiddenDeviceInstanceIds)
        {
            _ = await RunCliAsync(cliPath, $"--dev-unhide \"{id}\"", cancellationToken).ConfigureAwait(false);
        }

        _ = await RunCliAsync(cliPath, "--cloak-off", cancellationToken).ConfigureAwait(false);
        logger.LogInformation("HidHide unhid all tracked devices and disabled cloaking.");
    }

    internal static void ValidateSafePhysicalInstanceId(string deviceInstanceId)
    {
        if (string.IsNullOrWhiteSpace(deviceInstanceId) || deviceInstanceId.Contains('*'))
        {
            throw new ArgumentException("A specific physical device instance ID is required; wildcards are forbidden.", nameof(deviceInstanceId));
        }

        if (deviceInstanceId.Contains("VIGEM", StringComparison.OrdinalIgnoreCase) ||
            deviceInstanceId.StartsWith("ROOT\\", StringComparison.OrdinalIgnoreCase) ||
            deviceInstanceId.Contains("VID_045E&PID_028E", StringComparison.OrdinalIgnoreCase) ||
            deviceInstanceId.Contains("XUSB", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Refusing to hide a virtual controller device via HidHide.");
        }
    }

    private static string? FindHidHideCliPath() =>
        CandidateCliPaths.FirstOrDefault(File.Exists);

    private static IReadOnlyList<string> ParseInstanceIds(string stdout)
    {
        if (string.IsNullOrWhiteSpace(stdout))
        {
            return Array.Empty<string>();
        }

        return stdout
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Trim('"', ' '))
            .Where(line => line.Contains('\\'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunCliAsync(
        string cliPath,
        string arguments,
        CancellationToken cancellationToken)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = cliPath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            }
        };

        proc.Start();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(5));

        var stdoutTask = proc.StandardOutput.ReadToEndAsync(timeoutCts.Token);
        var stderrTask = proc.StandardError.ReadToEndAsync(timeoutCts.Token);

        await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        var stdout = await stdoutTask.ConfigureAwait(false);
        var stderr = await stderrTask.ConfigureAwait(false);

        return (proc.ExitCode, stdout, stderr);
    }
}
