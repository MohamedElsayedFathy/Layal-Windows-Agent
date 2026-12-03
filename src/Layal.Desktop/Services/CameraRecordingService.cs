using System;
using System.Globalization;
using System.IO;
using OpenCvSharp;

namespace Layal.Services;

/// <summary>
/// Writes explicitly consented, silent camera video to the current user's local
/// application-data directory. It never captures audio or sends frames over a network.
/// </summary>
public sealed class CameraRecordingService : IDisposable
{
    private const double FramesPerSecond = 8d;
    private readonly object _sync = new();
    private VideoWriter? _writer;
    private DateTimeOffset _startedAt;
    private OpenCvSharp.Size _frameSize;
    private string? _currentPath;
    private bool _disposed;
    private long _existingStorageBytes;

    public bool IsRecording
    {
        get { lock (_sync) return _writer is not null; }
    }

    public string? CurrentPath
    {
        get { lock (_sync) return _currentPath; }
    }

    public static string GetRecordingDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
            throw new InvalidOperationException("The current user's local application-data directory is unavailable.");

        return Path.Combine(localAppData, "Layal", "CameraRecordings");
    }

    /// <summary>Starts a silent local recording and writes the approved first frame.</summary>
    public string Start(byte[] firstFrameJpeg)
    {
        ArgumentNullException.ThrowIfNull(firstFrameJpeg);
        if (firstFrameJpeg.Length == 0)
            throw new ArgumentException("A non-empty camera frame is required.", nameof(firstFrameJpeg));

        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_writer is not null)
                throw new InvalidOperationException("A camera recording is already active.");

            using var firstFrame = Cv2.ImDecode(firstFrameJpeg, ImreadModes.Color);
            if (firstFrame.Empty() || firstFrame.Width <= 0 || firstFrame.Height <= 0)
                throw new InvalidDataException("The first camera frame is not a valid JPEG image.");

            var directory = GetRecordingDirectory();
            Directory.CreateDirectory(directory);
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("The local camera-recording directory cannot be a reparse point.");

            _existingStorageBytes = GetStoredRecordingBytes(directory);
            if (CameraRecordingPolicy.HasReachedStorageLimit(_existingStorageBytes, CameraRecordingPolicy.MaximumRecordingBytes))
                throw new InvalidOperationException("The 500 MiB local recording budget is full. Open the recording folder and explicitly export or delete older clips before recording again.");

            var timestamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var path = Path.Combine(directory, $"layal-camera-{timestamp}-{Guid.NewGuid():N}.avi");
            var candidate = new VideoWriter();
            try
            {
                var opened = candidate.Open(
                    path,
                    VideoWriter.FourCC('M', 'J', 'P', 'G'),
                    FramesPerSecond,
                    new OpenCvSharp.Size(firstFrame.Width, firstFrame.Height),
                    isColor: true);
                if (!opened)
                    throw new InvalidOperationException("The local MJPEG video writer could not be opened on this Windows device.");

                candidate.Write(firstFrame);
                _writer = candidate;
                _frameSize = new OpenCvSharp.Size(firstFrame.Width, firstFrame.Height);
                _startedAt = DateTimeOffset.UtcNow;
                _currentPath = path;
                return path;
            }
            catch
            {
                candidate.Dispose();
                TryDelete(path);
                throw;
            }
        }
    }

    /// <summary>
    /// Adds a preview frame. Safety limits or lifecycle boundaries stop the writer.
    /// </summary>
    public bool WriteJpegFrame(
        byte[] jpegFrame,
        bool privacyShieldEnabled,
        bool applicationExiting,
        bool windowClosing = false)
    {
        ArgumentNullException.ThrowIfNull(jpegFrame);
        lock (_sync)
        {
            if (_writer is null)
                return false;

            var elapsed = DateTimeOffset.UtcNow - _startedAt;
            if (ShouldStopRecording(privacyShieldEnabled, applicationExiting, windowClosing, elapsed))
            {
                StopCore();
                return false;
            }

            using var frame = Cv2.ImDecode(jpegFrame, ImreadModes.Color);
            if (frame.Empty())
                return true;

            if (frame.Width != _frameSize.Width || frame.Height != _frameSize.Height)
            {
                using var normalized = new Mat();
                Cv2.Resize(frame, normalized, _frameSize, 0, 0, InterpolationFlags.Area);
                _writer.Write(normalized);
            }
            else
            {
                _writer.Write(frame);
            }

            if (ShouldStopRecording(
                    privacyShieldEnabled, applicationExiting, windowClosing,
                    DateTimeOffset.UtcNow - _startedAt))
            {
                StopCore();
                return false;
            }

            return true;
        }
    }

    /// <summary>Stops writing and returns the completed local file path, if any.</summary>
    public string? Stop()
    {
        lock (_sync)
            return StopCore();
    }

    private string? StopCore()
    {
        var completedPath = _currentPath;
        try { _writer?.Release(); }
        finally
        {
            _writer?.Dispose();
            _writer = null;
            _currentPath = null;
            _frameSize = default;
            _existingStorageBytes = 0;
        }

        return completedPath;
    }

    private bool ShouldStopRecording(
        bool privacyShieldEnabled,
        bool applicationExiting,
        bool windowClosing,
        TimeSpan elapsed)
    {
        var currentBytes = GetCurrentFileLength();
        return CameraRecordingPolicy.ShouldStop(
                   privacyShieldEnabled, applicationExiting, windowClosing, elapsed, currentBytes) ||
               CameraRecordingPolicy.HasReachedStorageLimit(_existingStorageBytes, currentBytes);
    }

    private static long GetStoredRecordingBytes(string directory)
    {
        long total = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "layal-camera-*.avi", SearchOption.TopDirectoryOnly))
        {
            var attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("A camera recording cannot be a reparse point.");

            var length = new FileInfo(path).Length;
            if (length < 0)
                throw new IOException("A camera recording has an invalid file length.");

            if (CameraRecordingPolicy.HasReachedStorageLimit(total, length))
                return CameraRecordingPolicy.MaximumTotalRecordingBytes;

            total += length;
        }

        return total;
    }

    private long GetCurrentFileLength()
    {
        if (string.IsNullOrWhiteSpace(_currentPath))
            return 0;
        try { return File.Exists(_currentPath) ? new FileInfo(_currentPath).Length : 0; }
        catch { return CameraRecordingPolicy.MaximumRecordingBytes; }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch { /* Preserve the original writer error; the incomplete file remains user-local. */ }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            StopCore();
            _disposed = true;
        }
    }
}
