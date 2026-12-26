using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Image = System.Windows.Controls.Image;
using Path = System.Windows.Shapes.Path;

namespace AntigravityPet
{
    public enum LedTheme
    {
        Cyan,
        Electric,
        Gold,
        Rose,
        SleepBlue
    }

    public enum CatPose
    {
        Idle,
        Working,
        Happy,
        Sleeping,
        Alert
    }

    /// <summary>
    /// High-DPI anime sprite animator with smooth crossfades, 60fps breathing,
    /// squash-and-stretch spring bounce, working typing rhythm, subtle hover lean,
    /// and floating anime hearts / cyan sparkles.
    /// </summary>
    public sealed class AnimeCatView : Canvas
    {
        public const double DesignSize = 140.0;

        private readonly Dictionary<CatPose, BitmapImage> _sprites = new Dictionary<CatPose, BitmapImage>();
        private readonly Image _layerBack;
        private readonly Image _layerFront;
        private readonly Canvas _spriteHost;
        private readonly Canvas _particleLayer;
        private readonly Border _alertBadge;

        private readonly ScaleTransform _breathScale;
        private readonly RotateTransform _tiltRotate;
        private readonly TranslateTransform _bounceTrans;
        private readonly ScaleTransform _flipScale;

        private sealed class Particle
        {
            public UIElement Visual;
            public TranslateTransform Trans;
            public ScaleTransform Scale;
            public double Age;
            public double MaxAge;
            public double StartX;
            public double StartY;
            public double DriftX;
            public double RiseSpeed;
        }

        private readonly List<Particle> _particles = new List<Particle>();
        private readonly Random _rng = new Random();

        private CatPose _pose = CatPose.Idle;
        private double _crossfade = 1.0;
        private double _phase;
        private double _bounceY;
        private double _bounceVel;
        private double _squash;
        private double _hoverLean;
        private double _targetLean;
        private double _particleCooldown;

        public AnimeCatView()
        {
            Width = DesignSize;
            Height = DesignSize;
            Background = Brushes.Transparent;
            ClipToBounds = false;

            LoadSprites();

            _spriteHost = new Canvas
            {
                Width = DesignSize,
                Height = DesignSize,
                ClipToBounds = false
            };

            _breathScale = new ScaleTransform(1.0, 1.0, DesignSize * 0.5, DesignSize - 4.0);
            _tiltRotate = new RotateTransform(0.0, DesignSize * 0.5, DesignSize - 12.0);
            _bounceTrans = new TranslateTransform(0.0, 0.0);
            _flipScale = new ScaleTransform(1.0, 1.0, DesignSize * 0.5, DesignSize * 0.5);

            var tg = new TransformGroup();
            tg.Children.Add(_breathScale);
            tg.Children.Add(_tiltRotate);
            tg.Children.Add(_bounceTrans);
            tg.Children.Add(_flipScale);
            _spriteHost.RenderTransform = tg;

            _layerBack = CreateSpriteImage();
            _layerBack.Opacity = 0.0;
            _layerFront = CreateSpriteImage();
            _layerFront.Source = _sprites[CatPose.Idle];
            _layerFront.Opacity = 1.0;

            _spriteHost.Children.Add(_layerBack);
            _spriteHost.Children.Add(_layerFront);

            // Subtle glowing alert badge (!) for waiting / low quota
            _alertBadge = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(236, 26, 20, 12)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(255, 204, 72)),
                BorderThickness = new Thickness(1.6),
                Visibility = Visibility.Collapsed,
                Child = new TextBlock
                {
                    Text = "!",
                    Foreground = new SolidColorBrush(Color.FromRgb(255, 224, 114)),
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    FontWeight = FontWeights.ExtraBold,
                    FontSize = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(255, 196, 48),
                    BlurRadius = 8,
                    ShadowDepth = 0,
                    Opacity = 0.75
                }
            };
            Canvas.SetLeft(_alertBadge, DesignSize - 28);
            Canvas.SetTop(_alertBadge, 10);
            _spriteHost.Children.Add(_alertBadge);

