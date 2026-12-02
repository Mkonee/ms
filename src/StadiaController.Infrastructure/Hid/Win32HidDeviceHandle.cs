using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using StadiaController.Infrastructure.Native;

namespace StadiaController.Infrastructure.Hid;

public sealed class Win32HidDeviceHandle : IAsyncDisposable
{
    private readonly SafeFileHandle _handle;
    private readonly ThreadPoolBoundHandle _boundHandle;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private int _disposed;

    private Win32HidDeviceHandle(SafeFileHandle handle)
    {
        _handle = handle;
        _boundHandle = ThreadPoolBoundHandle.BindHandle(_handle);
    }

    public static Win32HidDeviceHandle Open(string devicePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(devicePath);

        var handle = HidNativeMethods.CreateFileW(
            devicePath,
            HidNativeMethods.GENERIC_READ | HidNativeMethods.GENERIC_WRITE,
            HidNativeMethods.FILE_SHARE_READ | HidNativeMethods.FILE_SHARE_WRITE,
            nint.Zero,
            HidNativeMethods.OPEN_EXISTING,
            HidNativeMethods.FILE_FLAG_OVERLAPPED,
            nint.Zero);

        if (handle.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            handle.Dispose();
            throw new Win32Exception(err, $"Unable to open HID device '{devicePath}' (Win32 error {err}).");
        }

        return new Win32HidDeviceHandle(handle);
    }

    public unsafe Task<int> ReadReportAsync(byte[] buffer, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        ArgumentNullException.ThrowIfNull(buffer);

        var tcs = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        NativeOverlapped* overlapped = null;
        CancellationTokenRegistration ctr = default;

        overlapped = _boundHandle.AllocateNativeOverlapped(
            (errorCode, numBytes, nativeOverlapped) =>
            {
                ctr.Dispose();
                _boundHandle.FreeNativeOverlapped(nativeOverlapped);

                if (errorCode == 0)
                {
                    tcs.TrySetResult((int)numBytes);
                }
                else if (errorCode == HidNativeMethods.ERROR_OPERATION_ABORTED)
                {
                    tcs.TrySetCanceled(cancellationToken);
                }
                else if (errorCode == HidNativeMethods.ERROR_DEVICE_NOT_CONNECTED ||
                         errorCode == HidNativeMethods.ERROR_GEN_FAILURE)
                {
                    tcs.TrySetResult(0);
                }
                else
                {
                    tcs.TrySetException(new Win32Exception((int)errorCode));
                }
            },
            state: null,
            pinData: buffer);

        fixed (byte* pBuffer = buffer)
        {
            var ok = HidNativeMethods.ReadFile(
                _handle,
                pBuffer,
                (uint)buffer.Length,
                out var bytesRead,
                overlapped);

            var err = ok ? 0 : Marshal.GetLastWin32Error();

            if (!ok && err != HidNativeMethods.ERROR_IO_PENDING)
            {
                _boundHandle.FreeNativeOverlapped(overlapped);

                if (err == HidNativeMethods.ERROR_DEVICE_NOT_CONNECTED ||
                    err == HidNativeMethods.ERROR_GEN_FAILURE)
                {
                    return Task.FromResult(0);
                }

                if (err == HidNativeMethods.ERROR_OPERATION_ABORTED)
                {
                    return Task.FromCanceled<int>(cancellationToken);
                }

                return Task.FromException<int>(new Win32Exception(err));
            }

            if (ok)
            {
                // Synchronous completion: callback will still run via IOCP when bound,
                // unless file handle skips IOCP; ThreadPoolBoundHandle routes via IOCP.
                _ = bytesRead;
            }
        }

        if (cancellationToken.CanBeCanceled)
        {
            ctr = cancellationToken.Register(static state =>
            {
                var (self, ov) = ((Win32HidDeviceHandle, nint))state!;
                if (Volatile.Read(ref self._disposed) == 0)
                {
                    _ = HidNativeMethods.CancelIoEx(self._handle, ov);
                }
            }, (this, (nint)overlapped));
        }

        return tcs.Task;
    }

    public async Task WriteOutputReportAsync(ReadOnlyMemory<byte> report, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        await _writeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var payload = report.ToArray();
            await WriteOverlappedInternalAsync(payload, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private unsafe Task WriteOverlappedInternalAsync(byte[] payload, CancellationToken cancellationToken)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        NativeOverlapped* overlapped = null;
        CancellationTokenRegistration ctr = default;

        overlapped = _boundHandle.AllocateNativeOverlapped(
            (errorCode, _, nativeOverlapped) =>
            {
                ctr.Dispose();
                _boundHandle.FreeNativeOverlapped(nativeOverlapped);

                if (errorCode == 0)
                {
                    tcs.TrySetResult();
                }
                else if (errorCode == HidNativeMethods.ERROR_OPERATION_ABORTED)
                {
                    tcs.TrySetCanceled(cancellationToken);
                }
                else
                {
                    tcs.TrySetException(new Win32Exception((int)errorCode));
                }
            },
            state: null,
            pinData: payload);

        fixed (byte* pPayload = payload)
        {
            var ok = HidNativeMethods.WriteFile(
                _handle,
                pPayload,
                (uint)payload.Length,
                out _,
                overlapped);

            var err = ok ? 0 : Marshal.GetLastWin32Error();
            if (!ok && err != HidNativeMethods.ERROR_IO_PENDING)
            {
                _boundHandle.FreeNativeOverlapped(overlapped);

                // Fallback to HidD_SetOutputReport if WriteFile is rejected by some BT HID stacks
                if (HidNativeMethods.HidD_SetOutputReport(_handle, payload, (uint)payload.Length))
                {
                    return Task.CompletedTask;
                }

                return Task.FromException(new Win32Exception(err));
            }
        }

        if (cancellationToken.CanBeCanceled)
        {
            ctr = cancellationToken.Register(static state =>
            {
                var (self, ov) = ((Win32HidDeviceHandle, nint))state!;
                if (Volatile.Read(ref self._disposed) == 0)
                {
                    _ = HidNativeMethods.CancelIoEx(self._handle, ov);
                }
            }, (this, (nint)overlapped));
        }

        return tcs.Task;
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            try
            {
                _ = HidNativeMethods.CancelIoEx(_handle, nint.Zero);
            }
            catch
            {
                // Ignore cancellation errors during teardown
            }

            _boundHandle.Dispose();
            _handle.Dispose();
            _writeLock.Dispose();
        }

        return ValueTask.CompletedTask;
    }
}
