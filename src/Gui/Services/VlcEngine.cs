using System;
using System.IO;
using System.Threading;
using LibVLCSharp.Shared;

namespace DetectorQALab.Gui.Services
{
    public static class VlcEngine
    {
        private static readonly object _lock = new object();
        private static LibVLC? _instance;
        private static bool _coreInitialized = false;
        public static bool IsAvailable { get; private set; }
        public static string LastError { get; private set; } = "";

        public static LibVLC? EnsureInitialized()
        {
            lock (_lock)
            {
                if (_instance != null) return _instance;
                try
                {
                    if (!_coreInitialized)
                    {
                        Core.Initialize();
                        _coreInitialized = true;
                    }
                    _instance = new LibVLC(
                        "--no-video-title-show",
                        "--quiet",
                        "--no-osd",
                        "--avcodec-hw=none",
                        "--no-stats",
                        "--no-snapshot-preview"
                    );
                    IsAvailable = true;
                    LastError = "";
                    DetectorQALab.AppLogger.Info("VlcEngine", "LibVLC успешно инициализирован");
                    return _instance;
                }
                catch (Exception ex)
                {
                    IsAvailable = false;
                    LastError = ex.Message;
                    DetectorQALab.AppLogger.Error("VlcEngine", "Ошибка инициализации LibVLC: " + ex.Message);
                    return null;
                }
            }
        }

        public static Media? CreateMedia(LibVLC vlc, string pathOrUrl, bool loop, bool allowAudio)
        {
            if (string.IsNullOrEmpty(pathOrUrl)) return null;
            Media media;
            if (File.Exists(pathOrUrl))
            {
                media = new Media(vlc, pathOrUrl, FromType.FromPath);
            }
            else
            {
                media = new Media(vlc, new Uri(pathOrUrl));
            }
            if (loop)
            {
                media.AddOption(":input-repeat=65535");
            }
            if (!allowAudio)
            {
                media.AddOption(":no-audio");
            }
            media.AddOption(":no-video-title-show");
            return media;
        }

        public static void DisposeShared()
        {
            lock (_lock)
            {
                if (_instance != null)
                {
                    try { _instance.Dispose(); } catch { }
                    _instance = null;
                }
                IsAvailable = false;
            }
        }
    }

    /// <summary>
    /// Crash-safe single-worker serialized audio player for RSD presets.
    /// All LibVLC MediaPlayer calls execute strictly on one dedicated thread.
    /// </summary>
    public sealed class VlcAudioPlayer : IDisposable
    {
        private enum CmdKind { None, Play, Pause, Stop, Shutdown }

        private readonly object _cmdLock = new object();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _worker;

        private CmdKind _pendingKind = CmdKind.None;
        private string _pendingPath = "";
        private bool _pendingLoop = false;
        private bool _pendingPaused = false;

        private MediaPlayer? _mp;
        private Media? _currentMedia;
        private volatile bool _pauseAfterStart;
        private volatile bool _disposed;

        public VlcAudioPlayer()
        {
            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "VlcAudioWorker"
            };
            _worker.Start();
        }

        public void Play(string pathOrUrl, bool loop, bool startPaused)
        {
            if (_disposed) return;
            lock (_cmdLock)
            {
                if (_disposed) return;
                _pendingKind = CmdKind.Play;
                _pendingPath = pathOrUrl ?? "";
                _pendingLoop = loop;
                _pendingPaused = startPaused;
            }
            _signal.Set();
        }

        public void SetPaused(bool paused)
        {
            if (_disposed) return;
            lock (_cmdLock)
            {
                if (_disposed) return;
                if (_pendingKind == CmdKind.Play)
                {
                    _pendingPaused = paused;
                }
                else
                {
                    _pendingKind = CmdKind.Pause;
                    _pendingPaused = paused;
                }
            }
            _signal.Set();
        }

        public void Stop()
        {
            if (_disposed) return;
            lock (_cmdLock)
            {
                if (_disposed) return;
                _pendingKind = CmdKind.Stop;
                _pendingPath = "";
            }
            _signal.Set();
        }

        private MediaPlayer? EnsurePlayerOnWorker()
        {
            if (_mp != null) return _mp;
            LibVLC? vlc = VlcEngine.EnsureInitialized();
            if (vlc == null) return null;
            _mp = new MediaPlayer(vlc);
            _mp.Playing += (_, __) =>
            {
                if (_pauseAfterStart)
                {
                    _pauseAfterStart = false;
                    SetPaused(true);
                }
            };
            return _mp;
        }

        private void StopAndReleaseMediaOnWorker()
        {
            _pauseAfterStart = false;
            if (_mp != null)
            {
                try { _mp.Stop(); } catch { }
                try { _mp.Media = null; } catch { }
            }
            if (_currentMedia != null)
            {
                try { _currentMedia.Dispose(); } catch { }
                _currentMedia = null;
            }
        }

        private void WorkerLoop()
        {
            while (true)
            {
                _signal.WaitOne();

                CmdKind kind;
                string path;
                bool loop;
                bool paused;

                lock (_cmdLock)
                {
                    kind = _pendingKind;
                    path = _pendingPath;
                    loop = _pendingLoop;
                    paused = _pendingPaused;
                    _pendingKind = CmdKind.None;
                }

                if (kind == CmdKind.None) continue;
                if (kind == CmdKind.Shutdown) break;

                try
                {
                    if (kind == CmdKind.Stop)
                    {
                        StopAndReleaseMediaOnWorker();
                    }
                    else if (kind == CmdKind.Pause)
                    {
                        _pauseAfterStart = false;
                        if (_mp != null) _mp.SetPause(paused);
                    }
                    else if (kind == CmdKind.Play)
                    {
                        StopAndReleaseMediaOnWorker();
                        if (string.IsNullOrEmpty(path)) continue;
                        MediaPlayer? mp = EnsurePlayerOnWorker();
                        LibVLC? vlc = VlcEngine.EnsureInitialized();
                        if (mp == null || vlc == null) continue;

                        Media? next = VlcEngine.CreateMedia(vlc, path, loop, true);
                        if (next == null) continue;
                        _pauseAfterStart = paused;
                        _currentMedia = next;
                        mp.Media = next;
                        mp.Play();
                    }
                }
                catch (Exception ex)
                {
                    DetectorQALab.AppLogger.Warn("VlcAudio", "Ошибка воспроизведения аудио: " + ex.Message);
                }
            }

            StopAndReleaseMediaOnWorker();
            if (_mp != null)
            {
                try { _mp.Dispose(); } catch { }
                _mp = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            lock (_cmdLock)
            {
                _pendingKind = CmdKind.Shutdown;
            }
            _signal.Set();
            try { _worker.Join(1500); } catch { }
            try { _signal.Dispose(); } catch { }
        }
    }
}