            Children.Add(_spriteHost);

            _particleLayer = new Canvas
            {
                Width = DesignSize,
                Height = DesignSize,
                IsHitTestVisible = false,
                ClipToBounds = false
            };
            Children.Add(_particleLayer);
        }

        private static Image CreateSpriteImage()
        {
            var img = new Image
            {
                Width = DesignSize,
                Height = DesignSize,
                Stretch = Stretch.Uniform
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        private void LoadSprites()
        {
            var idle = LoadBitmap("cat_idle.png");
            var work = LoadBitmap("cat_work.png");
            var happy = LoadBitmap("cat_happy.png");
            var sleep = LoadBitmap("cat_sleep.png");

            _sprites[CatPose.Idle] = idle;
            _sprites[CatPose.Alert] = idle;
            _sprites[CatPose.Working] = work;
            _sprites[CatPose.Happy] = happy;
            _sprites[CatPose.Sleeping] = sleep;
        }

        private static BitmapImage LoadBitmap(string resourceName)
        {
            // 1. Try embedded assembly resource first (zero external file dependency!)
            var asm = Assembly.GetExecutingAssembly();
            using (Stream res = asm.GetManifestResourceStream(resourceName))
            {
                if (res != null)
                {
                    var img = new BitmapImage();
                    img.BeginInit();
                    img.CacheOption = BitmapCacheOption.OnLoad;
                    img.StreamSource = res;
                    img.EndInit();
                    img.Freeze();
                    return img;
                }
            }

            // 2. Fallback to assets folder next to exe
            string dir = System.IO.Path.GetDirectoryName(asm.Location) ?? ".";
            string path = System.IO.Path.Combine(dir, "assets", resourceName);
            var fallback = new BitmapImage();
            fallback.BeginInit();
            fallback.CacheOption = BitmapCacheOption.OnLoad;
            fallback.UriSource = new Uri(path, UriKind.Absolute);
            fallback.EndInit();
            fallback.Freeze();
            return fallback;
        }

        public void SetPose(CatPose pose)
        {
            if (_pose == pose) return;
            _pose = pose;
            _alertBadge.Visibility = (pose == CatPose.Alert) ? Visibility.Visible : Visibility.Collapsed;

            BitmapImage nextImg = _sprites[pose];
            if (!ReferenceEquals(_layerFront.Source, nextImg))
            {
                _layerBack.Source = _layerFront.Source;
                _layerBack.Opacity = 1.0;
                _layerFront.Source = nextImg;
                _layerFront.Opacity = 0.0;
                _crossfade = 0.0;
            }
        }

        public void SetPoseImmediate(CatPose pose)
        {
            _pose = pose;
            _alertBadge.Visibility = (pose == CatPose.Alert) ? Visibility.Visible : Visibility.Collapsed;
            _layerBack.Opacity = 0.0;
            _layerFront.Source = _sprites[pose];
            _layerFront.Opacity = 1.0;
            _crossfade = 1.0;
        }

        public void SetFacingLeft(bool left)
        {
            _flipScale.ScaleX = left ? -1.0 : 1.0;
        }

        public void SetLookHint(double normX)
        {
            _targetLean = Math.Max(-1.0, Math.Min(1.0, normX));
        }

        public void TriggerPetBounce()
        {
            _bounceVel = -5.6;
            _squash = 0.12;
            SpawnParticle(true);
            SpawnParticle(true);
            SpawnParticle(false);
        }

        public void Step(double dt, bool isMoving)
        {
            _phase += dt;

            // Smooth crossfade between anime poses (~140ms)
            if (_crossfade < 1.0)
            {
                _crossfade = Math.Min(1.0, _crossfade + dt * 7.2);
                _layerFront.Opacity = _crossfade;
                _layerBack.Opacity = 1.0 - _crossfade;
            }

            // Smooth cursor lean interpolation
            _hoverLean += (_targetLean - _hoverLean) * Math.Min(1.0, dt * 6.0);

            // Spring bounce + squash-and-stretch physics
            if (Math.Abs(_bounceVel) > 0.01 || Math.Abs(_bounceY) > 0.01)
            {
                _bounceY += _bounceVel * dt * 28.0;
                _bounceVel += 19.5 * dt;
                if (_bounceY >= 0.0)
                {
                    _bounceY = 0.0;
                    if (Math.Abs(_bounceVel) > 1.5)
                    {
                        _bounceVel = -_bounceVel * 0.32;
                        _squash = 0.08;
                    }
                    else
                    {
                        _bounceVel = 0.0;
                    }
                }
            }
            _squash *= Math.Max(0.0, 1.0 - dt * 10.0);

            // Pose-specific lively 60fps micro-motion
            if (_pose == CatPose.Sleeping)
            {
                double b = Math.Sin(_phase * 1.5);
                _breathScale.ScaleY = 1.0 + b * 0.026;
                _breathScale.ScaleX = 1.0 - b * 0.012;
                _tiltRotate.Angle = 0.0;
                _bounceTrans.Y = 0.0;
            }
            else if (_pose == CatPose.Working)
            {
                // Lively anime typing rhythm + subtle holo-coding energy
                double typeBob = Math.Abs(Math.Sin(_phase * 9.0));
                _breathScale.ScaleY = 1.0 + typeBob * 0.022 - _squash;
                _breathScale.ScaleX = 1.0 - typeBob * 0.008 + _squash * 0.6;
                _tiltRotate.Angle = Math.Sin(_phase * 4.5) * 1.6;
                _bounceTrans.Y = _bounceY - typeBob * 1.6;

                _particleCooldown -= dt;
                if (_particleCooldown <= 0)
                {
                    _particleCooldown = 0.65;
                    SpawnParticle(false);
                }
            }
            else if (_pose == CatPose.Happy)
            {
                double joy = Math.Sin(_phase * 5.8);
                _breathScale.ScaleY = 1.0 + joy * 0.026 - _squash;
                _breathScale.ScaleX = 1.0 - joy * 0.012 + _squash * 0.7;
                _tiltRotate.Angle = Math.Sin(_phase * 4.2) * 3.2;
                _bounceTrans.Y = _bounceY;

                _particleCooldown -= dt;
                if (_particleCooldown <= 0)
                {
                    _particleCooldown = 0.7;
                    SpawnParticle(true);
                }
            }
            else if (isMoving)
            {
                // Playful rhythmic trot bounce while strolling!
                double hop = Math.Abs(Math.Sin(_phase * 8.5));
                _breathScale.ScaleY = 1.0 + hop * 0.032 - _squash;
                _breathScale.ScaleX = 1.0 - hop * 0.015 + _squash * 0.5;
                _tiltRotate.Angle = Math.Sin(_phase * 8.5) * 3.5;
                _bounceTrans.Y = _bounceY - hop * 5.2;
            }
            else
            {
                // Calm living anime idle breath + delicate hover lean
                double breath = Math.Sin(_phase * 1.9);
                _breathScale.ScaleY = 1.0 + breath * 0.018 - _squash;
                _breathScale.ScaleX = 1.0 - breath * 0.008 + _squash * 0.6;
                _tiltRotate.Angle = Math.Sin(_phase * 0.9) * 1.1 + _hoverLean * 2.2;
                _bounceTrans.Y = _bounceY;
            }

            UpdateParticles(dt);
        }

        private void SpawnParticle(bool heart)
        {
            if (_particles.Count > 8) return;

            UIElement vis;
            if (heart)
            {
                vis = new Path
                {
                    Data = Geometry.Parse("M 5,9.5 C 5,9.5 0,6.2 0,2.8 C 0,1.2 1.3,0 2.8,0 C 3.9,0 4.7,0.6 5,1.5 C 5.3,0.6 6.1,0 7.2,0 C 8.7,0 10,1.2 10,2.8 C 10,6.2 5,9.5 5,9.5 Z"),
                    Fill = new SolidColorBrush(Color.FromRgb(255, 118, 162)),
                    Effect = new DropShadowEffect { Color = Color.FromRgb(255, 92, 146), BlurRadius = 5, ShadowDepth = 0, Opacity = 0.6 }
                };
            }
            else
            {
                vis = new Path
                {
                    Data = Geometry.Parse("M 4.5,0 L 5.6,3.4 L 9,4.5 L 5.6,5.6 L 4.5,9 L 3.4,5.6 L 0,4.5 L 3.4,3.4 Z"),
                    Fill = new SolidColorBrush(Color.FromRgb(120, 242, 255)),
                    Effect = new DropShadowEffect { Color = Color.FromRgb(46, 232, 255), BlurRadius = 6, ShadowDepth = 0, Opacity = 0.75 }
                };
            }

            var tr = new TranslateTransform();
            var sc = new ScaleTransform(0.75, 0.75, 4.5, 4.5);
            var tg = new TransformGroup();
            tg.Children.Add(sc);
            tg.Children.Add(tr);
            vis.RenderTransform = tg;

            double sx = heart ? (28 + _rng.NextDouble() * 82) : (18 + _rng.NextDouble() * 98);
            double sy = 8 + _rng.NextDouble() * 24;
            tr.X = sx;
            tr.Y = sy;

            _particleLayer.Children.Add(vis);
            _particles.Add(new Particle
            {
                Visual = vis,
                Trans = tr,
                Scale = sc,
                Age = 0,
                MaxAge = 1.15 + _rng.NextDouble() * 0.45,
                StartX = sx,
                StartY = sy,
                DriftX = (_rng.NextDouble() - 0.5) * 18.0,
                RiseSpeed = 22.0 + _rng.NextDouble() * 14.0
            });
        }

        private void UpdateParticles(double dt)
        {
            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                var p = _particles[i];
                p.Age += dt;
                double t = p.Age / p.MaxAge;
                if (t >= 1.0)
                {
                    _particleLayer.Children.Remove(p.Visual);
                    _particles.RemoveAt(i);
                    continue;
                }
                p.Trans.X = p.StartX + p.DriftX * t + Math.Sin(t * Math.PI * 2.4) * 3.0;
                p.Trans.Y = p.StartY - p.RiseSpeed * t;
                double s = 0.65 + 0.45 * Math.Sin(Math.Min(1.0, t * 2.0) * Math.PI * 0.5);
                p.Scale.ScaleX = s;
                p.Scale.ScaleY = s;
                p.Visual.Opacity = t < 0.2 ? (t / 0.2) : (1.0 - (t - 0.2) / 0.8);
            }
        }

        /// <summary>
        /// Creates a crisp 32x32 Windows system tray icon directly from the anime cyber-cat face!
        /// </summary>
        public static Icon CreateTrayIcon()
        {
            var asm = Assembly.GetExecutingAssembly();
            using (Stream res = asm.GetManifestResourceStream("cat_idle.png"))
            {
                if (res != null)
                {
                    using (var src = new Bitmap(res))
                    using (var iconBmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(iconBmp))
                        {
                            g.Clear(System.Drawing.Color.Transparent);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            // Crop snugly onto the cute anime head!
                            g.DrawImage(src, new System.Drawing.Rectangle(0, 0, 32, 32), new System.Drawing.Rectangle(66, 8, 198, 198), GraphicsUnit.Pixel);
                        }
                        IntPtr hIcon = iconBmp.GetHicon();
                        return Icon.FromHandle(hIcon);
                    }
                }
            }
            return SystemIcons.Application;
        }
    }
}
