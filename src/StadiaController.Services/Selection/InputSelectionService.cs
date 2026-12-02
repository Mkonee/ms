using Microsoft.Extensions.Logging;
using StadiaController.Core.Enums;
using StadiaController.Core.Interfaces;
using StadiaController.Core.Models;

namespace StadiaController.Services.Selection;

public sealed class InputSelectionService(ILogger<InputSelectionService> logger) : IInputSelectionService
{
    private readonly Lock _sync = new();
    private InputSelectionMode _mode = InputSelectionMode.AutoDetect;
    private string? _selectedDeviceId;
    private ControllerDeviceInfo? _activeDevice;

    public InputSelectionMode Mode
    {
        get { lock (_sync) return _mode; }
    }

    public string? SelectedDeviceId
    {
        get { lock (_sync) return _selectedDeviceId; }
    }

    public ControllerDeviceInfo? ActiveDevice
    {
        get { lock (_sync) return _activeDevice; }
    }

    public event EventHandler<ControllerDeviceInfo?>? ActiveDeviceChanged;

    public Task SetModeAsync(InputSelectionMode mode, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            if (_mode != mode)
            {
                _mode = mode;
                logger.LogInformation("Input selection mode changed to {Mode}.", mode);
            }
        }
        return Task.CompletedTask;
    }

    public Task SelectDeviceAsync(string? deviceId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_sync)
        {
            _selectedDeviceId = string.IsNullOrWhiteSpace(deviceId) ? null : deviceId;
            logger.LogInformation("Manual input device preference set to '{DeviceId}'.", _selectedDeviceId ?? "<none>");
        }
        return Task.CompletedTask;
    }

    public Task<ControllerDeviceInfo?> EvaluateSelectionAsync(
        IReadOnlyList<ControllerDeviceInfo> availableDevices,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(availableDevices);

        ControllerDeviceInfo? chosen;
        ControllerDeviceInfo? previous;
        bool changed;

        lock (_sync)
        {
            previous = _activeDevice;
            var physicalCandidates = availableDevices.Where(d => !d.IsVirtualDevice).ToList();

            chosen = _mode switch
            {
                InputSelectionMode.Manual => FindExactMatch(physicalCandidates, _selectedDeviceId),
                InputSelectionMode.StadiaOnly => ChooseByPriority(
                    physicalCandidates.Where(d => d.ControllerType == ControllerType.Stadia),
                    previous),
                InputSelectionMode.DualShock4Only => ChooseByPriority(
                    physicalCandidates.Where(d => d.ControllerType == ControllerType.DualShock4),
                    previous),
                _ => ChooseByPriority(physicalCandidates, previous)
            };

            changed = !string.Equals(previous?.DeviceId, chosen?.DeviceId, StringComparison.OrdinalIgnoreCase) ||
                      !string.Equals(previous?.DevicePath, chosen?.DevicePath, StringComparison.OrdinalIgnoreCase);

            _activeDevice = chosen;
        }

        if (changed)
        {
            logger.LogInformation(
                "Active physical controller changed: {Previous} -> {Current}.",
                previous?.ProductName ?? "None",
                chosen?.ProductName ?? "None");
            ActiveDeviceChanged?.Invoke(this, chosen);
        }

        return Task.FromResult(chosen);
    }

    private static ControllerDeviceInfo? FindExactMatch(
        IEnumerable<ControllerDeviceInfo> candidates,
        string? selectedDeviceId)
    {
        if (string.IsNullOrWhiteSpace(selectedDeviceId))
        {
            return null;
        }

        return candidates.FirstOrDefault(d =>
            string.Equals(d.DeviceId, selectedDeviceId, StringComparison.OrdinalIgnoreCase));
    }

    private static ControllerDeviceInfo? ChooseByPriority(
        IEnumerable<ControllerDeviceInfo> candidates,
        ControllerDeviceInfo? current)
    {
        var list = candidates.ToList();
        if (list.Count == 0)
        {
            return null;
        }

        // Preserve already-active device if still connected to avoid thrashing
        if (current is not null)
        {
            var stillPresent = list.FirstOrDefault(d =>
                string.Equals(d.DeviceId, current.DeviceId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.DevicePath, current.DevicePath, StringComparison.OrdinalIgnoreCase));
            if (stillPresent is not null)
            {
                return stillPresent;
            }
        }

        // Deterministic priority: USB before Bluetooth, Stadia before DS4, then DeviceId
        return list
            .OrderBy(d => d.Transport == ConnectionTransport.Usb ? 0 : 1)
            .ThenBy(d => d.ControllerType == ControllerType.Stadia ? 0 : 1)
            .ThenBy(d => d.DeviceId, StringComparer.OrdinalIgnoreCase)
            .First();
    }
}
