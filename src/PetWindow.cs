using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;

namespace AntigravityPet
{
    public sealed class PetWindow : Window
    {
        private readonly PetSettings _settings;
        private readonly UsageService _usageService;
        private readonly AgentStateWatcher _agentWatcher;

        private readonly DispatcherTimer _frameTimer;
        private readonly DispatcherTimer _usageTimer;
        private readonly DispatcherTimer _clockTimer;
        private readonly Stopwatch _frameClock = Stopwatch.StartNew();

        private WinForms.NotifyIcon _trayIcon;
        private System.Drawing.Icon _trayNativeIcon;
        private WinForms.ContextMenuStrip _contextMenu;

        // UI Elements
        private StackPanel _rootStack;
        private Canvas _speechLayer;
        private Border _speechBubble;
        private TextBlock _speechText;
        private Canvas _catStage;
        private Viewbox _catViewbox;
        private VectorCatRig _catRig;
        private Border _meterCard;
        private Ellipse _statusDot;
        private TextBlock _statusLabel;
        private StackPanel _actionIconsStrip;
        private RotateTransform _refreshSpin;
        private System.Windows.Shapes.Path _expandChevronPath;
        private StackPanel _rowsContainer;
        private StackPanel _expandedContainer;
        private TextBlock _expandedFooterText;

        // Data & Interaction State
        private UsageSnapshot _lastSnapshot;
        private AgentActivity _currentActivity = new AgentActivity();
        private bool _isRefreshing;
        private bool _isTucked;
        private bool _isDragging;
        private bool _movedDuringDrag;
        private Point _dragStartScreen;
        private double _dragStartLeft;
        private double _dragStartTop;

        // Smooth 60fps Behavior State
        private readonly Random _rng = new Random();
        private double _catStageX = 52;
        private double _catTargetX = 52;
        private bool _catFacingLeft;
        private bool _isPacingOnPerch;
        private double _paceCooldownSec = 6.5;
        private double _roamVelocityX;
        private double _roamPauseSec = 5.0;
        private DateTime _petHappyUntilUtc = DateTime.MinValue;
        private DateTime _speechHideUtc = DateTime.MinValue;
        private double _speechTargetOpacity;
        private DateTime _lastInteractionUtc = DateTime.UtcNow;
        private DateTime _nextBlinkUtc = DateTime.UtcNow.AddSeconds(3.5);
        private DateTime _blinkEndUtc = DateTime.MinValue;
        private string _lastAgentEventKey = "";

        private const double CardWidth = 236.0;

        private static readonly string[] PurrLines = new[]
        {
            "Purr~ *bzzrt*",
            "All systems purring",
            "0 tokens, 100% vibes",
            "*happy cyber-trill*",
            "*boops your cursor*"
        };

        public PetWindow(PetSettings settings)
        {
            _settings = settings;
            _usageService = new UsageService();
            _agentWatcher = new AgentStateWatcher();
            _agentWatcher.ActivityChanged += OnAgentActivityChanged;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = _settings.AlwaysOnTop;
            Opacity = _settings.Opacity;
            Title = "Antigravity CyberCat";

            BuildUi();
            ApplyScale();
            SetupTrayIcon();
            PositionWindow();

            // Silky ~60fps animation & smooth glide loop
            _frameTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _frameTimer.Tick += OnFrameTick;
            _frameTimer.Start();

            // 1Hz clock for live countdowns & hook freshness
            _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _clockTimer.Tick += OnClockTick;
            _clockTimer.Start();

            // Quota refresh loop (default 60s, 0 tokens!)
            _usageTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_settings.RefreshIntervalSeconds) };
            _usageTimer.Tick += (s, e) => TriggerUsageRefresh(false);
            _usageTimer.Start();

            Loaded += (s, e) =>
            {
                HideFromAltTab();
                TriggerUsageRefresh(false);
                ShowSpeech("Ready to code!", 3.0);
            };

