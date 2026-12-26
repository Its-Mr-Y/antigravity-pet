using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using LinearGradientBrush = System.Windows.Media.LinearGradientBrush;
using Matrix = System.Windows.Media.Matrix;
using Path = System.Windows.Shapes.Path;
using Point = System.Windows.Point;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace AntigravityPet
{
    public enum LedTheme
    {
        Cyan,      // Idle / healthy / happy
        Electric,  // Thinking / coding (electric cyan-violet)
        Gold,      // Tool use / waiting for input
        Rose,      // Low quota / error warning
        SleepBlue  // Soft standby when napping
    }

    public enum CatPose
    {
        Idle,
        Blink,
        Working,
        Happy,
        Sleeping,
        Alert
    }

    /// <summary>
    /// Smooth high-DPI cel-shaded vector chibi grey cybernetic cat with independent
    /// 60fps rigged parts (head tilt, breathing, swishing tail, rotating cyber-HUD iris,
    /// eye tracking, paw tapping on a holographic deck, floating hearts & Zzz).
    /// </summary>
    public sealed class VectorCatRig : Canvas
    {
        public const double DesignWidth = 160.0;
        public const double DesignHeight = 140.0;

        // Groups for upright vs curled-up sleeping pose
        private readonly Canvas _uprightRoot;
        private readonly Canvas _sleepRoot;

        // Animated transforms (upright)
        private readonly RotateTransform _tailRotate;
        private readonly ScaleTransform _bodyBreathScale;
        private readonly TranslateTransform _bodyBounceTrans;
        private readonly RotateTransform _headRotate;
        private readonly TranslateTransform _headBobTrans;
        private readonly RotateTransform _leftEarRotate;
        private readonly RotateTransform _rightEarRotate;
        private readonly RotateTransform _hudRingRotate;
        private readonly TranslateTransform _organicPupilTrans;
        private readonly TranslateTransform _cyberPupilTrans;
        private readonly TranslateTransform _leftPawTrans;
        private readonly TranslateTransform _rightPawTrans;
        private readonly ScaleTransform _flipScale;

        // Animated transforms (sleep)
        private readonly ScaleTransform _sleepBreathScale;
        private readonly TextBlock _sleepZ1;
        private readonly TextBlock _sleepZ2;
        private readonly TranslateTransform _sleepZ1Trans;
        private readonly TranslateTransform _sleepZ2Trans;

        // State-toggled visuals
        private readonly UIElement _leftEyeOpen;
        private readonly UIElement _leftEyeBlink;
        private readonly UIElement _leftEyeHappy;

        private readonly UIElement _cyberEyeOpen;
        private readonly UIElement _cyberEyeBlink;
        private readonly UIElement _cyberEyeHappy;

        private readonly Ellipse _blushLeft;
        private readonly Ellipse _blushRight;
        private readonly Canvas _holoDeck;
        private readonly Rectangle[] _holoBars;
        private readonly Canvas _alertBadge;
        private readonly Canvas _particleLayer;

        // Dynamic LED brushes
        private readonly SolidColorBrush _ledPrimaryBrush;
        private readonly SolidColorBrush _ledBrightBrush;
        private readonly SolidColorBrush _ledGlowBrush;
        private readonly DropShadowEffect _ledGlowEffect;

        // Floating particle list (hearts, sparkles)
        private sealed class FloatingParticle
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

        private readonly List<FloatingParticle> _particles = new List<FloatingParticle>();
        private readonly Random _rng = new Random();

        private CatPose _pose = CatPose.Idle;
        private LedTheme _theme = LedTheme.Cyan;
        private double _phase;
        private double _earTwitchTimer;
        private double _earTwitchAmount;
        private double _bounceVel;
        private double _bounceY;
        private double _lookX;
        private double _lookY;
        private double _targetLookX;
        private double _targetLookY;
        private double _particleCooldown;

        // Palette
        private static readonly Color InkColor = Color.FromRgb(34, 40, 52);
        private static readonly Brush InkBrush = Frozen(new SolidColorBrush(InkColor));

        public VectorCatRig()
        {
            Width = DesignWidth;
            Height = DesignHeight;
            Background = Brushes.Transparent;
            ClipToBounds = false;

            _ledPrimaryBrush = new SolidColorBrush(Color.FromRgb(56, 236, 255));
            _ledBrightBrush = new SolidColorBrush(Color.FromRgb(210, 252, 255));
            _ledGlowBrush = new SolidColorBrush(Color.FromArgb(90, 56, 236, 255));
            _ledGlowEffect = new DropShadowEffect
            {
                Color = Color.FromRgb(56, 236, 255),
                BlurRadius = 7,
                ShadowDepth = 0,
                Opacity = 0.85
            };

            _flipScale = new ScaleTransform(1, 1, DesignWidth / 2.0, DesignHeight / 2.0);
            RenderTransform = _flipScale;

            // ---------------- UPRIGHT RIG ----------------
            _uprightRoot = new Canvas { Width = DesignWidth, Height = DesignHeight };
            _bodyBreathScale = new ScaleTransform(1, 1, 80, 128);
            _bodyBounceTrans = new TranslateTransform(0, 0);
            var rootGroup = new TransformGroup();
            rootGroup.Children.Add(_bodyBreathScale);
            rootGroup.Children.Add(_bodyBounceTrans);
            _uprightRoot.RenderTransform = rootGroup;

            // 1. Fluffy Articulated Tail (behind body)
            _tailRotate = new RotateTransform(0, 102, 114);
            var tailGroup = BuildTail();
            tailGroup.RenderTransform = _tailRotate;
            _uprightRoot.Children.Add(tailGroup);

            // 2. Plush Sitting Chibi Body
            _uprightRoot.Children.Add(BuildBody());

            // 3. Sleek Cyber-Collar with Status Core
            _uprightRoot.Children.Add(BuildCollar());

            // 4. Articulated Head + Ears + Eyes + Face
            var headGroup = new Canvas { Width = DesignWidth, Height = DesignHeight };
            _headRotate = new RotateTransform(0, 80, 74);
            _headBobTrans = new TranslateTransform(0, 0);
            var headTf = new TransformGroup();
            headTf.Children.Add(_headRotate);
            headTf.Children.Add(_headBobTrans);
            headGroup.RenderTransform = headTf;

            _leftEarRotate = new RotateTransform(0, 54, 38);
            var leftEar = BuildLeftEar();
            leftEar.RenderTransform = _leftEarRotate;
            headGroup.Children.Add(leftEar);

            _rightEarRotate = new RotateTransform(0, 106, 38);
            var rightEar = BuildRightCyberEar();
            rightEar.RenderTransform = _rightEarRotate;
            headGroup.Children.Add(rightEar);

            headGroup.Children.Add(BuildHeadShapeAndStripes());

            // Rosy blush cheeks
            _blushLeft = MakeBlush(48, 66);
            _blushRight = MakeBlush(100, 66);
            headGroup.Children.Add(_blushLeft);
            headGroup.Children.Add(_blushRight);

            // Organic Left Eye (3 states)
            _organicPupilTrans = new TranslateTransform(0, 0);
            _leftEyeOpen = BuildOrganicEyeOpen(_organicPupilTrans);
            _leftEyeBlink = BuildOrganicEyeBlink();
            _leftEyeHappy = BuildOrganicEyeHappy();
            headGroup.Children.Add(_leftEyeOpen);
            headGroup.Children.Add(_leftEyeBlink);
            headGroup.Children.Add(_leftEyeHappy);

            // Cybernetic Right Ocular Implant (bezel + 3 inner states)
            _hudRingRotate = new RotateTransform(0, 6.3, 6.3);
            _cyberPupilTrans = new TranslateTransform(0, 0);
            headGroup.Children.Add(BuildCyberEyeHousing(out _cyberEyeOpen, out _cyberEyeBlink, out _cyberEyeHappy));

            // Nose, :3 mouth, whiskers
            headGroup.Children.Add(BuildMuzzleAndWhiskers());

            _uprightRoot.Children.Add(headGroup);

            // 5. Holographic Mini-Keyboard (visible only when Working!)
            _holoDeck = BuildHoloDeck(out _holoBars);
            _holoDeck.Visibility = Visibility.Collapsed;
            _uprightRoot.Children.Add(_holoDeck);

            // 6. Front Paws (resting cleanly over the card rim / tapping holo-deck)
            _leftPawTrans = new TranslateTransform(0, 0);
            var leftPaw = BuildLeftOrganicPaw();
            leftPaw.RenderTransform = _leftPawTrans;
            _uprightRoot.Children.Add(leftPaw);

            _rightPawTrans = new TranslateTransform(0, 0);
            var rightPaw = BuildRightCyberPaw();
            rightPaw.RenderTransform = _rightPawTrans;
            _uprightRoot.Children.Add(rightPaw);

            // 7. Alert Badge (!)
            _alertBadge = BuildAlertBadge();
            _alertBadge.Visibility = Visibility.Collapsed;
            _uprightRoot.Children.Add(_alertBadge);

            Children.Add(_uprightRoot);

            // ---------------- SLEEPING CURLED-UP RIG ----------------
            _sleepBreathScale = new ScaleTransform(1, 1, 80, 128);
            _sleepZ1Trans = new TranslateTransform(0, 0);
            _sleepZ2Trans = new TranslateTransform(0, 0);
            _sleepRoot = BuildSleepingCat(out _sleepZ1, out _sleepZ2);
            _sleepRoot.Visibility = Visibility.Collapsed;
            Children.Add(_sleepRoot);

            // ---------------- FLOATING PARTICLE LAYER ----------------
            _particleLayer = new Canvas { Width = DesignWidth, Height = DesignHeight, IsHitTestVisible = false };
            Children.Add(_particleLayer);

            ApplyPoseVisuals();
            ApplyLedTheme(LedTheme.Cyan);
        }

        private static T Frozen<T>(T f) where T : Freezable
        {
            if (f.CanFreeze) f.Freeze();
            return f;
        }

        private Canvas BuildTail()
        {
            var c = new Canvas();

            // Plush curved tail fill + outline
            var tailGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(166, 177, 194),
                Color.FromRgb(116, 127, 146),
                new Point(0, 0), new Point(1, 1)));

            var tailPath = new Path
            {
                Data = Geometry.Parse("M 101,118 C 122,122 142,107 143,86 C 144,74 136,68 130,72 C 125,75 129,82 130,87 C 131,99 118,108 103,108 Z"),
                Fill = tailGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.2,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(tailPath);

            // Sleek metallic cyber-ring around the tail
            var ringGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(235, 242, 250),
                Color.FromRgb(108, 126, 148),
                new Point(0, 0), new Point(1, 1)));
            var ring = new Path
            {
                Data = Geometry.Parse("M 129,85 C 134,84 140,86 144,89 L 143,94 C 138,91 133,89 128,90 Z"),
                Fill = ringGrad,
                Stroke = InkBrush,
                StrokeThickness = 1.5
            };
            c.Children.Add(ring);

            // Glowing LED tip on the tail
            var tipGlow = new Ellipse
            {
                Width = 11,
                Height = 11,
                Fill = _ledGlowBrush
            };
            Canvas.SetLeft(tipGlow, 128);
            Canvas.SetTop(tipGlow, 68);
            c.Children.Add(tipGlow);

            var tipCore = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = _ledBrightBrush,
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.2
            };
            Canvas.SetLeft(tipCore, 130.7);
            Canvas.SetTop(tipCore, 70.7);
            c.Children.Add(tipCore);

            return c;
        }

        private Canvas BuildBody()
        {
            var c = new Canvas();

            var furGrad = Frozen(new RadialGradientBrush(
                Color.FromRgb(186, 196, 210),
                Color.FromRgb(124, 135, 154))
            {
                GradientOrigin = new Point(0.42, 0.25),
                Center = new Point(0.45, 0.35),
                RadiusX = 0.72,
                RadiusY = 0.75
            });

            // Soft chubby rounded sitting chibi cat body
            var bodyPath = new Path
            {
                Data = Geometry.Parse("M 51,126 C 46,108 53,86 80,86 C 107,86 114,108 109,126 C 104,132 56,132 51,126 Z"),
                Fill = furGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.3,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(bodyPath);

            // Subtle lower shadow rim
            var shade = new Path
            {
                Data = Geometry.Parse("M 53,124 C 60,128 100,128 107,124 C 104,130 56,130 53,124 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromArgb(55, 42, 50, 66)))
            };
            c.Children.Add(shade);

            // Fluffy light silver-cream chest fur patch
            var chestGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(234, 240, 248),
                Color.FromRgb(198, 208, 222),
                new Point(0.5, 0), new Point(0.5, 1)));
            var chest = new Path
            {
                Data = Geometry.Parse("M 66,93 C 62,106 67,120 80,121 C 93,120 98,106 94,93 C 88,97 72,97 66,93 Z"),
                Fill = chestGrad
            };
            c.Children.Add(chest);

            // Subtle cybernetic shoulder plate on right side of body (ties into right cyber paw!)
            var plateGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(226, 235, 245),
                Color.FromRgb(126, 144, 166),
                new Point(0, 0), new Point(1, 1)));
            var plate = new Path
            {
                Data = Geometry.Parse("M 96,95 C 103,99 107,108 107,118 L 99,119 C 99,111 97,104 93,99 Z"),
                Fill = plateGrad,
                Stroke = InkBrush,
                StrokeThickness = 1.5,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(plate);

            var circuitLine = new Path
            {
                Data = Geometry.Parse("M 99,102 L 103,108 L 103,115"),
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(circuitLine);

            return c;
        }

        private Canvas BuildCollar()
        {
            var c = new Canvas();

            var strap = new Path
            {
                Data = Geometry.Parse("M 58,86 Q 80,95 102,86 L 101,92 Q 80,101 59,92 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(28, 38, 54))),
                Stroke = InkBrush,
                StrokeThickness = 1.7,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(strap);

            // Metallic core bezel
            var bezel = new Ellipse
            {
                Width = 10.5,
                Height = 10.5,
                Fill = Frozen(new LinearGradientBrush(Color.FromRgb(230, 240, 248), Color.FromRgb(104, 122, 144), 45)),
                Stroke = InkBrush,
                StrokeThickness = 1.4
            };
            Canvas.SetLeft(bezel, 74.75);
            Canvas.SetTop(bezel, 89.5);
            c.Children.Add(bezel);

            // Glowing status gem
            var gem = new Ellipse
            {
                Width = 5.5,
                Height = 5.5,
                Fill = _ledPrimaryBrush,
                Effect = _ledGlowEffect
            };
            Canvas.SetLeft(gem, 77.25);
            Canvas.SetTop(gem, 92.0);
            c.Children.Add(gem);

            var gemSpark = new Ellipse
            {
                Width = 2.2,
                Height = 2.2,
                Fill = _ledBrightBrush
            };
            Canvas.SetLeft(gemSpark, 78.3);
            Canvas.SetTop(gemSpark, 93.0);
            c.Children.Add(gemSpark);

            return c;
        }

        private Canvas BuildLeftEar()
        {
            var c = new Canvas();
            var earGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(178, 188, 204),
                Color.FromRgb(132, 143, 162),
                new Point(0.5, 0), new Point(0.5, 1)));
            var outer = new Path
            {
                Data = Geometry.Parse("M 43,47 C 39,25 43,13 53,16 C 61,19 67,29 70,36 Z"),
                Fill = earGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.3,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(outer);

            var innerGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(252, 190, 208),
                Color.FromRgb(234, 144, 172),
                new Point(0.5, 0), new Point(0.5, 1)));
            var inner = new Path
            {
                Data = Geometry.Parse("M 47,43 C 45,29 48,22 53,23 C 58,24 62,31 64,36 Z"),
                Fill = innerGrad
            };
            c.Children.Add(inner);

            return c;
        }

        private Canvas BuildRightCyberEar()
        {
            var c = new Canvas();

            // Delicate cyber micro-antenna rising from behind the ear cuff
            var antennaStem = new Path
            {
                Data = Geometry.Parse("M 113,22 L 122,10"),
                Stroke = Frozen(new SolidColorBrush(Color.FromRgb(198, 212, 228))),
                StrokeThickness = 2.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(antennaStem);

            var antennaOutline = new Path
            {
                Data = Geometry.Parse("M 113,22 L 122,10"),
                Stroke = InkBrush,
                StrokeThickness = 3.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Insert(0, antennaOutline);

            var ledHalo = new Ellipse { Width = 12, Height = 12, Fill = _ledGlowBrush };
            Canvas.SetLeft(ledHalo, 116.5);
            Canvas.SetTop(ledHalo, 3.5);
            c.Children.Add(ledHalo);

            var ledOrb = new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = _ledBrightBrush,
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.4
            };
            Canvas.SetLeft(ledOrb, 119.5);
            Canvas.SetTop(ledOrb, 6.5);
            c.Children.Add(ledOrb);

            // Organic ear base
            var earGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(178, 188, 204),
                Color.FromRgb(132, 143, 162),
                new Point(0.5, 0), new Point(0.5, 1)));
            var outer = new Path
            {
                Data = Geometry.Parse("M 117,47 C 121,25 117,13 107,16 C 99,19 93,29 90,36 Z"),
                Fill = earGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.3,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(outer);

            var innerGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(252, 190, 208),
                Color.FromRgb(234, 144, 172),
                new Point(0.5, 0), new Point(0.5, 1)));
            var inner = new Path
            {
                Data = Geometry.Parse("M 113,43 C 115,29 112,22 107,23 C 102,24 98,31 96,36 Z"),
                Fill = innerGrad
            };
            c.Children.Add(inner);

            // Sleek titanium ear-cuff clamp hugging the outer right ear rim
            var cuffGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(238, 245, 252),
                Color.FromRgb(112, 130, 152),
                new Point(0, 0), new Point(1, 1)));
            var cuff = new Path
            {
                Data = Geometry.Parse("M 111,17 C 118,17 121,24 119,35 L 113,34 C 114,27 113,22 108,21 Z"),
                Fill = cuffGrad,
                Stroke = InkBrush,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(cuff);

            var cuffDot = new Ellipse { Width = 3.2, Height = 3.2, Fill = _ledPrimaryBrush };
            Canvas.SetLeft(cuffDot, 114.2);
            Canvas.SetTop(cuffDot, 23.5);
            c.Children.Add(cuffDot);

            return c;
        }

        private Canvas BuildHeadShapeAndStripes()
        {
            var c = new Canvas();

            var headGrad = Frozen(new RadialGradientBrush(
                Color.FromRgb(202, 211, 224),
                Color.FromRgb(136, 147, 166))
            {
                GradientOrigin = new Point(0.38, 0.28),
                Center = new Point(0.45, 0.42),
                RadiusX = 0.65,
                RadiusY = 0.68
            });

            // Super-cute wide chibi kitten head with subtle fluffy cheek puffs!
            var head = new Path
            {
                Data = Geometry.Parse(
                    "M 39,59 " +
                    "C 39,37 56,28 80,28 " +
                    "C 104,28 121,37 121,59 " +
                    "C 124,64 122,71 116,74 " +
                    "C 111,84 98,90 80,90 " +
                    "C 62,90 49,84 44,74 " +
                    "C 38,71 36,64 39,59 Z"),
                Fill = headGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.3,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(head);

            // Soft pale chin/muzzle highlight
            var muzzleLight = new Ellipse
            {
                Width = 34,
                Height = 19,
                Fill = Frozen(new RadialGradientBrush(
                    Color.FromArgb(145, 240, 245, 252),
                    Color.FromArgb(0, 240, 245, 252)))
            };
            Canvas.SetLeft(muzzleLight, 63);
            Canvas.SetTop(muzzleLight, 64);
            c.Children.Add(muzzleLight);

            // Cute soft tabby forehead stripes
            var stripeBrush = Frozen(new SolidColorBrush(Color.FromArgb(165, 86, 97, 116)));
            c.Children.Add(new Path { Data = Geometry.Parse("M 78,29 L 82,29 L 81,42 C 80.5,44 79.5,44 79,42 Z"), Fill = stripeBrush });
            c.Children.Add(new Path { Data = Geometry.Parse("M 69,30 L 73,30 L 73,39 C 72.5,41 71.2,41 70.8,39 Z"), Fill = stripeBrush });
            c.Children.Add(new Path { Data = Geometry.Parse("M 87,30 L 91,30 L 89.2,39 C 88.8,41 87.5,41 87,39 Z"), Fill = stripeBrush });

            // Subtle cheek tabby accents
            c.Children.Add(new Path { Data = Geometry.Parse("M 40,58 Q 45,57 49,59 Q 45,61 40,60 Z"), Fill = stripeBrush });
            c.Children.Add(new Path { Data = Geometry.Parse("M 40,64 Q 44,64 47,65 Q 44,67 41,66 Z"), Fill = stripeBrush });

            return c;
        }

        private static Ellipse MakeBlush(double left, double top)
        {
            var e = new Ellipse
            {
                Width = 13,
                Height = 7.5,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(150, 255, 132, 168),
                    Color.FromArgb(0, 255, 132, 168)),
                Opacity = 0.55
            };
            Canvas.SetLeft(e, left);
            Canvas.SetTop(e, top);
            return e;
        }

        private UIElement BuildOrganicEyeOpen(TranslateTransform pupilTrans)
        {
            var c = new Canvas();

            // Rich warm golden-amber iris
            var irisGrad = Frozen(new RadialGradientBrush(
                Color.FromRgb(255, 224, 118),
                Color.FromRgb(192, 116, 18))
            {
                GradientOrigin = new Point(0.5, 0.72),
                Center = new Point(0.5, 0.55),
                RadiusX = 0.65,
                RadiusY = 0.65
            });

            var eyeBg = new Ellipse
            {
                Width = 17,
                Height = 18.5,
                Fill = irisGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.0
            };
            Canvas.SetLeft(eyeBg, 54.5);
            Canvas.SetTop(eyeBg, 49);
            c.Children.Add(eyeBg);

            // Upper depth crescent inside iris
            var topShadow = new Path
            {
                Data = Geometry.Parse("M 56,56 C 57,49 69,49 70,56 C 67,53 59,53 56,56 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromArgb(130, 92, 46, 8)))
            };
            c.Children.Add(topShadow);

            // Pupil + anime catchlights (track slightly with cursor!)
            var pupilGroup = new Canvas { RenderTransform = pupilTrans };
            var pupil = new Ellipse
            {
                Width = 9.2,
                Height = 11.2,
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(28, 22, 30)))
            };
            Canvas.SetLeft(pupil, 58.4);
            Canvas.SetTop(pupil, 52.8);
            pupilGroup.Children.Add(pupil);

            var glintBig = new Ellipse
            {
                Width = 4.8,
                Height = 4.8,
                Fill = Brushes.White
            };
            Canvas.SetLeft(glintBig, 57.5);
            Canvas.SetTop(glintBig, 52.2);
            pupilGroup.Children.Add(glintBig);

            var glintSmall = new Ellipse
            {
                Width = 2.2,
                Height = 2.2,
                Fill = Frozen(new SolidColorBrush(Color.FromArgb(230, 255, 255, 255)))
            };
            Canvas.SetLeft(glintSmall, 65.0);
            Canvas.SetTop(glintSmall, 61.5);
            pupilGroup.Children.Add(glintSmall);

            c.Children.Add(pupilGroup);

            // Thick expressive upper eyelash curve
            var lash = new Path
            {
                Data = Geometry.Parse("M 53,55 C 56,47.5 69,47.5 72.5,54"),
                Stroke = InkBrush,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(lash);

            return c;
        }

        private UIElement BuildOrganicEyeBlink()
        {
            var p = new Path
            {
                Data = Geometry.Parse("M 54,59 Q 63,63.5 72,58.5"),
                Stroke = InkBrush,
                StrokeThickness = 2.6,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Visibility = Visibility.Collapsed
            };
            return p;
        }

        private UIElement BuildOrganicEyeHappy()
        {
            var p = new Path
            {
                Data = Geometry.Parse("M 54,60 Q 63,50.5 72,60"),
                Stroke = InkBrush,
                StrokeThickness = 2.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Visibility = Visibility.Collapsed
            };
            return p;
        }

        private UIElement BuildCyberEyeHousing(out UIElement openPart, out UIElement blinkPart, out UIElement happyPart)
        {
            var c = new Canvas();

            // Sleek titanium temple strut connecting visor to right edge of head
            var strutGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(228, 238, 248),
                Color.FromRgb(106, 124, 146),
                new Point(0, 0), new Point(0, 1)));
            var strut = new Path
            {
                Data = Geometry.Parse("M 106,54 L 120,51 L 120,58 L 106,61 Z"),
                Fill = strutGrad,
                Stroke = InkBrush,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(strut);

            // Outer brushed titanium circular monocle housing (centered at 97, 58)
            var bezelGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(242, 248, 255),
                Color.FromRgb(98, 116, 138),
                new Point(0, 0), new Point(1, 1)));
            var outerRing = new Ellipse
            {
                Width = 24,
                Height = 24,
                Fill = bezelGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.0
            };
            Canvas.SetLeft(outerRing, 85);
            Canvas.SetTop(outerRing, 46);
            c.Children.Add(outerRing);

            // Dark obsidian visor lens glass
            var lens = new Ellipse
            {
                Width = 17.5,
                Height = 17.5,
                Fill = Frozen(new RadialGradientBrush(
                    Color.FromRgb(20, 36, 54),
                    Color.FromRgb(10, 17, 28))),
                Stroke = Frozen(new SolidColorBrush(Color.FromRgb(56, 72, 92))),
                StrokeThickness = 1.0
            };
            Canvas.SetLeft(lens, 88.25);
            Canvas.SetTop(lens, 49.25);
            c.Children.Add(lens);

            // Open Cyber Iris (glowing halo + rotating segmented HUD reticle + tracking core!)
            var openCanvas = new Canvas();

            var bloom = new Ellipse { Width = 16, Height = 16, Fill = _ledGlowBrush };
            Canvas.SetLeft(bloom, 89);
            Canvas.SetTop(bloom, 50);
            openCanvas.Children.Add(bloom);

            var hudRing = new Ellipse
            {
                Width = 12.6,
                Height = 12.6,
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.5,
                StrokeDashArray = new DoubleCollection { 2.4, 1.4 },
                RenderTransform = _hudRingRotate
            };
            Canvas.SetLeft(hudRing, 90.7);
            Canvas.SetTop(hudRing, 51.7);
            openCanvas.Children.Add(hudRing);

            var coreGroup = new Canvas { RenderTransform = _cyberPupilTrans };
            var core = new Ellipse
            {
                Width = 5.4,
                Height = 5.4,
                Fill = _ledBrightBrush,
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.1,
                Effect = _ledGlowEffect
            };
            Canvas.SetLeft(core, 94.3);
            Canvas.SetTop(core, 55.3);
            coreGroup.Children.Add(core);
            openCanvas.Children.Add(coreGroup);

            openPart = openCanvas;
            c.Children.Add(openCanvas);

            // Blink Cyber State (sleek glowing horizontal scanbar!)
            var blinkCanvas = new Canvas { Visibility = Visibility.Collapsed };
            var scanLine = new Rectangle
            {
                Width = 13,
                Height = 2.4,
                RadiusX = 1.2,
                RadiusY = 1.2,
                Fill = _ledBrightBrush,
                Effect = _ledGlowEffect
            };
            Canvas.SetLeft(scanLine, 90.5);
            Canvas.SetTop(scanLine, 56.8);
            blinkCanvas.Children.Add(scanLine);
            blinkPart = blinkCanvas;
            c.Children.Add(blinkCanvas);

            // Happy Cyber State (glowing cyan ^ digital smile arc!)
            var happyPath = new Path
            {
                Data = Geometry.Parse("M 91.5,60 Q 97,52.5 102.5,60"),
                Stroke = _ledBrightBrush,
                StrokeThickness = 2.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Effect = _ledGlowEffect,
                Visibility = Visibility.Collapsed
            };
            happyPart = happyPath;
            c.Children.Add(happyPath);

            // Subtle glass specular highlight arc on top-left of lens
            var glassSpec = new Path
            {
                Data = Geometry.Parse("M 91,53.5 C 92.5,50.8 96.5,50.2 99,51.2"),
                Stroke = Frozen(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255))),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(glassSpec);

            return c;
        }

        private Canvas BuildMuzzleAndWhiskers()
        {
            var c = new Canvas();

            // Cute tiny pastel pink rounded nose
            var nose = new Path
            {
                Data = Geometry.Parse("M 77.2,66.2 Q 80,65.2 82.8,66.2 Q 82.2,69.2 80,70.2 Q 77.8,69.2 77.2,66.2 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(248, 152, 180))),
                Stroke = InkBrush,
                StrokeThickness = 1.1
            };
            c.Children.Add(nose);

            // Sweet :3 kitty mouth
            var mouth = new Path
            {
                Data = Geometry.Parse("M 73.5,72.2 Q 76.8,76.2 80,72.4 Q 83.2,76.2 86.5,72.2"),
                Stroke = InkBrush,
                StrokeThickness = 1.9,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(mouth);

            // Delicate crisp whiskers (readable on both dark and light wallpapers)
            var wBrush = Frozen(new SolidColorBrush(Color.FromArgb(205, 132, 144, 166)));
            c.Children.Add(new Path { Data = Geometry.Parse("M 41,66 L 28,63.5"), Stroke = wBrush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 42,70.5 L 29,72"), Stroke = wBrush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 119,66 L 132,63.5"), Stroke = wBrush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 118,70.5 L 131,72"), Stroke = wBrush, StrokeThickness = 1.6, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });

            return c;
        }

        private Canvas BuildLeftOrganicPaw()
        {
            var c = new Canvas();
            var pawGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(234, 240, 248),
                Color.FromRgb(186, 196, 212),
                new Point(0.5, 0), new Point(0.5, 1)));
            var paw = new Path
            {
                Data = Geometry.Parse("M 54,127 C 54,120 60,118 66,119 C 72,120 74,125 73,130 C 71,134 56,134 54,127 Z"),
                Fill = pawGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.1,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(paw);

            // Tiny cute toe dividers
            c.Children.Add(new Path { Data = Geometry.Parse("M 60.5,127.5 L 60,132"), Stroke = InkBrush, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 66.5,127.5 L 67,132"), Stroke = InkBrush, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round });

            return c;
        }

        private Canvas BuildRightCyberPaw()
        {
            var c = new Canvas();
            var cyberGrad = Frozen(new LinearGradientBrush(
                Color.FromRgb(238, 245, 252),
                Color.FromRgb(124, 142, 166),
                new Point(0.2, 0), new Point(0.8, 1)));
            var paw = new Path
            {
                Data = Geometry.Parse("M 87,130 C 86,125 88,120 94,119 C 100,118 106,120 106,127 C 104,134 89,134 87,130 Z"),
                Fill = cyberGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.1,
                StrokeLineJoin = PenLineJoin.Round
            };
            c.Children.Add(paw);

            // Glowing cybernetic accent stripe on the prosthetic paw
            var stripe = new Path
            {
                Data = Geometry.Parse("M 91.5,124.2 Q 96.5,123.0 101.5,124.8"),
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 2.1,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            c.Children.Add(stripe);

            // Segmented mechanical finger lines
            c.Children.Add(new Path { Data = Geometry.Parse("M 93.5,128.2 L 93,132.2"), Stroke = InkBrush, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round });
            c.Children.Add(new Path { Data = Geometry.Parse("M 99.5,128.2 L 100,132.2"), Stroke = InkBrush, StrokeThickness = 1.4, StrokeStartLineCap = PenLineCap.Round });

            return c;
        }

        private Canvas BuildHoloDeck(out Rectangle[] bars)
        {
            var c = new Canvas();

            // Glowing translucent cyan holographic mini-deck hovering in front of kitty's paws!
            var deckGrad = Frozen(new LinearGradientBrush(
                Color.FromArgb(190, 24, 58, 92),
                Color.FromArgb(215, 14, 34, 60),
                new Point(0, 0), new Point(0, 1)));

            var deck = new Path
            {
                Data = Geometry.Parse("M 42,108 L 118,108 L 124,123 L 36,123 Z"),
                Fill = deckGrad,
                Stroke = _ledPrimaryBrush,
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round,
                Effect = _ledGlowEffect
            };
            c.Children.Add(deck);

            bars = new Rectangle[6];
            double[] xs = { 46, 61, 78, 94, 50, 74 };
            double[] ys = { 111.5, 111.5, 111.5, 111.5, 116.5, 116.5 };
            double[] ws = { 11, 13, 12, 16, 19, 26 };
            for (int i = 0; i < 6; i++)
            {
                var r = new Rectangle
                {
                    Width = ws[i],
                    Height = 2.8,
                    RadiusX = 1.4,
                    RadiusY = 1.4,
                    Fill = (i % 2 == 0) ? _ledBrightBrush : _ledPrimaryBrush,
                    Opacity = 0.85
                };
                Canvas.SetLeft(r, xs[i]);
                Canvas.SetTop(r, ys[i]);
                bars[i] = r;
                c.Children.Add(r);
            }

            return c;
        }

        private Canvas BuildAlertBadge()
        {
            var c = new Canvas();
            var pill = new Border
            {
                Width = 22,
                Height = 22,
                CornerRadius = new CornerRadius(11),
                Background = Frozen(new SolidColorBrush(Color.FromArgb(235, 32, 26, 16))),
                BorderBrush = Frozen(new SolidColorBrush(Color.FromRgb(255, 206, 72))),
                BorderThickness = new Thickness(1.8),
                Child = new TextBlock
                {
                    Text = "!",
                    Foreground = Frozen(new SolidColorBrush(Color.FromRgb(255, 224, 108))),
                    FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                    FontWeight = FontWeights.ExtraBold,
                    FontSize = 13,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                },
                Effect = new DropShadowEffect { Color = Color.FromRgb(255, 196, 48), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.7 }
            };
            Canvas.SetLeft(pill, 16);
            Canvas.SetTop(pill, 18);
            c.Children.Add(pill);
            return c;
        }

        private Canvas BuildSleepingCat(out TextBlock z1, out TextBlock z2)
        {
            var c = new Canvas { Width = DesignWidth, Height = DesignHeight };
            var loaf = new Canvas { RenderTransform = _sleepBreathScale };

            // Cozy round curled-up sleeping grey kitty loaf!
            var bodyGrad = Frozen(new RadialGradientBrush(
                Color.FromRgb(192, 202, 216),
                Color.FromRgb(122, 134, 152))
            {
                GradientOrigin = new Point(0.45, 0.3),
                Center = new Point(0.5, 0.45),
                RadiusX = 0.65,
                RadiusY = 0.7
            });

            var body = new Path
            {
                Data = Geometry.Parse("M 30,124 C 28,96 52,78 86,78 C 118,78 134,98 131,122 C 128,132 34,132 30,124 Z"),
                Fill = bodyGrad,
                Stroke = InkBrush,
                StrokeThickness = 2.3,
                StrokeLineJoin = PenLineJoin.Round
            };
            loaf.Children.Add(body);

            // Cozy tabby stripes on curled back
            var stripeBrush = Frozen(new SolidColorBrush(Color.FromArgb(150, 84, 96, 114)));
            loaf.Children.Add(new Path { Data = Geometry.Parse("M 88,80 C 94,85 95,93 92,98 C 88,92 86,86 84,80 Z"), Fill = stripeBrush });
            loaf.Children.Add(new Path { Data = Geometry.Parse("M 103,82 C 109,88 110,96 107,102 C 103,95 101,89 98,82 Z"), Fill = stripeBrush });

            // Curled tail tucked snugly in front with cyber ring + soft LED tip
            var tail = new Path
            {
                Data = Geometry.Parse("M 122,126 C 112,130 92,130 82,126 C 78,123 80,117 88,118 C 98,119 112,118 122,113"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(154, 165, 182))),
                Stroke = InkBrush,
                StrokeThickness = 2.1,
                StrokeLineJoin = PenLineJoin.Round
            };
            loaf.Children.Add(tail);

            var tailBand = new Path
            {
                Data = Geometry.Parse("M 92,118 L 97,118 L 96,129 L 91,129 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(210, 224, 238))),
                Stroke = InkBrush,
                StrokeThickness = 1.3
            };
            loaf.Children.Add(tailBand);

            var tailTip = new Ellipse { Width = 5, Height = 5, Fill = _ledPrimaryBrush };
            Canvas.SetLeft(tailTip, 80.5);
            Canvas.SetTop(tailTip, 120.5);
            loaf.Children.Add(tailTip);

            // Resting head on left side of loaf
            var earL = new Path
            {
                Data = Geometry.Parse("M 36,92 C 33,77 38,71 45,75 C 50,78 52,83 54,87 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(158, 169, 186))),
                Stroke = InkBrush,
                StrokeThickness = 2.1
            };
            loaf.Children.Add(earL);
            loaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M 38.5,89 C 37,80 40,77 44,79 C 47,81 49,84 50,86.5 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(246, 174, 198)))
            });

            // Sleeping micro-antenna peeking gently off the cyber ear
            loaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M 77,76 L 83,68"),
                Stroke = InkBrush,
                StrokeThickness = 3.0,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            loaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M 77,76 L 83,68"),
                Stroke = Frozen(new SolidColorBrush(Color.FromRgb(198, 212, 228))),
                StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });
            var sleepAntLed = new Ellipse { Width = 4.6, Height = 4.6, Fill = _ledPrimaryBrush };
            Canvas.SetLeft(sleepAntLed, 80.7);
            Canvas.SetTop(sleepAntLed, 65.5);
            loaf.Children.Add(sleepAntLed);

            var earR = new Path
            {
                Data = Geometry.Parse("M 78,90 C 81,76 76,70 69,74 C 64,77 62,82 60,86 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(158, 169, 186))),
                Stroke = InkBrush,
                StrokeThickness = 2.1
            };
            loaf.Children.Add(earR);
            loaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M 75,88 C 77,80 74,77 70,79 C 67,81 65,84 64,86 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(246, 174, 198)))
            });

            // Tiny cyber cuff on sleeping right ear
            var sleepCuff = new Path
            {
                Data = Geometry.Parse("M 73,74 C 78,75 80,79 79,85 L 75,84 C 75,80 74,77 71,76 Z"),
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(215, 228, 240))),
                Stroke = InkBrush,
                StrokeThickness = 1.3
            };
            loaf.Children.Add(sleepCuff);

            var sleepHead = new Path
            {
                Data = Geometry.Parse("M 33,104 C 33,89 44,83 58,83 C 73,83 84,90 84,104 C 84,119 73,126 58,126 C 43,126 33,119 33,104 Z"),
                Fill = Frozen(new RadialGradientBrush(Color.FromRgb(202, 211, 224), Color.FromRgb(142, 153, 172))),
                Stroke = InkBrush,
                StrokeThickness = 2.2
            };
            loaf.Children.Add(sleepHead);

            // Peaceful closed eye + standby cyber visor
            loaf.Children.Add(new Path
            {
                Data = Geometry.Parse("M 42,106 Q 48,110 54,106"),
                Stroke = InkBrush,
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            });

            var sVisor = new Ellipse
            {
                Width = 14,
                Height = 14,
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(16, 26, 40))),
                Stroke = Frozen(new SolidColorBrush(Color.FromRgb(190, 206, 224))),
                StrokeThickness = 2.0
            };
            Canvas.SetLeft(sVisor, 62);
            Canvas.SetTop(sVisor, 99);
            loaf.Children.Add(sVisor);

            var sDot = new Ellipse { Width = 4.2, Height = 4.2, Fill = _ledPrimaryBrush };
            Canvas.SetLeft(sDot, 66.9);
            Canvas.SetTop(sDot, 103.9);
            loaf.Children.Add(sDot);

            // Cute tiny nose & tucked paws
            var sNose = new Ellipse { Width = 4.6, Height = 3.2, Fill = Frozen(new SolidColorBrush(Color.FromRgb(248, 152, 180))) };
            Canvas.SetLeft(sNose, 56);
            Canvas.SetTop(sNose, 111);
            loaf.Children.Add(sNose);

            var sPaw = new Ellipse
            {
                Width = 15,
                Height = 9,
                Fill = Frozen(new SolidColorBrush(Color.FromRgb(228, 235, 245))),
                Stroke = InkBrush,
                StrokeThickness = 1.8
            };
            Canvas.SetLeft(sPaw, 40);
            Canvas.SetTop(sPaw, 122);
            loaf.Children.Add(sPaw);

            var sCyberPaw = new Ellipse
            {
                Width = 15,
                Height = 9,
                Fill = Frozen(new LinearGradientBrush(Color.FromRgb(230, 240, 250), Color.FromRgb(126, 144, 166), 45)),
                Stroke = InkBrush,
                StrokeThickness = 1.8
            };
            Canvas.SetLeft(sCyberPaw, 62);
            Canvas.SetTop(sCyberPaw, 122);
            loaf.Children.Add(sCyberPaw);

            c.Children.Add(loaf);

            // Soft floating Zzz
            z1 = new TextBlock
            {
                Text = "z",
                Foreground = Frozen(new SolidColorBrush(Color.FromArgb(200, 148, 198, 255))),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                FontSize = 13,
                RenderTransform = _sleepZ1Trans
            };
            Canvas.SetLeft(z1, 88);
            Canvas.SetTop(z1, 60);
            c.Children.Add(z1);

            z2 = new TextBlock
            {
                Text = "Z",
                Foreground = Frozen(new SolidColorBrush(Color.FromArgb(225, 164, 212, 255))),
                FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                FontSize = 17,
                RenderTransform = _sleepZ2Trans
            };
            Canvas.SetLeft(z2, 102);
            Canvas.SetTop(z2, 42);
            c.Children.Add(z2);

            return c;
        }

        public void SetPose(CatPose pose)
        {
            if (_pose == pose) return;
            _pose = pose;
            ApplyPoseVisuals();
        }

        public void SetFacingLeft(bool left)
        {
            _flipScale.ScaleX = left ? -1.0 : 1.0;
        }

        public void SetLookTarget(double normX, double normY)
        {
            _targetLookX = Math.Max(-1.0, Math.Min(1.0, normX));
            _targetLookY = Math.Max(-1.0, Math.Min(1.0, normY));
        }

        public void TriggerPetBounce()
        {
            _bounceVel = -5.4;
            SpawnParticle(true);
            SpawnParticle(true);
            SpawnParticle(false);
        }

        public void ApplyLedTheme(LedTheme theme)
        {
            _theme = theme;
            Color primary, bright, glow;
            switch (theme)
            {
                case LedTheme.Electric:
                    primary = Color.FromRgb(106, 224, 255);
                    bright = Color.FromRgb(232, 246, 255);
                    glow = Color.FromArgb(115, 128, 138, 255);
                    break;
                case LedTheme.Gold:
                    primary = Color.FromRgb(255, 204, 68);
                    bright = Color.FromRgb(255, 246, 206);
                    glow = Color.FromArgb(105, 255, 190, 48);
                    break;
                case LedTheme.Rose:
                    primary = Color.FromRgb(255, 96, 132);
                    bright = Color.FromRgb(255, 212, 224);
                    glow = Color.FromArgb(105, 255, 86, 122);
                    break;
                case LedTheme.SleepBlue:
                    primary = Color.FromRgb(108, 168, 242);
                    bright = Color.FromRgb(186, 218, 255);
                    glow = Color.FromArgb(70, 96, 152, 232);
                    break;
                default:
                    primary = Color.FromRgb(56, 236, 255);
                    bright = Color.FromRgb(215, 252, 255);
                    glow = Color.FromArgb(95, 56, 236, 255);
                    break;
            }
            _ledPrimaryBrush.Color = primary;
            _ledBrightBrush.Color = bright;
            _ledGlowBrush.Color = glow;
            _ledGlowEffect.Color = primary;
        }

        private void ApplyPoseVisuals()
        {
            bool sleeping = (_pose == CatPose.Sleeping);
            _uprightRoot.Visibility = sleeping ? Visibility.Collapsed : Visibility.Visible;
            _sleepRoot.Visibility = sleeping ? Visibility.Visible : Visibility.Collapsed;

            _leftEyeOpen.Visibility = (_pose == CatPose.Idle || _pose == CatPose.Working || _pose == CatPose.Alert) ? Visibility.Visible : Visibility.Collapsed;
            _leftEyeBlink.Visibility = (_pose == CatPose.Blink) ? Visibility.Visible : Visibility.Collapsed;
            _leftEyeHappy.Visibility = (_pose == CatPose.Happy) ? Visibility.Visible : Visibility.Collapsed;

            _cyberEyeOpen.Visibility = (_pose == CatPose.Idle || _pose == CatPose.Working || _pose == CatPose.Alert) ? Visibility.Visible : Visibility.Collapsed;
            _cyberEyeBlink.Visibility = (_pose == CatPose.Blink) ? Visibility.Visible : Visibility.Collapsed;
            _cyberEyeHappy.Visibility = (_pose == CatPose.Happy) ? Visibility.Visible : Visibility.Collapsed;

            _holoDeck.Visibility = (_pose == CatPose.Working) ? Visibility.Visible : Visibility.Collapsed;
            _alertBadge.Visibility = (_pose == CatPose.Alert) ? Visibility.Visible : Visibility.Collapsed;

            double blushOp = (_pose == CatPose.Happy) ? 0.95 : 0.45;
            _blushLeft.Opacity = blushOp;
            _blushRight.Opacity = blushOp;
        }

        /// <summary>
        /// Advances silky 60fps procedural animation (dt in seconds).
        /// </summary>
        public void Step(double dt, bool isMoving)
        {
            _phase += dt;

            // Smooth cursor eye-tracking interpolation
            _lookX += (_targetLookX - _lookX) * Math.Min(1.0, dt * 8.0);
            _lookY += (_targetLookY - _lookY) * Math.Min(1.0, dt * 8.0);
            _organicPupilTrans.X = _lookX * 2.2;
            _organicPupilTrans.Y = _lookY * 1.6;
            _cyberPupilTrans.X = _lookX * 1.8;
            _cyberPupilTrans.Y = _lookY * 1.4;

            // Rotating cyber-HUD iris reticle
            double hudSpeed = (_pose == CatPose.Working) ? 140.0 : (_pose == CatPose.Alert ? 95.0 : 28.0);
            _hudRingRotate.Angle = (_hudRingRotate.Angle + hudSpeed * dt) % 360.0;

            // Spring bounce physics (on petting / arrival)
            if (Math.Abs(_bounceVel) > 0.01 || Math.Abs(_bounceY) > 0.01)
            {
                _bounceY += _bounceVel * dt * 28.0;
                _bounceVel += 18.0 * dt;
                if (_bounceY >= 0)
                {
                    _bounceY = 0;
                    _bounceVel = Math.Abs(_bounceVel) > 1.4 ? -_bounceVel * 0.32 : 0;
                }
            }
            _bodyBounceTrans.Y = _bounceY;

            // Spontaneous cute ear micro-twitch
            _earTwitchTimer -= dt;
            if (_earTwitchTimer <= 0)
            {
                _earTwitchTimer = 2.5 + _rng.NextDouble() * 5.0;
                _earTwitchAmount = 1.0;
            }
            if (_earTwitchAmount > 0)
            {
                _earTwitchAmount = Math.Max(0, _earTwitchAmount - dt * 5.5);
                double twitchDeg = Math.Sin(_earTwitchAmount * Math.PI * 2.0) * 7.5;
                _leftEarRotate.Angle = -twitchDeg;
                _rightEarRotate.Angle = twitchDeg * 0.45;
            }
            else
            {
                _leftEarRotate.Angle = Math.Sin(_phase * 1.6) * 1.2;
                _rightEarRotate.Angle = -Math.Sin(_phase * 1.6) * 0.8;
            }

            if (_pose == CatPose.Sleeping)
            {
                double b = Math.Sin(_phase * 1.7);
                _sleepBreathScale.ScaleY = 1.0 + b * 0.032;
                _sleepBreathScale.ScaleX = 1.0 - b * 0.014;

                double zCycle1 = (_phase * 0.42) % 1.0;
                double zCycle2 = ((_phase * 0.42) + 0.5) % 1.0;
                _sleepZ1Trans.Y = -zCycle1 * 18.0;
                _sleepZ1Trans.X = Math.Sin(zCycle1 * Math.PI * 2) * 3.0;
                _sleepZ1.Opacity = Math.Sin(zCycle1 * Math.PI) * 0.85;

                _sleepZ2Trans.Y = -zCycle2 * 22.0;
                _sleepZ2Trans.X = Math.Cos(zCycle2 * Math.PI * 2) * 4.0;
                _sleepZ2.Opacity = Math.Sin(zCycle2 * Math.PI) * 0.9;
            }
            else
            {
                // Gentle breathing & head tilt
                double breathFreq = (_pose == CatPose.Working) ? 5.2 : (isMoving ? 8.5 : 2.1);
                double breath = Math.Sin(_phase * breathFreq);
                _bodyBreathScale.ScaleY = 1.0 + breath * (isMoving ? 0.035 : 0.02);
                _bodyBreathScale.ScaleX = 1.0 - breath * 0.01;

                _headBobTrans.Y = Math.Sin(_phase * breathFreq - 0.5) * (isMoving ? 2.4 : 1.1);
                _headRotate.Angle = (_pose == CatPose.Happy)
                    ? Math.Sin(_phase * 6.5) * 4.8
                    : (_pose == CatPose.Working ? Math.Sin(_phase * 3.8) * 2.2 : Math.Sin(_phase * 1.1) * 2.0 + _lookX * 3.5);

                // Silky tail swish
                double tailFreq = (_pose == CatPose.Happy || _pose == CatPose.Working) ? 5.5 : (isMoving ? 7.5 : 2.0);
                double tailAmp = (_pose == CatPose.Happy) ? 14.0 : 9.0;
                _tailRotate.Angle = Math.Sin(_phase * tailFreq) * tailAmp;

                // Paw animations!
                if (_pose == CatPose.Working)
                {
                    // Rapid alternating cute paw typing right onto the holographic deck!
                    double tapL = Math.Max(0, Math.Sin(_phase * 18.0));
                    double tapR = Math.Max(0, Math.Sin(_phase * 18.0 + Math.PI));
                    _leftPawTrans.Y = -10.5 - tapL * 4.5;
                    _rightPawTrans.Y = -10.5 - tapR * 4.5;

                    for (int i = 0; i < _holoBars.Length; i++)
                    {
                        _holoBars[i].Opacity = 0.4 + 0.6 * (0.5 + 0.5 * Math.Sin(_phase * 9.0 + i * 1.3));
                    }

                    _particleCooldown -= dt;
                    if (_particleCooldown <= 0)
                    {
                        _particleCooldown = 0.55;
                        SpawnParticle(false);
                    }
                }
                else if (isMoving)
                {
                    // Bouncy little paw trot!
                    _leftPawTrans.Y = -Math.Max(0, Math.Sin(_phase * 14.0)) * 5.5;
                    _rightPawTrans.Y = -Math.Max(0, Math.Sin(_phase * 14.0 + Math.PI)) * 5.5;
                }
                else if (_pose == CatPose.Happy)
                {
                    _leftPawTrans.Y = -Math.Abs(Math.Sin(_phase * 7.0)) * 2.5;
                    _rightPawTrans.Y = -Math.Abs(Math.Sin(_phase * 7.0 + 0.5)) * 2.5;
                    _particleCooldown -= dt;
                    if (_particleCooldown <= 0)
                    {
                        _particleCooldown = 0.65;
                        SpawnParticle(true);
                    }
                }
                else
                {
                    _leftPawTrans.Y *= 0.8;
                    _rightPawTrans.Y *= 0.8;
                }
            }

            UpdateParticles(dt);
        }

        private void SpawnParticle(bool heart)
        {
            if (_particles.Count > 10) return;

            UIElement vis;
            if (heart)
            {
                vis = new Path
                {
                    Data = Geometry.Parse("M 6,11 C 6,11 0,7.2 0,3.4 C 0,1.4 1.6,0 3.4,0 C 4.7,0 5.6,0.7 6,1.8 C 6.4,0.7 7.3,0 8.6,0 C 10.4,0 12,1.4 12,3.4 C 12,7.2 6,11 6,11 Z"),
                    Fill = Frozen(new SolidColorBrush(Color.FromRgb(255, 114, 158))),
                    Effect = new DropShadowEffect { Color = Color.FromRgb(255, 92, 146), BlurRadius = 6, ShadowDepth = 0, Opacity = 0.6 }
                };
            }
            else
            {
                vis = new Path
                {
                    Data = Geometry.Parse("M 5,0 L 6.3,3.7 L 10,5 L 6.3,6.3 L 5,10 L 3.7,6.3 L 0,5 L 3.7,3.7 Z"),
                    Fill = _ledBrightBrush,
                    Effect = _ledGlowEffect
                };
            }

            var tr = new TranslateTransform();
            var sc = new ScaleTransform(0.7, 0.7, 5, 5);
            var tg = new TransformGroup();
            tg.Children.Add(sc);
            tg.Children.Add(tr);
            vis.RenderTransform = tg;

            double sx = heart ? (46 + _rng.NextDouble() * 64) : (104 + _rng.NextDouble() * 28);
            double sy = heart ? (4 + _rng.NextDouble() * 10) : (4 + _rng.NextDouble() * 14);
            tr.X = sx;
            tr.Y = sy;

            _particleLayer.Children.Add(vis);
            _particles.Add(new FloatingParticle
            {
                Visual = vis,
                Trans = tr,
                Scale = sc,
                Age = 0,
                MaxAge = 1.15 + _rng.NextDouble() * 0.45,
                StartX = sx,
                StartY = sy,
                DriftX = (_rng.NextDouble() - 0.5) * 18.0,
                RiseSpeed = 24.0 + _rng.NextDouble() * 14.0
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
                p.Trans.X = p.StartX + p.DriftX * t + Math.Sin(t * Math.PI * 2.5) * 3.5;
                p.Trans.Y = p.StartY - p.RiseSpeed * t;
                double s = 0.65 + 0.45 * Math.Sin(Math.Min(1.0, t * 2.0) * Math.PI * 0.5);
                p.Scale.ScaleX = s;
                p.Scale.ScaleY = s;
                p.Visual.Opacity = t < 0.2 ? (t / 0.2) : (1.0 - (t - 0.2) / 0.8);
            }
        }

        /// <summary>
        /// Renders a crisp anti-aliased 32x32 cyber-cat head icon for the Windows System Tray.
        /// </summary>
        public static Icon CreateTrayIcon()
        {
            using (var bmp = new Bitmap(32, 32, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(System.Drawing.Color.Transparent);

                    using (var fur = new SolidBrush(System.Drawing.Color.FromArgb(164, 174, 192)))
                    using (var pink = new SolidBrush(System.Drawing.Color.FromArgb(248, 162, 188)))
                    using (var ink = new System.Drawing.Pen(System.Drawing.Color.FromArgb(32, 38, 50), 1.8f))
                    using (var amber = new SolidBrush(System.Drawing.Color.FromArgb(246, 186, 52)))
                    using (var silver = new SolidBrush(System.Drawing.Color.FromArgb(224, 236, 248)))
                    using (var dark = new SolidBrush(System.Drawing.Color.FromArgb(14, 24, 38)))
                    using (var cyan = new SolidBrush(System.Drawing.Color.FromArgb(56, 236, 255)))
                    {
                        // Left & right ears
                        var lEar = new[] { new System.Drawing.PointF(5, 13), new System.Drawing.PointF(6, 3), new System.Drawing.PointF(13, 9) };
                        var rEar = new[] { new System.Drawing.PointF(27, 13), new System.Drawing.PointF(26, 3), new System.Drawing.PointF(19, 9) };
                        g.FillPolygon(fur, lEar); g.DrawPolygon(ink, lEar);
                        g.FillPolygon(fur, rEar); g.DrawPolygon(ink, rEar);

                        // Head oval
                        g.FillEllipse(fur, 4, 8, 24, 21);
                        g.DrawEllipse(ink, 4, 8, 24, 21);

                        // Left amber eye
                        g.FillEllipse(amber, 8, 15, 6, 6);
                        g.DrawEllipse(ink, 8, 15, 6, 6);

                        // Right cyber eye
                        g.FillEllipse(silver, 17, 14, 8, 8);
                        g.DrawEllipse(ink, 17, 14, 8, 8);
                        g.FillEllipse(dark, 18.5f, 15.5f, 5, 5);
                        g.FillEllipse(cyan, 19.5f, 16.5f, 3, 3);

                        // Pink nose
                        g.FillEllipse(pink, 14.5f, 21, 3, 2.2f);
                    }
                }
                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }
    }
}
