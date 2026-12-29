using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace DetectorQALab.Gui.Controls
{
    public sealed class SnowOverlayControl : Control
    {
        private sealed class Flake
        {
            public double X, Y, R, Vy, Vx, Drift;
            public int BrushIdx;
        }

        private static readonly IBrush[] DarkBrushes =
        {
            new SolidColorBrush(Color.FromArgb(72, 224, 242, 254)),
            new SolidColorBrush(Color.FromArgb(100, 224, 242, 254)),
            new SolidColorBrush(Color.FromArgb(130, 224, 242, 254)),
            new SolidColorBrush(Color.FromArgb(160, 232, 245, 255)),
            new SolidColorBrush(Color.FromArgb(188, 240, 249, 255))
        };

        private static readonly IBrush[] LightBrushes =
        {
            new SolidColorBrush(Color.FromArgb(65, 118, 170, 232)),
            new SolidColorBrush(Color.FromArgb(92, 118, 170, 232)),
            new SolidColorBrush(Color.FromArgb(118, 110, 162, 228)),
            new SolidColorBrush(Color.FromArgb(145, 102, 154, 222)),
            new SolidColorBrush(Color.FromArgb(170, 96, 148, 218))
        };

        private readonly List<Flake> _flakes = new List<Flake>();
        private readonly Random _rng = new Random();
        private readonly DispatcherTimer _timer;
        private bool _active = false;
        private bool _isLight = false;

        public SnowOverlayControl()
        {
            IsHitTestVisible = false;
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
            _timer.Tick += OnTick;
        }

        public void SetActive(bool active, bool isLight)
        {
            _active = active;
            _isLight = isLight;
            IsVisible = active;
            if (active)
            {
                EnsureFlakes();
                if (!_timer.IsEnabled) _timer.Start();
            }
            else
            {
                _timer.Stop();
            }
            InvalidateVisual();
        }

        private void EnsureFlakes()
        {
            if (_flakes.Count > 0) return;
            double w = Math.Max(1280, Bounds.Width);
            double h = Math.Max(800, Bounds.Height);
            for (int i = 0; i < 34; i++)
            {
                _flakes.Add(new Flake
                {
                    X = _rng.NextDouble() * w,
                    Y = _rng.NextDouble() * h,
                    R = 1.1 + _rng.NextDouble() * 2.1,
                    Vy = 0.6 + _rng.NextDouble() * 1.05,
                    Vx = (_rng.NextDouble() - 0.5) * 0.4,
                    Drift = _rng.NextDouble() * Math.PI * 2,
                    BrushIdx = _rng.Next(DarkBrushes.Length)
                });
            }
        }

        private void OnTick(object? sender, EventArgs e)
        {
            if (!_active || Bounds.Width <= 0 || Bounds.Height <= 0) return;
            if (TopLevel.GetTopLevel(this) is Window win && win.WindowState == WindowState.Minimized) return;
            double w = Bounds.Width;
            double h = Bounds.Height;
            for (int i = 0; i < _flakes.Count; i++)
            {
                Flake f = _flakes[i];
                f.Drift += 0.025;
                f.Y += f.Vy;
                f.X += f.Vx + Math.Sin(f.Drift) * 0.38;
                if (f.Y > h + 8) { f.Y = -8; f.X = _rng.NextDouble() * w; }
                if (f.X > w + 8) f.X = -8;
                if (f.X < -8) f.X = w + 8;
            }
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            if (!_active) return;
            if (TopLevel.GetTopLevel(this) is Window win && win.WindowState == WindowState.Minimized) return;
            IBrush[] palette = _isLight ? LightBrushes : DarkBrushes;
            for (int i = 0; i < _flakes.Count; i++)
            {
                Flake f = _flakes[i];
                context.DrawEllipse(palette[f.BrushIdx], null, new Point(f.X, f.Y), f.R, f.R);
            }
        }
    }
}