            Closing += (s, e) => Cleanup();
        }

        private void BuildUi()
        {
            _rootStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Width = CardWidth + 24,
                Margin = new Thickness(12, 6, 12, 14)
            };

            // 1. Minimalist floating speech pill (smooth opacity fade!)
            _speechLayer = new Canvas
            {
                Width = CardWidth,
                Height = 28,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 2),
                IsHitTestVisible = false
            };

            _speechBubble = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(232, 18, 22, 32)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(56, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(10, 4, 10, 5),
                Opacity = 0.0,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0, 0, 0),
                    BlurRadius = 12,
                    ShadowDepth = 3,
                    Opacity = 0.45
                }
            };

            _speechText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(Color.FromRgb(234, 240, 248)),
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxWidth = CardWidth - 24
            };
            _speechBubble.Child = _speechText;
            _speechLayer.Children.Add(_speechBubble);
            _rootStack.Children.Add(_speechLayer);

            // 2. High-DPI Rigged Vector Cat Stage (paws overlap cleanly onto the card rim!)
            _catStage = new Canvas
            {
                Width = CardWidth,
                Height = 114,
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                ClipToBounds = false
            };
            Panel.SetZIndex(_catStage, 10);

            _catRig = new VectorCatRig();
            _catViewbox = new Viewbox
            {
                Child = _catRig,
                Stretch = Stretch.Uniform,
                Cursor = Cursors.Hand,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0, 0, 0),
                    BlurRadius = 10,
                    ShadowDepth = 3,
                    Opacity = 0.42
                }
            };
            _catViewbox.MouseLeftButtonDown += OnDragStart;
            _catViewbox.MouseMove += OnDragMove;
            _catViewbox.MouseLeftButtonUp += OnCatMouseUp;
            _catViewbox.MouseRightButtonUp += OnShowContextMenu;
            _catViewbox.MouseEnter += (s, e) => { _lastInteractionUtc = DateTime.UtcNow; };

            _catStage.Children.Add(_catViewbox);
            _rootStack.Children.Add(_catStage);

            // 3. Sleek Frosted-Glass Minimal Usage Pill
            var cardBg = new LinearGradientBrush(
                Color.FromArgb(236, 20, 25, 36),
                Color.FromArgb(232, 12, 15, 22),
                new Point(0, 0),
                new Point(0, 1)
            );
            var cardRim = new LinearGradientBrush(
                Color.FromArgb(72, 255, 255, 255),
                Color.FromArgb(26, 255, 255, 255),
                new Point(0, 0),
                new Point(0, 1)
            );

            _meterCard = new Border
            {
                Width = CardWidth,
                Background = cardBg,
                BorderBrush = cardRim,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(16),
                HorizontalAlignment = HorizontalAlignment.Center,
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(0, 0, 0),
                    BlurRadius = 22,
                    ShadowDepth = 6,
                    Opacity = 0.55
                }
            };
            _meterCard.MouseLeftButtonDown += OnDragStart;
            _meterCard.MouseMove += OnDragMove;
            _meterCard.MouseLeftButtonUp += OnCardMouseUp;
            _meterCard.MouseRightButtonUp += OnShowContextMenu;
            _meterCard.MouseEnter += (s, e) => { _actionIconsStrip.Opacity = 1.0; };
            _meterCard.MouseLeave += (s, e) => { _actionIconsStrip.Opacity = _settings.Expanded ? 0.85 : 0.42; };

            var contentPad = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(14, 12, 14, 11)
            };

            // Subtle header row
            var headerGrid = new Grid { Margin = new Thickness(0, 0, 0, 9) };
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _statusDot = new Ellipse
            {
                Width = 6.5,
                Height = 6.5,
                Fill = new SolidColorBrush(Color.FromRgb(56, 236, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0),
                Effect = new DropShadowEffect
                {
                    Color = Color.FromRgb(56, 236, 255),
                    BlurRadius = 6,
                    ShadowDepth = 0,
                    Opacity = 0.7
                }
            };
            Grid.SetColumn(_statusDot, 0);
            headerGrid.Children.Add(_statusDot);

            _statusLabel = new TextBlock
            {
                Text = "Antigravity",
                Foreground = new SolidColorBrush(Color.FromRgb(226, 234, 245)),
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(_statusLabel, 1);
            headerGrid.Children.Add(_statusLabel);

            // Crisp vector icon buttons (no clunky symbol fonts!)
            _actionIconsStrip = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = _settings.Expanded ? 0.85 : 0.42
            };

            _refreshSpin = new RotateTransform(0, 6, 6);
            var refreshIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 9.8,3.6 A 4.4,4.4 0 1 0 10.2,7.2 M 9.8,1.5 L 9.8,3.9 L 7.4,3.9"),
                Stroke = new SolidColorBrush(Color.FromRgb(186, 200, 220)),
                StrokeThickness = 1.4,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12,
                RenderTransform = _refreshSpin
            };
            _actionIconsStrip.Children.Add(MakeVectorButton(refreshIcon, "Refresh quota now (0 tokens)", () => TriggerUsageRefresh(true)));

            _expandChevronPath = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse(_settings.Expanded ? "M 2.5,7.5 L 6,4 L 9.5,7.5" : "M 2.5,4.5 L 6,8 L 9.5,4.5"),
                Stroke = new SolidColorBrush(Color.FromRgb(186, 200, 220)),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 12,
                Height = 12
            };
            _actionIconsStrip.Children.Add(MakeVectorButton(_expandChevronPath, "Toggle details", ToggleExpanded));

            var dotsCanvas = new Canvas { Width = 12, Height = 12 };
            for (int i = 0; i < 3; i++)
            {
                var dot = new Ellipse
                {
                    Width = 2.3,
                    Height = 2.3,
                    Fill = new SolidColorBrush(Color.FromRgb(186, 200, 220))
                };
                Canvas.SetLeft(dot, 1.2 + i * 3.7);
                Canvas.SetTop(dot, 4.9);
                dotsCanvas.Children.Add(dot);
            }
            _actionIconsStrip.Children.Add(MakeVectorButton(dotsCanvas, "Settings & options", ShowContextMenuAtCursor));

            Grid.SetColumn(_actionIconsStrip, 2);
            headerGrid.Children.Add(_actionIconsStrip);
            contentPad.Children.Add(headerGrid);

            // Quota rows
            _rowsContainer = new StackPanel { Orientation = Orientation.Vertical };
            _rowsContainer.Children.Add(new TextBlock
            {
                Text = "Syncing quota...",
                Foreground = new SolidColorBrush(Color.FromRgb(138, 152, 174)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 11,
                Margin = new Thickness(0, 2, 0, 2)
            });
            contentPad.Children.Add(_rowsContainer);

            // Expanded drawer (hidden in crisp compact mode!)
            _expandedContainer = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Visibility = _settings.Expanded ? Visibility.Visible : Visibility.Collapsed,
                Margin = new Thickness(0, 6, 0, 0)
            };
            contentPad.Children.Add(_expandedContainer);

            _expandedFooterText = new TextBlock
            {
                Text = "",
                Foreground = new SolidColorBrush(Color.FromRgb(110, 124, 146)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 9.5,
                Margin = new Thickness(0, 7, 0, 0),
                Visibility = _settings.Expanded ? Visibility.Visible : Visibility.Collapsed
            };
            contentPad.Children.Add(_expandedFooterText);

            _meterCard.Child = contentPad;
            _meterCard.Visibility = _settings.ShowMeter ? Visibility.Visible : Visibility.Collapsed;
            _rootStack.Children.Add(_meterCard);

            Content = _rootStack;
        }

        private Border MakeVectorButton(UIElement icon, string tooltip, Action onClick)
        {
            var hit = new Border
            {
                Width = 22,
                Height = 20,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = tooltip,
                Margin = new Thickness(2, 0, 0, 0),
                Child = icon
            };
            hit.MouseEnter += (s, e) => hit.Background = new SolidColorBrush(Color.FromArgb(32, 255, 255, 255));
            hit.MouseLeave += (s, e) => hit.Background = Brushes.Transparent;
            hit.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            hit.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return hit;
        }

        private Border MakePillButton(string text, Action onClick)
        {
            var b = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8, 3.5, 8, 4),
                Margin = new Thickness(0, 0, 5, 0),
                Cursor = Cursors.Hand
            };
            b.Child = new TextBlock
            {
                Text = text,
                Foreground = new SolidColorBrush(Color.FromRgb(212, 224, 240)),
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10
            };
            b.MouseEnter += (s, e) =>
            {
                b.Background = new SolidColorBrush(Color.FromArgb(48, 255, 255, 255));
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(110, 56, 236, 255));
            };
            b.MouseLeave += (s, e) =>
            {
                b.Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255));
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255));
            };
            b.MouseLeftButtonDown += (s, e) => { e.Handled = true; };
            b.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (onClick != null) onClick();
            };
            return b;
        }

        private double ScaleFactor()
        {
            if (_settings.PetScale <= 2) return 0.68; // Compact (~109x95)
            if (_settings.PetScale >= 4) return 1.02; // Large (~163x143)
            return 0.84;                              // Medium default (~134x118)
        }

        private void ApplyScale()
        {
            double sf = ScaleFactor();
            double w = VectorCatRig.DesignWidth * sf;
            double h = VectorCatRig.DesignHeight * sf;
            _catViewbox.Width = w;
            _catViewbox.Height = h;
            _catStage.Height = h;
            // Overlap kitty's cute bottom paws right onto the frosted glass top rim!
            _catStage.Margin = new Thickness(0, 0, 0, -Math.Round(15.5 * sf));

            _catStageX = Math.Max(0, Math.Min(CardWidth - w, (CardWidth - w) / 2.0));
            _catTargetX = _catStageX;
            Canvas.SetLeft(_catViewbox, _catStageX);
            Canvas.SetTop(_catViewbox, 0);
            CenterSpeechBubble();
        }

        private void CenterSpeechBubble()
        {
            _speechBubble.Measure(new Size(CardWidth, 40));
            double bw = _speechBubble.DesiredSize.Width;
            double catCenter = _catStageX + (_catViewbox.Width / 2.0);
            double bx = Math.Max(2, Math.Min(CardWidth - bw - 2, catCenter - bw / 2.0));
            Canvas.SetLeft(_speechBubble, bx);
            Canvas.SetTop(_speechBubble, 2);
        }

        private void PositionWindow()
        {
            var workArea = SystemParameters.WorkArea;
            if (_settings.HasSavedPosition)
            {
                double x = _settings.WindowLeft;
                double y = _settings.WindowTop;
                double minX = SystemParameters.VirtualScreenLeft;
                double minY = SystemParameters.VirtualScreenTop;
                double maxX = minX + SystemParameters.VirtualScreenWidth - 120;
                double maxY = minY + SystemParameters.VirtualScreenHeight - 120;
                Left = Math.Max(minX, Math.Min(maxX, x));
                Top = Math.Max(minY, Math.Min(maxY, y));
            }
            else
            {
                Left = workArea.Right - (CardWidth + 40);
                Top = workArea.Bottom - 292;
            }
        }

        private void ResetPosition()
        {
            _settings.HasSavedPosition = false;
            PositionWindow();
            SavePosition();
            ShowSpeech("Back on my perch!", 2.4);
        }

        // --- Dragging & Petting ---
        private void OnDragStart(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left) return;
            _isDragging = true;
            _movedDuringDrag = false;
            _lastInteractionUtc = DateTime.UtcNow;
            _dragStartScreen = PointToScreen(e.GetPosition(this));
            _dragStartLeft = Left;
            _dragStartTop = Top;
            ((UIElement)sender).CaptureMouse();
            e.Handled = true;
        }

        private void OnDragMove(object sender, MouseEventArgs e)
        {
            if (!_isDragging) return;
            Point nowScreen = PointToScreen(e.GetPosition(this));
            double dx = nowScreen.X - _dragStartScreen.X;
            double dy = nowScreen.Y - _dragStartScreen.Y;
            if (Math.Abs(dx) > 4 || Math.Abs(dy) > 4)
            {
                _movedDuringDrag = true;
                Left = _dragStartLeft + dx;
                Top = _dragStartTop + dy;
            }
        }

        private void OnCatMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            e.Handled = true;

            if (_movedDuringDrag) SavePosition();
            else PetTheCat();
        }

        private void OnCardMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_isDragging) return;
            _isDragging = false;
            ((UIElement)sender).ReleaseMouseCapture();
            e.Handled = true;

            if (_movedDuringDrag) SavePosition();
            else if (e.ClickCount >= 2) ToggleExpanded();
        }

        private void SavePosition()
        {
            _settings.WindowLeft = Left;
            _settings.WindowTop = Top;
            _settings.HasSavedPosition = true;
            _settings.Save();
        }

        public void PetTheCat()
        {
            _lastInteractionUtc = DateTime.UtcNow;
            _petHappyUntilUtc = DateTime.UtcNow.AddSeconds(3.0);
            _isPacingOnPerch = false;
            _roamVelocityX = 0;
            _catRig.TriggerPetBounce();
            ShowSpeech(PurrLines[_rng.Next(PurrLines.Length)], 3.0);
            SyncCatState();
        }

        public void ShowSpeech(string text, double seconds)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _speechTargetOpacity = 0.0;
                return;
            }
            _speechText.Text = text;
            CenterSpeechBubble();
            _speechTargetOpacity = 1.0;
            _speechHideUtc = DateTime.UtcNow.AddSeconds(seconds);
        }

        public void ToggleExpanded()
        {
            _settings.Expanded = !_settings.Expanded;
            _settings.Save();
            ApplyExpandedChrome();
            RenderUsageUi();
            RebuildContextMenuChecks();
        }

        private void ApplyExpandedChrome()
        {
            _expandChevronPath.Data = Geometry.Parse(_settings.Expanded ? "M 2.5,7.5 L 6,4 L 9.5,7.5" : "M 2.5,4.5 L 6,8 L 9.5,4.5");
            _expandedContainer.Visibility = _settings.Expanded ? Visibility.Visible : Visibility.Collapsed;
            _expandedFooterText.Visibility = _settings.Expanded ? Visibility.Visible : Visibility.Collapsed;
            _actionIconsStrip.Opacity = _settings.Expanded ? 0.85 : 0.42;
        }

        // --- Live Agent Hook Reactions ---
        private void OnAgentActivityChanged(AgentActivity act)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _currentActivity = _agentWatcher.GetEffectiveActivity();
                string key = act.State + "|" + act.Detail + "|" + act.UpdatedAtUtc.Ticks;
                if (key != _lastAgentEventKey)
                {
                    _lastAgentEventKey = key;
                    _lastInteractionUtc = DateTime.UtcNow;

                    if (act.State == "thinking" || act.State == "tool_use")
                    {
                        string suffix = string.IsNullOrEmpty(act.Model) ? "" : " · " + act.Model;
                        ShowSpeech(act.Detail + suffix, 4.0);
                    }
                    else if (act.State == "waiting")
                    {
                        ShowSpeech("Needs your input!", 8.0);
                    }
                    else if (act.State == "done")
                    {
                        _petHappyUntilUtc = DateTime.UtcNow.AddSeconds(4.2);
                        _catRig.TriggerPetBounce();
                        ShowSpeech("All done!", 4.5);
                        TriggerUsageRefresh(false);
                    }
                    else if (act.State == "error")
                    {
                        ShowSpeech("Hit a snag!", 5.0);
                    }
                }
                UpdateHeaderAndTheme();
                SyncCatState();
            }));
        }

        // --- Usage Refresh (0 tokens) ---
        public void TriggerUsageRefresh(bool manual)
        {
            if (_isRefreshing) return;
            _isRefreshing = true;
            if (manual) ShowSpeech("Checking quota...", 2.0);
            UpdateExpandedFooter();

            _usageService.RefreshAsync(snap =>
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    _isRefreshing = false;
                    if (snap != null && snap.Success)
                    {
                        _lastSnapshot = snap;
                        if (manual) ShowSpeech("Quota updated", 2.0);
                    }
                    else if (_lastSnapshot == null && snap != null)
                    {
                        _lastSnapshot = snap;
                    }
                    RenderUsageUi();
                    UpdateHeaderAndTheme();
                }));
            });
        }

        // --- 60fps Animation Frame Loop ---
        private void OnFrameTick(object sender, EventArgs e)
        {
            double dt = _frameClock.Elapsed.TotalSeconds;
            _frameClock.Restart();
            if (dt > 0.08) dt = 0.08;

            // Smooth speech bubble opacity fade
            if (DateTime.UtcNow > _speechHideUtc) _speechTargetOpacity = 0.0;
            double diffOp = _speechTargetOpacity - _speechBubble.Opacity;
            if (Math.Abs(diffOp) > 0.01)
            {
                _speechBubble.Opacity += diffOp * Math.Min(1.0, dt * 10.0);
            }
            else
            {
                _speechBubble.Opacity = _speechTargetOpacity;
            }

            // Smooth spin on refresh icon while syncing
            if (_isRefreshing)
            {
                _refreshSpin.Angle = (_refreshSpin.Angle + 300.0 * dt) % 360.0;
            }
            else if (Math.Abs(_refreshSpin.Angle) > 0.5)
            {
                _refreshSpin.Angle = 0;
            }

            // Subtle cursor eye-tracking!
            if (!_isTucked && !_isDragging && !IsSleeping())
            {
                try
                {
                    var cur = WinForms.Cursor.Position;
                    var source = PresentationSource.FromVisual(this);
                    double dpiX = (source != null && source.CompositionTarget != null) ? source.CompositionTarget.TransformToDevice.M11 : 1.0;
                    double dpiY = (source != null && source.CompositionTarget != null) ? source.CompositionTarget.TransformToDevice.M22 : 1.0;
                    double cx = (Left + _catStageX + _catViewbox.Width * 0.5) * dpiX;
                    double cy = (Top + 65) * dpiY;
                    double dx = (cur.X - cx) / 320.0;
                    double dy = (cur.Y - cy) / 260.0;
                    _catRig.SetLookTarget(dx, dy);
                }
                catch { }
            }
            else
            {
                _catRig.SetLookTarget(0, 0);
            }

            bool isMoving = false;
            if (!_isDragging && !_isTucked)
            {
                isMoving = StepMovement(dt);
            }

            SyncCatState();
            _catRig.Step(dt, isMoving);
        }

        private void OnClockTick(object sender, EventArgs e)
        {
            _agentWatcher.PollFile();
            _currentActivity = _agentWatcher.GetEffectiveActivity();

            if (_lastSnapshot != null && (_settings.Expanded || DateTime.UtcNow.Second % 15 == 0))
            {
                RenderUsageUi();
            }
            else
            {
                UpdateExpandedFooter();
            }
            UpdateHeaderAndTheme();
        }

        private bool IsSleeping()
        {
            if (_currentActivity.State != "idle") return false;
            if (DateTime.UtcNow < _petHappyUntilUtc) return false;
            return (DateTime.UtcNow - _lastInteractionUtc).TotalSeconds > 210;
        }

        private bool IsLowQuota()
        {
            return _lastSnapshot != null && _lastSnapshot.Success && _lastSnapshot.LowestGeminiRemaining() < 0.15;
        }

        private LedTheme GetCurrentLedTheme()
        {
            string st = _currentActivity.State;
            if (st == "error") return LedTheme.Rose;
            if (st == "waiting") return LedTheme.Gold;
            if (st == "thinking" || st == "tool_use") return LedTheme.Electric;
            if (DateTime.UtcNow < _petHappyUntilUtc) return LedTheme.Cyan;
            if (IsLowQuota()) return LedTheme.Rose;
            if (IsSleeping()) return LedTheme.SleepBlue;
            return LedTheme.Cyan;
        }

        private bool StepMovement(double dt)
        {
            bool activeAgent = _currentActivity.State == "thinking" || _currentActivity.State == "tool_use" || _currentActivity.State == "waiting";
            bool busy = activeAgent || DateTime.UtcNow < _petHappyUntilUtc || IsSleeping() || IsMouseOver;

            double catW = _catViewbox.Width;
            double center = Math.Max(0, (CardWidth - catW) / 2.0);

            if (_settings.MoveMode == MovementMode.Still || busy)
            {
                _isPacingOnPerch = false;
                _roamVelocityX = 0;
                if (activeAgent && Math.Abs(_catStageX - center) > 1.0)
                {
                    _catStageX += (center - _catStageX) * Math.Min(1.0, dt * 6.0);
                    Canvas.SetLeft(_catViewbox, _catStageX);
                    CenterSpeechBubble();
                }
                _catFacingLeft = false;
                _catRig.SetFacingLeft(false);
                return false;
            }

            if (_settings.MoveMode == MovementMode.PerchAndPace)
            {
                double minX = 2;
                double maxX = Math.Max(minX, CardWidth - catW - 2);
                if (maxX <= minX + 12) return false;

                if (_isPacingOnPerch)
                {
                    double diff = _catTargetX - _catStageX;
                    if (Math.Abs(diff) <= 1.2)
                    {
                        _catStageX = _catTargetX;
                        _isPacingOnPerch = false;
                        _catFacingLeft = false;
                        _catRig.SetFacingLeft(false);
                        _paceCooldownSec = 6.0 + _rng.NextDouble() * 9.0;
                    }
                    else
                    {
                        _catFacingLeft = diff < 0;
                        _catRig.SetFacingLeft(_catFacingLeft);
                        double step = Math.Sign(diff) * Math.Min(Math.Abs(diff), 34.0 * dt);
                        _catStageX += step;
                    }
                    Canvas.SetLeft(_catViewbox, _catStageX);
                    CenterSpeechBubble();
                    return _isPacingOnPerch;
                }
                else
                {
                    _paceCooldownSec -= dt;
                    if (_paceCooldownSec <= 0)
                    {
                        _catTargetX = minX + _rng.NextDouble() * (maxX - minX);
                        if (Math.Abs(_catTargetX - _catStageX) > 14) _isPacingOnPerch = true;
                        else _paceCooldownSec = 5.0 + _rng.NextDouble() * 6.0;
                    }
                    return false;
                }
            }
            else if (_settings.MoveMode == MovementMode.FreeRoam)
            {
                _isPacingOnPerch = false;
                if (Math.Abs(_catStageX - center) > 1.0)
                {
                    _catStageX += (center - _catStageX) * Math.Min(1.0, dt * 6.0);
                    Canvas.SetLeft(_catViewbox, _catStageX);
                }

                var wa = SystemParameters.WorkArea;
                if (_roamPauseSec > 0)
                {
                    _roamPauseSec -= dt;
                    if (_roamPauseSec <= 0)
                    {
                        _roamVelocityX = (_rng.Next(2) == 0 ? 1 : -1) * 32.0;
                        _catFacingLeft = _roamVelocityX < 0;
                        _catRig.SetFacingLeft(_catFacingLeft);
                    }
                    return false;
                }
                else
                {
                    Left += _roamVelocityX * dt;
                    if (Left < wa.Left + 12)
                    {
                        Left = wa.Left + 12;
                        _roamVelocityX = Math.Abs(_roamVelocityX);
                        _catFacingLeft = false;
                        _catRig.SetFacingLeft(false);
                    }
                    else if (Left + ActualWidth > wa.Right - 12)
                    {
                        Left = wa.Right - ActualWidth - 12;
                        _roamVelocityX = -Math.Abs(_roamVelocityX);
                        _catFacingLeft = true;
                        _catRig.SetFacingLeft(true);
                    }

                    if (_rng.NextDouble() < dt * 0.14)
                    {
                        _roamVelocityX = 0;
                        _roamPauseSec = 5.0 + _rng.NextDouble() * 8.0;
                        _catRig.SetFacingLeft(false);
                    }
                    return Math.Abs(_roamVelocityX) > 0.1;
                }
            }
            return false;
        }

        private void SyncCatState()
        {
            _catRig.ApplyLedTheme(GetCurrentLedTheme());

            string st = _currentActivity.State;
            if (st == "thinking" || st == "tool_use")
            {
                _catRig.SetPose(CatPose.Working);
                return;
            }
            if (st == "waiting" || st == "error")
            {
                _catRig.SetPose(CatPose.Alert);
                return;
            }
            if (DateTime.UtcNow < _petHappyUntilUtc || st == "done")
            {
                _catRig.SetPose(CatPose.Happy);
                return;
            }
            if (IsSleeping())
            {
                _catRig.SetPose(CatPose.Sleeping);
                return;
            }
            if (IsLowQuota())
            {
                _catRig.SetPose(CatPose.Alert);
                return;
            }

            DateTime now = DateTime.UtcNow;
            if (now >= _nextBlinkUtc)
            {
                _blinkEndUtc = now.AddMilliseconds(160);
                _nextBlinkUtc = now.AddSeconds(2.8 + _rng.NextDouble() * 4.2);
            }
            _catRig.SetPose(now < _blinkEndUtc ? CatPose.Blink : CatPose.Idle);
        }

        private void UpdateHeaderAndTheme()
        {
            Color dotColor;
            string label;

            switch (_currentActivity.State)
            {
                case "thinking":
                    dotColor = Color.FromRgb(110, 224, 255);
                    label = string.IsNullOrEmpty(_currentActivity.Model)
                        ? "Thinking..."
                        : ("Thinking · " + _currentActivity.Model);
                    break;
                case "tool_use":
                    dotColor = Color.FromRgb(154, 138, 255);
                    label = _currentActivity.Detail;
                    break;
                case "waiting":
                    dotColor = Color.FromRgb(255, 204, 68);
                    label = "Needs your input";
                    break;
                case "done":
                    dotColor = Color.FromRgb(64, 238, 184);
                    label = "Task complete";
                    break;
                case "error":
                    dotColor = Color.FromRgb(255, 96, 132);
                    label = "Agent error";
                    break;
                default:
                    if (IsLowQuota())
                    {
                        dotColor = Color.FromRgb(255, 96, 132);
                        label = "Low quota";
                    }
                    else if (IsSleeping())
                    {
                        dotColor = Color.FromRgb(108, 168, 242);
                        label = "Antigravity · Zzz";
                    }
                    else
                    {
                        dotColor = Color.FromRgb(56, 236, 255);
                        label = "Antigravity";
                    }
                    break;
            }

            _statusDot.Fill = new SolidColorBrush(dotColor);
            var fx = _statusDot.Effect as DropShadowEffect;
            if (fx != null) fx.Color = dotColor;
            _statusLabel.Text = label;
        }

        private void RenderUsageUi()
        {
            _rowsContainer.Children.Clear();
            _expandedContainer.Children.Clear();

            if (_lastSnapshot == null)
            {
                _rowsContainer.Children.Add(new TextBlock
                {
                    Text = "Syncing quota...",
                    Foreground = new SolidColorBrush(Color.FromRgb(138, 152, 174)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 11
                });
                UpdateExpandedFooter();
                return;
            }

            if (!_lastSnapshot.Success)
            {
                _rowsContainer.Children.Add(new TextBlock
                {
                    Text = "Quota offline: " + _lastSnapshot.ErrorMessage,
                    Foreground = new SolidColorBrush(Color.FromRgb(255, 132, 152)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10.5,
                    TextWrapping = TextWrapping.Wrap
                });
                UpdateExpandedFooter();
                return;
            }

            if (!_settings.Expanded)
            {
                // Sleek calm compact bars
                int rowIndex = 0;
                foreach (var group in _lastSnapshot.Groups)
                {
                    bool isGemini = group.Name != null && group.Name.IndexOf("Gemini", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isGemini)
                    {
                        foreach (var b in group.Buckets)
                        {
                            string tag = string.Equals(b.Window, "5h", StringComparison.OrdinalIgnoreCase) ? "Gemini 5h" :
                                         string.Equals(b.Window, "weekly", StringComparison.OrdinalIgnoreCase) ? "Gemini Wk" :
                                         group.ShortName;
                            _rowsContainer.Children.Add(BuildCompactRow(tag, b, rowIndex == 0));
                            rowIndex++;
                        }
                    }
                    else
                    {
                        QuotaBucket primary = null;
                        foreach (var b in group.Buckets)
                        {
                            if (!b.Disabled) { primary = b; break; }
                        }
                        if (primary == null && group.Buckets.Count > 0) primary = group.Buckets[0];
                        if (primary != null)
                        {
                            string suffix = string.Equals(primary.Window, "5h", StringComparison.OrdinalIgnoreCase) ? " 5h" :
                                            string.Equals(primary.Window, "weekly", StringComparison.OrdinalIgnoreCase) ? " Wk" : "";
                            _rowsContainer.Children.Add(BuildCompactRow(group.ShortName + suffix, primary, rowIndex == 0));
                            rowIndex++;
                        }
                    }
                }
            }
            else
            {
                // Full detailed breakdown
                for (int gi = 0; gi < _lastSnapshot.Groups.Count; gi++)
                {
                    var group = _lastSnapshot.Groups[gi];
                    _rowsContainer.Children.Add(new TextBlock
                    {
                        Text = group.Name,
                        Foreground = new SolidColorBrush(Color.FromRgb(186, 202, 224)),
                        FontFamily = new FontFamily("Segoe UI Semibold"),
                        FontSize = 10.5,
                        Margin = new Thickness(0, gi == 0 ? 0 : 8, 0, 4)
                    });

                    foreach (var b in group.Buckets)
                    {
                        _rowsContainer.Children.Add(BuildDetailedRow(b));
                    }
                }

                _expandedContainer.Children.Add(new Border
                {
                    Height = 1,
                    Background = new SolidColorBrush(Color.FromArgb(30, 255, 255, 255)),
                    Margin = new Thickness(0, 2, 0, 8)
                });

                if (!string.IsNullOrEmpty(_lastSnapshot.AccountLabel))
                {
                    _expandedContainer.Children.Add(new TextBlock
                    {
                        Text = _lastSnapshot.AccountLabel,
                        Foreground = new SolidColorBrush(Color.FromRgb(142, 158, 182)),
                        FontFamily = new FontFamily("Segoe UI"),
                        FontSize = 10,
                        Margin = new Thickness(0, 0, 0, 7),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }

                var actions = new StackPanel { Orientation = Orientation.Horizontal };
                actions.Children.Add(MakePillButton("Pet", PetTheCat));
                actions.Children.Add(MakePillButton("Sync", () => TriggerUsageRefresh(true)));
                actions.Children.Add(MakePillButton(ModeShortLabel(), CycleMoveMode));
                actions.Children.Add(MakePillButton("Tuck", ToggleTuck));
                _expandedContainer.Children.Add(actions);
            }

            UpdateExpandedFooter();
        }

        private UIElement BuildCompactRow(string label, QuotaBucket bucket, bool isFirst)
        {
            var panel = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, isFirst ? 0 : 7, 0, 0)
            };

            var top = new Grid { Margin = new Thickness(0, 0, 0, 3.5) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            top.Children.Add(new TextBlock
            {
                Text = label,
                Foreground = new SolidColorBrush(Color.FromRgb(194, 206, 224)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5
            });

            string cd = UsageService.FormatCountdown(bucket.ResetTimeUtc);
            if (!string.IsNullOrEmpty(cd))
            {
                var resetTb = new TextBlock
                {
                    Text = cd,
                    Foreground = new SolidColorBrush(Color.FromRgb(118, 134, 156)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 10,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 7, 0)
                };
                Grid.SetColumn(resetTb, 1);
                top.Children.Add(resetTb);
            }

            var pctTb = new TextBlock
            {
                Text = bucket.Disabled ? "paused" : (bucket.Percent + "%"),
                Foreground = GetPercentBrush(bucket),
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10.5,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pctTb, 2);
            top.Children.Add(pctTb);

            panel.Children.Add(top);
            panel.Children.Add(BuildProgressBar(bucket, 4.2));
            return panel;
        }

        private UIElement BuildDetailedRow(QuotaBucket bucket)
        {
            var panel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 0, 0, 7) };

            var top = new Grid { Margin = new Thickness(0, 0, 0, 3) };
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            string title = string.Equals(bucket.Window, "5h", StringComparison.OrdinalIgnoreCase) ? "5-Hour Window" :
                           string.Equals(bucket.Window, "weekly", StringComparison.OrdinalIgnoreCase) ? "Weekly Limit" :
                           bucket.Name;

            top.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(Color.FromRgb(204, 216, 232)),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 10.5
            });

            var rightTb = new TextBlock
            {
                Text = bucket.Disabled ? "Weekly cap hit" : (bucket.Percent + "% left"),
                Foreground = GetPercentBrush(bucket),
                FontFamily = new FontFamily("Segoe UI Semibold"),
                FontSize = 10.5
            };
            Grid.SetColumn(rightTb, 1);
            top.Children.Add(rightTb);
            panel.Children.Add(top);

            panel.Children.Add(BuildProgressBar(bucket, 4.8));

            string cd = UsageService.FormatCountdown(bucket.ResetTimeUtc);
            string localReset = UsageService.FormatLocalReset(bucket.ResetTimeUtc);
            string sub = !string.IsNullOrEmpty(cd) ? (cd + " · " + localReset) : (bucket.Disabled ? "Waiting for weekly reset" : "");
            if (!string.IsNullOrEmpty(sub))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = sub,
                    Foreground = new SolidColorBrush(Color.FromRgb(116, 132, 156)),
                    FontFamily = new FontFamily("Segoe UI"),
                    FontSize = 9.5,
                    Margin = new Thickness(0, 2.5, 0, 0)
                });
            }

            return panel;
        }

        private Border BuildProgressBar(QuotaBucket bucket, double height)
        {
            var track = new Border
            {
                Height = height,
                CornerRadius = new CornerRadius(height / 2.0),
                Background = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                ClipToBounds = true
            };

            double frac = bucket.Disabled ? 0.0 : Math.Max(0.0, Math.Min(1.0, bucket.RemainingFraction));
            if (frac > 0.0)
            {
                double maxW = CardWidth - 30;
                double fillW = Math.Max(4.0, maxW * frac);
                track.Child = new Border
                {
                    Width = fillW,
                    Height = height,
                    CornerRadius = new CornerRadius(height / 2.0),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Background = GetBarFillBrush(bucket)
                };
            }
            return track;
        }

        private static Brush GetPercentBrush(QuotaBucket b)
        {
            if (b.Disabled) return new SolidColorBrush(Color.FromRgb(132, 144, 164));
            if (b.RemainingFraction <= 0.01) return new SolidColorBrush(Color.FromRgb(255, 112, 138));
            if (b.RemainingFraction < 0.25) return new SolidColorBrush(Color.FromRgb(255, 144, 116));
            if (b.RemainingFraction < 0.55) return new SolidColorBrush(Color.FromRgb(255, 206, 94));
            return new SolidColorBrush(Color.FromRgb(116, 238, 245));
        }

        private static Brush GetBarFillBrush(QuotaBucket b)
        {
            if (b.RemainingFraction < 0.20)
                return new LinearGradientBrush(Color.FromRgb(255, 92, 128), Color.FromRgb(255, 142, 98), 0);
            if (b.RemainingFraction < 0.50)
                return new LinearGradientBrush(Color.FromRgb(255, 186, 64), Color.FromRgb(255, 222, 108), 0);
            return new LinearGradientBrush(Color.FromRgb(54, 232, 236), Color.FromRgb(104, 168, 255), 0);
        }

        private void UpdateExpandedFooter()
        {
            string interval = _settings.RefreshIntervalSeconds < 60
                ? (_settings.RefreshIntervalSeconds + "s")
                : ((_settings.RefreshIntervalSeconds / 60) + "m");

            string text;
            if (_isRefreshing)
            {
                text = "Syncing quota (0 tokens)...";
            }
            else if (_lastSnapshot == null)
            {
                text = string.Format("Auto-sync {0} · 0 tokens", interval);
            }
            else
            {
                int ageSec = Math.Max(0, (int)(DateTime.UtcNow - _lastSnapshot.FetchedAtUtc).TotalSeconds);
                string age = ageSec < 60 ? (ageSec + "s ago") : ((ageSec / 60) + "m ago");
                text = string.Format("Synced {0} · every {1} · 0 tokens", age, interval);
            }
            _expandedFooterText.Text = text;
            _meterCard.ToolTip = text;
        }

        private string ModeShortLabel()
        {
            switch (_settings.MoveMode)
            {
                case MovementMode.FreeRoam: return "Roam";
                case MovementMode.Still: return "Still";
                default: return "Perch";
            }
        }

        private void CycleMoveMode()
        {
            _settings.MoveMode = (MovementMode)(((int)_settings.MoveMode + 1) % 3);
            _settings.Save();
            _isPacingOnPerch = false;
            _roamVelocityX = 0;
            string name = _settings.MoveMode == MovementMode.FreeRoam ? "Free Roam"
                        : _settings.MoveMode == MovementMode.Still ? "Still Mode"
                        : "Perch & Pace";
            ShowSpeech(name, 2.2);
            RenderUsageUi();
            RebuildContextMenuChecks();
        }

        public void ToggleTuck()
        {
            _isTucked = !_isTucked;
            if (_isTucked) Hide();
            else
            {
                Show();
                Activate();
                _lastInteractionUtc = DateTime.UtcNow;
                _catRig.TriggerPetBounce();
                ShowSpeech("I'm back!", 2.2);
            }
            RebuildContextMenuChecks();
        }

        // --- System Tray & Context Menu ---
        private void SetupTrayIcon()
        {
            _contextMenu = BuildContextMenu();
            _trayNativeIcon = VectorCatRig.CreateTrayIcon();
            _trayIcon = new WinForms.NotifyIcon
            {
                Icon = _trayNativeIcon,
                Text = "Antigravity CyberCat — Usage Meter",
                Visible = true,
                ContextMenuStrip = _contextMenu
            };
            _trayIcon.MouseClick += (s, e) =>
            {
                if (e.Button == WinForms.MouseButtons.Left)
                {
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        if (_isTucked) ToggleTuck();
                        else { Activate(); PetTheCat(); }
                    }));
                }
            };
        }

        private void OnShowContextMenu(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            ShowContextMenuAtCursor();
        }

        private void ShowContextMenuAtCursor()
        {
            RebuildContextMenuChecks();
            _contextMenu.Show(WinForms.Cursor.Position);
        }

        private WinForms.ToolStripMenuItem _miExpand;
        private WinForms.ToolStripMenuItem _miShowMeter;
        private WinForms.ToolStripMenuItem _miTopmost;
        private WinForms.ToolStripMenuItem _miStartup;
        private WinForms.ToolStripMenuItem _miTuck;
        private readonly Dictionary<MovementMode, WinForms.ToolStripMenuItem> _miModes = new Dictionary<MovementMode, WinForms.ToolStripMenuItem>();
        private readonly Dictionary<int, WinForms.ToolStripMenuItem> _miIntervals = new Dictionary<int, WinForms.ToolStripMenuItem>();
        private readonly Dictionary<int, WinForms.ToolStripMenuItem> _miScales = new Dictionary<int, WinForms.ToolStripMenuItem>();
        private readonly Dictionary<int, WinForms.ToolStripMenuItem> _miOpacities = new Dictionary<int, WinForms.ToolStripMenuItem>();

        private WinForms.ContextMenuStrip BuildContextMenu()
        {
            var menu = new WinForms.ContextMenuStrip();

            var miPet = new WinForms.ToolStripMenuItem("Pet CyberCat");
            miPet.Click += (s, e) => Dispatcher.BeginInvoke(new Action(PetTheCat));
            menu.Items.Add(miPet);

            var miRefresh = new WinForms.ToolStripMenuItem("Refresh Usage Now");
            miRefresh.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => TriggerUsageRefresh(true)));
            menu.Items.Add(miRefresh);

            _miExpand = new WinForms.ToolStripMenuItem("Expanded Usage Details");
            _miExpand.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleExpanded));
            menu.Items.Add(_miExpand);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            var modeSub = new WinForms.ToolStripMenuItem("Cat Movement");
            AddModeItem(modeSub, MovementMode.PerchAndPace, "Perch & Pace (above meter)");
            AddModeItem(modeSub, MovementMode.FreeRoam, "Free Roam (across taskbar)");
            AddModeItem(modeSub, MovementMode.Still, "Still / Focused");
            menu.Items.Add(modeSub);

            var intSub = new WinForms.ToolStripMenuItem("Refresh Interval");
            AddIntervalItem(intSub, 30, "Every 30 seconds");
            AddIntervalItem(intSub, 60, "Every 1 minute");
            AddIntervalItem(intSub, 120, "Every 2 minutes");
            AddIntervalItem(intSub, 300, "Every 5 minutes");
            menu.Items.Add(intSub);

            var sizeSub = new WinForms.ToolStripMenuItem("Cat Size");
            AddScaleItem(sizeSub, 2, "Compact");
            AddScaleItem(sizeSub, 3, "Medium (Default)");
            AddScaleItem(sizeSub, 4, "Large");
            menu.Items.Add(sizeSub);

            var opSub = new WinForms.ToolStripMenuItem("Opacity");
            AddOpacityItem(opSub, 100, "100%");
            AddOpacityItem(opSub, 96, "96% (Default)");
            AddOpacityItem(opSub, 85, "85%");
            AddOpacityItem(opSub, 72, "72%");
            menu.Items.Add(opSub);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            _miShowMeter = new WinForms.ToolStripMenuItem("Show Usage Meter");
            _miShowMeter.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.ShowMeter = !_settings.ShowMeter;
                _meterCard.Visibility = _settings.ShowMeter ? Visibility.Visible : Visibility.Collapsed;
                _settings.Save();
                RebuildContextMenuChecks();
            }));
            menu.Items.Add(_miShowMeter);

            _miTopmost = new WinForms.ToolStripMenuItem("Always on Top");
            _miTopmost.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.AlwaysOnTop = !_settings.AlwaysOnTop;
                Topmost = _settings.AlwaysOnTop;
                _settings.Save();
                RebuildContextMenuChecks();
            }));
            menu.Items.Add(_miTopmost);

            _miStartup = new WinForms.ToolStripMenuItem("Launch on Windows Startup");
            _miStartup.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                bool enable = !PetSettings.IsStartupEnabled();
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                PetSettings.SetStartupEnabled(enable, exe);
                RebuildContextMenuChecks();
                ShowSpeech(enable ? "Added to startup" : "Removed from startup", 2.2);
            }));
            menu.Items.Add(_miStartup);

            menu.Items.Add(new WinForms.ToolStripSeparator());

            _miTuck = new WinForms.ToolStripMenuItem("Tuck Away Pet");
            _miTuck.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ToggleTuck));
            menu.Items.Add(_miTuck);

            var miReset = new WinForms.ToolStripMenuItem("Reset Screen Position");
            miReset.Click += (s, e) => Dispatcher.BeginInvoke(new Action(ResetPosition));
            menu.Items.Add(miReset);

            var miQuit = new WinForms.ToolStripMenuItem("Quit CyberCat");
            miQuit.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() => Close()));
            menu.Items.Add(miQuit);

            RebuildContextMenuChecks();
            return menu;
        }

        private void AddModeItem(WinForms.ToolStripMenuItem parent, MovementMode mode, string label)
        {
            var mi = new WinForms.ToolStripMenuItem(label);
            mi.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.MoveMode = mode;
                _settings.Save();
                _isPacingOnPerch = false;
                _roamVelocityX = 0;
                RebuildContextMenuChecks();
                RenderUsageUi();
            }));
            _miModes[mode] = mi;
            parent.DropDownItems.Add(mi);
        }

        private void AddIntervalItem(WinForms.ToolStripMenuItem parent, int sec, string label)
        {
            var mi = new WinForms.ToolStripMenuItem(label);
            mi.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.RefreshIntervalSeconds = sec;
                _settings.Save();
                _usageTimer.Interval = TimeSpan.FromSeconds(sec);
                UpdateExpandedFooter();
                RebuildContextMenuChecks();
                ShowSpeech("Sync every " + (sec < 60 ? (sec + "s") : ((sec / 60) + "m")), 2.0);
            }));
            _miIntervals[sec] = mi;
            parent.DropDownItems.Add(mi);
        }

        private void AddScaleItem(WinForms.ToolStripMenuItem parent, int scale, string label)
        {
            var mi = new WinForms.ToolStripMenuItem(label);
            mi.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.PetScale = scale;
                _settings.Save();
                ApplyScale();
                RebuildContextMenuChecks();
            }));
            _miScales[scale] = mi;
            parent.DropDownItems.Add(mi);
        }

        private void AddOpacityItem(WinForms.ToolStripMenuItem parent, int pct, string label)
        {
            var mi = new WinForms.ToolStripMenuItem(label);
            mi.Click += (s, e) => Dispatcher.BeginInvoke(new Action(() =>
            {
                _settings.Opacity = pct / 100.0;
                Opacity = _settings.Opacity;
                _settings.Save();
                RebuildContextMenuChecks();
            }));
            _miOpacities[pct] = mi;
            parent.DropDownItems.Add(mi);
        }

        private void RebuildContextMenuChecks()
        {
            if (_miExpand == null) return;
            _miExpand.Checked = _settings.Expanded;
            _miShowMeter.Checked = _settings.ShowMeter;
            _miTopmost.Checked = _settings.AlwaysOnTop;
            _miStartup.Checked = PetSettings.IsStartupEnabled();
            _miTuck.Text = _isTucked ? "Show Pet" : "Tuck Away Pet";

            foreach (var kv in _miModes) kv.Value.Checked = (kv.Key == _settings.MoveMode);
            foreach (var kv in _miIntervals) kv.Value.Checked = (kv.Key == _settings.RefreshIntervalSeconds);
            foreach (var kv in _miScales) kv.Value.Checked = (kv.Key == _settings.PetScale);
            int curOp = (int)Math.Round(_settings.Opacity * 100.0);
            foreach (var kv in _miOpacities) kv.Value.Checked = (Math.Abs(kv.Key - curOp) <= 2);
        }

        // --- Visual Capture Helpers ---
        public void PrepareCaptureState(bool expanded, CatPose pose, LedTheme theme, string speech)
        {
            _settings.Expanded = expanded;
            ApplyExpandedChrome();
            if (_lastSnapshot == null)
            {
                _lastSnapshot = _usageService.FetchUsageSync();
            }
            RenderUsageUi();
            _catRig.SetPose(pose);
            _catRig.ApplyLedTheme(theme);
            if (pose == CatPose.Happy) _catRig.TriggerPetBounce();
            for (int i = 0; i < 12; i++) _catRig.Step(0.03, false);

            if (!string.IsNullOrEmpty(speech))
            {
                _speechText.Text = speech;
                CenterSpeechBubble();
                _speechBubble.Opacity = 1.0;
                _speechTargetOpacity = 1.0;
            }
            else
            {
                _speechBubble.Opacity = 0.0;
                _speechTargetOpacity = 0.0;
            }
            UpdateHeaderAndTheme();
        }

        public void RenderWindowToPng(string outPath)
        {
            UpdateLayout();
            double w = Math.Ceiling(_rootStack.ActualWidth + _rootStack.Margin.Left + _rootStack.Margin.Right);
            double h = Math.Ceiling(_rootStack.ActualHeight + _rootStack.Margin.Top + _rootStack.Margin.Bottom);
            if (w <= 0) w = CardWidth + 24;
            if (h <= 0) h = 360;

            // Render at 2x DPI (192 DPI) for crisp high-res inspection!
            var rtb = new RenderTargetBitmap((int)(w * 2), (int)(h * 2), 192, 192, PixelFormats.Pbgra32);
            rtb.Render(_rootStack);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(outPath))
            {
                enc.Save(fs);
            }
        }

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

        private void HideFromAltTab()
        {
            try
            {
                var helper = new WindowInteropHelper(this);
                int exStyle = GetWindowLong(helper.Handle, GWL_EXSTYLE);
                SetWindowLong(helper.Handle, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW);
            }
            catch { }
        }

        private void Cleanup()
        {
            _frameTimer.Stop();
            _clockTimer.Stop();
            _usageTimer.Stop();
            _agentWatcher.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }
            if (_trayNativeIcon != null)
            {
                _trayNativeIcon.Dispose();
                _trayNativeIcon = null;
            }
        }
    }
}
