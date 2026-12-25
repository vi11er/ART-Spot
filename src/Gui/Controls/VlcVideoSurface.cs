using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using DetectorQALab.Gui.Services;
using LibVLCSharp.Shared;

namespace DetectorQALab.Gui.Controls
{
    /// <summary>
    /// Crash-safe, zero-airspace LibVLC video surface rendering RV32 frames into an Avalonia WriteableBitmap.
    /// - Single dedicated worker thread serializes ALL LibVLC MediaPlayer calls with latest-wins coalescing.
    /// - Native buffers are NEVER freed while LibVLC is running; retired/active contexts are freed strictly
    ///   on the worker thread AFTER _mp.Stop() synchronously joins all LibVLC vout/decoder threads.
    /// - OnVideoCleanup never dereferences `ref IntPtr opaque` (avoiding LibVLCSharp's void*/void** signature bug).
    /// - Old WriteableBitmaps are disposed asynchronously after Avalonia's render thread finishes using them.
    /// </summary>
    public sealed class VlcVideoSurface : UserControl, IDisposable
    {
        private enum CmdKind { None, Play, Pause, Stop, Shutdown }

        private sealed class VideoFrameContext
        {
            public const int SlotCount = 4;
            public readonly object CopyLock = new object();
            public readonly int Width;
            public readonly int Height;
            public readonly int Pitch;
            public readonly int BufferBytes;
            public readonly IntPtr[] Slots = new IntPtr[SlotCount];
            public IntPtr UiBuffer;
            public int SlotIndex;
            public bool CleanedUp;

            public VideoFrameContext(int w, int h, int pitch)
            {
                Width = w;
                Height = h;
                Pitch = pitch;
                BufferBytes = checked(pitch * h);
                // Extra 8-row SIMD guard tail so LibVLC swscale/AVX never writes past allocation
                int allocBytes = checked(pitch * (h + 8));
                for (int i = 0; i < SlotCount; i++)
                {
                    Slots[i] = Marshal.AllocHGlobal(allocBytes);
                }
                UiBuffer = Marshal.AllocHGlobal(allocBytes);
            }

            public bool OwnsSlot(IntPtr ptr)
            {
                if (ptr == IntPtr.Zero) return false;
                for (int i = 0; i < SlotCount; i++)
                {
                    if (Slots[i] == ptr) return true;
                }
                return false;
            }

            public void FreeNativeLocked()
            {
                CleanedUp = true;
                for (int i = 0; i < SlotCount; i++)
                {
                    if (Slots[i] != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(Slots[i]);
                        Slots[i] = IntPtr.Zero;
                    }
                }
                if (UiBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(UiBuffer);
                    UiBuffer = IntPtr.Zero;
                }
            }
        }

        private readonly Image _frameImage;
        private readonly object _cmdLock = new object();
        private readonly object _ctxListLock = new object();
        private readonly List<VideoFrameContext> _allocatedContexts = new List<VideoFrameContext>();
        private readonly AutoResetEvent _signal = new AutoResetEvent(false);
        private readonly Thread _worker;

        // Pinned delegate fields so GC never collects callbacks while native LibVLC holds function pointers
        private readonly MediaPlayer.LibVLCVideoFormatCb _formatCb;
        private readonly MediaPlayer.LibVLCVideoCleanupCb _cleanupCb;
        private readonly MediaPlayer.LibVLCVideoLockCb _lockCb;
        private readonly MediaPlayer.LibVLCVideoUnlockCb _unlockCb;
        private readonly MediaPlayer.LibVLCVideoDisplayCb _displayCb;

        private CmdKind _pendingKind = CmdKind.None;
        private string _pendingPath = "";
        private bool _pendingLoop = true;
        private bool _pendingAllowAudio = false;
        private bool _pendingPaused = false;

        private MediaPlayer? _mp;
        private Media? _currentMedia;
        private VideoFrameContext? _activeCtx;
        private WriteableBitmap? _bitmap;
        private int _framePending = 0;
        private volatile bool _pauseAfterFirstFrame = false;
        private volatile bool _suppressDisplay = false;
        private volatile bool _disposed = false;
        private string _activePath = "";

        public int MaxDecodeWidth { get; set; } = 1280;
        public string ActivePath => _activePath;

        public VlcVideoSurface()
        {
            _frameImage = new Image
            {
                Stretch = Stretch.Uniform,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
            };
            Content = _frameImage;

            _formatCb = OnVideoFormat;
            _cleanupCb = OnVideoCleanup;
            _lockCb = OnVideoLock;
            _unlockCb = OnVideoUnlock;
            _displayCb = OnVideoDisplay;

            _worker = new Thread(WorkerLoop)
            {
                IsBackground = true,
                Name = "VlcVideoWorker"
            };
            _worker.Start();
        }

