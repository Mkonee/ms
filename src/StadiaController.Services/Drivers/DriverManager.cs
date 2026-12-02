using System.Diagnostics;
using Microsoft.Extensions.Logging;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Services.Drivers;

/// <summary>
/// Inspects virtual driver availability and opens official manual installation guidance.
/// Never silently installs kernel drivers and never modifies Windows signature enforcement
/// or test-signing settings.
/// </summary>
public sealed class DriverManager(
    IVirtualControllerBackend backend,
    ILogger<DriverManager> logger) : IDriverManager
{
    public Task<DriverStatus> CheckStatusAsync(
        bool probeVirtualTargetCreation = false,
        CancellationToken cancellationToken = default) =>
        backend.GetStatusAsync(probeVirtualTargetCreation, cancellationToken);

    public async Task<bool> OpenManualInstallGuidanceAsync(CancellationToken cancellationToken = default)
    {
        var status = await backend.GetStatusAsync(false, cancellationToken).ConfigureAwait(false);
        var url = status.GuidanceUrl;
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
            logger.LogInformation("Opened manual driver guidance URL: {Url}", uri.AbsoluteUri);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Unable to open manual driver guidance URL: {Url}", uri.AbsoluteUri);
            return false;
        }
    }
}