        public void PlayMedia(string pathOrUrl, bool loop, bool allowAudio, bool startPaused)
        {
            if (_disposed) return;
            if (string.IsNullOrEmpty(pathOrUrl))
            {
                StopMedia();
                return;
            }
            _activePath = pathOrUrl;
            lock (_cmdLock)
            {
                if (_disposed) return;
                _pendingKind = CmdKind.Play;
                _pendingPath = pathOrUrl;
                _pendingLoop = loop;
                _pendingAllowAudio = allowAudio;
                _pendingPaused = startPaused;
            }
            _signal.Set();
        }

        public void SetPaused(bool paused)
        {
            if (_disposed) return;
            _pauseAfterFirstFrame = false;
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

        public void StopMedia()
        {
            if (_disposed) return;
            _activePath = "";
            _pauseAfterFirstFrame = false;

            Dispatcher.UIThread.Post(() =>
            {
                WriteableBitmap? old = _bitmap;
                _bitmap = null;
                _frameImage.Source = null;
                ScheduleBitmapDispose(old);
            });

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

            MediaPlayer mp = new MediaPlayer(vlc);
            mp.SetVideoFormatCallbacks(_formatCb, _cleanupCb);
            mp.SetVideoCallbacks(_lockCb, _unlockCb, _displayCb);
            _mp = mp;
            return _mp;
        }

        private void StopAndReleaseMediaOnWorker()
        {
            _pauseAfterFirstFrame = false;
            _suppressDisplay = true;
            // IMPORTANT: Keep _activeCtx intact until AFTER _mp.Stop() returns!
            // LibVLC's vmem plugin calls OnVideoLock for in-flight frames during teardown and
            // does NOT null-check planes[0]; freeing or nulling _activeCtx before Stop() causes
            // msvcrt.dll memcpy(NULL, ...) AccessViolationException.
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
            Volatile.Write(ref _activeCtx, null);
            FreeAllContextsOnWorker();
        }

        private void FreeAllContextsOnWorker()
        {
            List<VideoFrameContext> toFree;
            lock (_ctxListLock)
            {
                if (_allocatedContexts.Count == 0) return;
                toFree = new List<VideoFrameContext>(_allocatedContexts);
                _allocatedContexts.Clear();
            }
            foreach (VideoFrameContext ctx in toFree)
            {
                lock (ctx.CopyLock)
                {
                    ctx.FreeNativeLocked();
                }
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
                bool allowAudio;
                bool paused;

                lock (_cmdLock)
                {
                    kind = _pendingKind;
                    path = _pendingPath;
                    loop = _pendingLoop;
                    allowAudio = _pendingAllowAudio;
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
                        _pauseAfterFirstFrame = false;
                        if (_mp != null) _mp.SetPause(paused);
                    }
                    else if (kind == CmdKind.Play)
                    {
                        StopAndReleaseMediaOnWorker();
                        if (string.IsNullOrEmpty(path)) continue;

                        // Coalesce if a newer command already arrived while stopping previous video
                        bool superseded;
                        lock (_cmdLock) { superseded = _pendingKind != CmdKind.None; }
                        if (superseded) continue;

                        MediaPlayer? mp = EnsurePlayerOnWorker();
                        LibVLC? vlc = VlcEngine.EnsureInitialized();
                        if (mp == null || vlc == null) continue;

                        Media? next = VlcEngine.CreateMedia(vlc, path, loop, allowAudio);
                        if (next == null) continue;

                        _pauseAfterFirstFrame = paused;
                        _suppressDisplay = false;
                        _currentMedia = next;
                        mp.Media = next;
                        mp.Play();
                    }
                }
                catch (Exception ex)
                {
                    DetectorQALab.AppLogger.Warn("VlcVideo", "Ошибка управления видео: " + ex.Message);
                }
            }

            StopAndReleaseMediaOnWorker();
            if (_mp != null)
            {
                try { _mp.Dispose(); } catch { }
                _mp = null;
            }
        }

        private uint OnVideoFormat(ref IntPtr opaque, IntPtr chroma, ref uint width, ref uint height, ref uint pitches, ref uint lines)
        {
            if (_disposed || width == 0 || height == 0) return 0;

            byte[] rv32 = new byte[] { (byte)'R', (byte)'V', (byte)'3', (byte)'2' };
            Marshal.Copy(rv32, 0, chroma, 4);

            uint targetW = width;
            uint targetH = height;
            if (MaxDecodeWidth > 0 && targetW > (uint)MaxDecodeWidth)
            {
                double scale = (double)MaxDecodeWidth / targetW;
                targetW = (uint)Math.Max(16, ((int)(targetW * scale) / 16) * 16);
                targetH = (uint)Math.Max(16, ((int)(targetH * scale) / 4) * 4);
            }
            else
            {
                targetW = (uint)Math.Max(16, (targetW / 16) * 16);
                targetH = (uint)Math.Max(16, (targetH / 4) * 4);
            }

            uint pitch = targetW * 4;
            VideoFrameContext ctx = new VideoFrameContext((int)targetW, (int)targetH, (int)pitch);
            lock (_ctxListLock)
            {
                _allocatedContexts.Add(ctx);
            }
            Volatile.Write(ref _activeCtx, ctx);

            width = targetW;
            height = targetH;
            pitches = pitch;
            lines = targetH;

            Dispatcher.UIThread.Post(() =>
            {
                if (_disposed || Volatile.Read(ref _activeCtx) != ctx) return;
                WriteableBitmap nextBmp = new WriteableBitmap(
                    new PixelSize(ctx.Width, ctx.Height),
                    new Vector(96, 96),
                    PixelFormat.Bgra8888,
                    AlphaFormat.Opaque
                );
                WriteableBitmap? prev = _bitmap;
                _bitmap = nextBmp;
                _frameImage.Source = nextBmp;
                ScheduleBitmapDispose(prev);
            }, DispatcherPriority.Send);

            return 1;
        }

        private void OnVideoCleanup(ref IntPtr opaque)
        {
            // Intentionally do NOT read or write `opaque`:
            // LibVLC's C signature is `void (*)(void *opaque)` while LibVLCSharp 3.x declares `ref IntPtr` (void**).
            // All native frame contexts are freed deterministically on _worker right after _mp.Stop() returns.
        }

        private IntPtr OnVideoLock(IntPtr opaque, IntPtr planes)
        {
            VideoFrameContext? ctx = Volatile.Read(ref _activeCtx);
            if (ctx == null || ctx.CleanedUp) return IntPtr.Zero;

            int idx = (int)((uint)Interlocked.Increment(ref ctx.SlotIndex) % VideoFrameContext.SlotCount);
            IntPtr ptr = ctx.Slots[idx];
            if (ptr == IntPtr.Zero) return IntPtr.Zero;
            Marshal.WriteIntPtr(planes, ptr);
            return ptr;
        }

        private void OnVideoUnlock(IntPtr opaque, IntPtr picture, IntPtr planes)
        {
        }

        private unsafe void OnVideoDisplay(IntPtr opaque, IntPtr picture)
        {
            if (_disposed || _suppressDisplay || picture == IntPtr.Zero) return;

            VideoFrameContext? ctx = Volatile.Read(ref _activeCtx);
            if (ctx == null || !ctx.OwnsSlot(picture)) return;

            bool shouldPause = false;
            lock (ctx.CopyLock)
            {
                if (ctx.CleanedUp || ctx.UiBuffer == IntPtr.Zero || ctx.BufferBytes <= 0 || !ctx.OwnsSlot(picture)) return;
                Buffer.MemoryCopy(picture.ToPointer(), ctx.UiBuffer.ToPointer(), ctx.BufferBytes, ctx.BufferBytes);
                if (_pauseAfterFirstFrame)
                {
                    _pauseAfterFirstFrame = false;
                    shouldPause = true;
                }
            }

            if (shouldPause)
            {
                SetPaused(true);
            }

            if (Interlocked.Exchange(ref _framePending, 1) == 0)
            {
                VideoFrameContext ctxSnap = ctx;
                Dispatcher.UIThread.Post(() => RenderPendingFrame(ctxSnap), DispatcherPriority.Render);
            }
        }

        private unsafe void RenderPendingFrame(VideoFrameContext ctx)
        {
            Interlocked.Exchange(ref _framePending, 0);
            if (_disposed || Volatile.Read(ref _activeCtx) != ctx) return;

            lock (ctx.CopyLock)
            {
                if (ctx.CleanedUp || _bitmap == null || ctx.UiBuffer == IntPtr.Zero) return;
                if (_bitmap.PixelSize.Width != ctx.Width || _bitmap.PixelSize.Height != ctx.Height) return;

                try
                {
                    using (ILockedFramebuffer fb = _bitmap.Lock())
                    {
                        int rows = ctx.Height;
                        int srcPitch = ctx.Pitch;
                        int dstPitch = fb.RowBytes;
                        byte* src = (byte*)ctx.UiBuffer.ToPointer();
                        byte* dst = (byte*)fb.Address.ToPointer();

                        if (srcPitch == dstPitch)
                        {
                            Buffer.MemoryCopy(src, dst, (long)dstPitch * rows, (long)srcPitch * rows);
                        }
                        else
                        {
                            int copyBytes = Math.Min(srcPitch, dstPitch);
                            for (int y = 0; y < rows; y++)
                            {
                                Buffer.MemoryCopy(src + (long)y * srcPitch, dst + (long)y * dstPitch, dstPitch, copyBytes);
                            }
                        }
                    }
                    _frameImage.InvalidateVisual();
                }
                catch
                {
                }
            }
        }

        public static void ScheduleBitmapDispose(Bitmap? bmp)
        {
            if (bmp == null) return;
            Task.Delay(350).ContinueWith(_ =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    try { bmp.Dispose(); } catch { }
                }, DispatcherPriority.Background);
            });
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
            try { _worker.Join(2000); } catch { }
            try { _signal.Dispose(); } catch { }

            WriteableBitmap? old = _bitmap;
            _bitmap = null;
            try { old?.Dispose(); } catch { }
        }
    }
}
