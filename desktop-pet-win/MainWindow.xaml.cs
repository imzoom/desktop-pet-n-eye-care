using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Media;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace DesktopPet
{
    public class FrameMetadata
    {
        public int index { get; set; }
        public string file { get; set; } = string.Empty;
        public int groundBaseline { get; set; }
        public int pixelCount { get; set; }
    }

    public class AnimationData
    {
        public string name { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
        public double fps { get; set; } = 24;
        public int durationMs { get; set; }
        public bool loop { get; set; } = true;
        public string? nextAnimation { get; set; }
        public int totalFrames { get; set; }
        public List<int> frameSequence { get; set; } = new();
        public string framesDir { get; set; } = string.Empty;
        public List<FrameMetadata> frames { get; set; } = new();

        internal List<BitmapImage> CachedBitmaps = new();
    }

    public class CharacterData
    {
        public string id { get; set; } = string.Empty;
        public string name { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
        public string facing { get; set; } = "right";
        public string themeColor { get; set; } = "#38BDF8";
        public string eyeHealthHeader { get; set; } = string.Empty;
        public string eyeHealthQuote { get; set; } = string.Empty;
        public string defaultAnimation { get; set; } = "idle";
        public string locomotionAnimation { get; set; } = "run";
        public string primaryAction { get; set; } = "attack";
        public string secondaryAction { get; set; } = "attack";
        public Dictionary<string, AnimationData> animations { get; set; } = new();
    }

    public class AppConfig
    {
        public string version { get; set; } = string.Empty;
        public string defaultCharacter { get; set; } = "hooded-blade";
        public Dictionary<string, CharacterData> characters { get; set; } = new();
        public Dictionary<string, AnimationData>? animations { get; set; }
    }

    public partial class MainWindow : Window
    {
        private enum RoamingPace { Chill, Active, Still }

        private AppConfig? _config;
        private readonly Dictionary<string, CharacterData> _characters = new();
        private CharacterData? _activeCharacter;
        private AnimationData? _currentAnimation;
        private int _sequenceIndex = 0;
        private readonly DispatcherTimer _timer = new();
        private string _baseDirectory = string.Empty;
        private Point _dragStartPoint;
        private double _speedMultiplier = 1.0;
        private bool _userIsDragging = false;

        // Position & Pacing State (in WPF Device-Independent Pixels)
        private double _currentPosX;
        private double _currentPosY;
        private readonly Random _rng = new();
        private bool _isAutonomous = true;
        private RoamingPace _roamingPace = RoamingPace.Chill; // Default: Chill & Relaxed
        private int _idleFramesRemaining = 200; // 8+ seconds of calm start
        private int _runFramesRemaining = 0;
        private double _targetX = 0;
        private double _targetY = 0;
        private double _moveSpeed = 3.6;
        private bool _facingLeft = false;

        // Hooded Blade: fast dashes, real jumps (window follows an arc) and chained funny combos
        private const double BladeRunFps = 32;
        private const double HopFps = 36;
        private const int HopFramesPerImage = 3; // Hold each jump frame for 3 ticks so the arc is smooth
        private bool _isHopping = false;
        private double _hopStartX, _hopStartY, _hopEndX, _hopHeight;
        private int _hopTick, _hopTotalTicks;
        private int _framesPerImage = 1;
        private int _frameHoldCounter = 0;
        private readonly Queue<Action> _comboQueue = new();

        private bool IsBlade => _activeCharacter?.id == "hooded-blade";
        private bool NaturalFacingLeft => string.Equals(_activeCharacter?.facing, "left", StringComparison.OrdinalIgnoreCase);
        private int _defeatHoldTicks = 0;

        private string GetLocomotionAnimation()
        {
            if (_activeCharacter == null) return "run";
            if (!string.IsNullOrEmpty(_activeCharacter.locomotionAnimation) && _activeCharacter.animations.ContainsKey(_activeCharacter.locomotionAnimation))
                return _activeCharacter.locomotionAnimation;
            foreach (var candidate in new[] { "run", "walk", "march", "fly", "glide" })
            {
                if (_activeCharacter.animations.ContainsKey(candidate)) return candidate;
            }
            return _activeCharacter.defaultAnimation;
        }

        private bool IsMovingAnimation(string? animName)
        {
            if (string.IsNullOrEmpty(animName)) return false;
            return animName == "run" || animName == "walk" || animName == "march" || animName == "fly" || animName == "glide";
        }

        // 👁️ 20-20-20 Eye Health Care Timer & State
        private readonly DispatcherTimer _eyeHealthTimer = new();
        private int _eyeHealthIntervalMinutes = 20; // Default: 20 minutes (20-20-20 rule)
        private int _eyeHealthSecondsRemaining = 20 * 60;
        private bool _eyeHealthEnabled = true;
        private bool _isEyeBreakActive = false;
        private int _eyeBreakSecondsLeft = 20;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += MainWindow_Loaded;
            PreviewKeyDown += MainWindow_PreviewKeyDown;
            KeyDown += MainWindow_PreviewKeyDown;
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                // Guarantee pet starts clearly visible in bottom-right corner of user's primary screen
                Left = SystemParameters.WorkArea.Right - Width - 60;
                Top = SystemParameters.WorkArea.Bottom - Height - 40;

                _currentPosX = Left;
                _currentPosY = Top;

                LoadAnimationConfig();
                PopulateCharacterMenu();
                SetupTimer();
                SetupEyeHealthTimer();

                string startChar = _characters.ContainsKey("hooded-blade") ? "hooded-blade" : (_characters.Keys.FirstOrDefault() ?? "robot");
                SwitchCharacter(startChar);

                Focus();
                Keyboard.Focus(this);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error in MainWindow_Loaded: {ex}");
            }
        }

        private List<Rect> GetConnectedScreens()
        {
            var screens = new List<Rect>();

            // 1. Primary screen in WPF DIP coordinates (guaranteed exact)
            var primaryWork = new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top,
                                       SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
            screens.Add(primaryWork);

            // 2. Multi-monitor support across extended screens using WPF VirtualScreen coordinates
            double vLeft = SystemParameters.VirtualScreenLeft;
            double vWidth = SystemParameters.VirtualScreenWidth;
            double vTop = SystemParameters.VirtualScreenTop;

            // Secondary screen to the left (e.g. DISPLAY5 at X < 0)
            if (vLeft < -50)
            {
                double leftWidth = Math.Abs(vLeft);
                screens.Add(new Rect(vLeft, vTop, leftWidth, primaryWork.Height));
            }

            // Secondary screen to the right (if present)
            double rightEdge = vLeft + vWidth;
            if (rightEdge > primaryWork.Right + 50)
            {
                screens.Add(new Rect(primaryWork.Right, vTop, rightEdge - primaryWork.Right, primaryWork.Height));
            }

            return screens;
        }

        #region Eye Health 20-20-20 System

        private void SetupEyeHealthTimer()
        {
            _eyeHealthSecondsRemaining = _eyeHealthIntervalMinutes * 60;
            _eyeHealthTimer.Interval = TimeSpan.FromSeconds(1);
            _eyeHealthTimer.Tick += EyeHealthTimer_Tick;
            _eyeHealthTimer.Start();
        }

        private void EyeHealthTimer_Tick(object? sender, EventArgs e)
        {
            if (!_eyeHealthEnabled) return;

            if (_isEyeBreakActive)
            {
                _eyeBreakSecondsLeft--;
                if (_eyeBreakSecondsLeft > 0)
                {
                    EyeHealthProgress.Value = _eyeBreakSecondsLeft;
                    EyeHealthCountdown.Text = $"Looking 20ft away... {_eyeBreakSecondsLeft}s";
                }
                else
                {
                    EyeHealthProgress.Value = 0;
                    EyeHealthCountdown.Text = "Eyes refreshed! Keep up the good work ✨";
                    DismissEyeHealthAlert(delayedFade: true);
                }
                return;
            }

            _eyeHealthSecondsRemaining--;
            if (_eyeHealthSecondsRemaining <= 0)
            {
                ShowEyeHealthAlert();
            }
        }

        public void ShowEyeHealthAlert()
        {
            _isEyeBreakActive = true;
            _eyeBreakSecondsLeft = 20;

            string hexColor = !string.IsNullOrEmpty(_activeCharacter?.themeColor) ? _activeCharacter.themeColor : "#38BDF8";
            Color themeColor;
            try { themeColor = (Color)ColorConverter.ConvertFromString(hexColor); }
            catch { themeColor = (Color)ColorConverter.ConvertFromString("#38BDF8"); }

            var brush = new SolidColorBrush(themeColor);
            EyeHealthBubble.BorderBrush = brush;
            EyeHealthHeader.Foreground = brush;
            EyeHealthProgress.Foreground = brush;

            string header = !string.IsNullOrEmpty(_activeCharacter?.eyeHealthHeader)
                ? _activeCharacter.eyeHealthHeader
                : $"👁️ {_activeCharacter?.name ?? "Desktop Pet"}: Eye Health Break";

            string message = !string.IsNullOrEmpty(_activeCharacter?.eyeHealthQuote)
                ? _activeCharacter.eyeHealthQuote
                : $"{_activeCharacter?.name ?? "Your companion"} reminds you: 20 minutes of focus have passed! Rest your eyes 20 feet away for 20 seconds. ✨";

            EyeHealthHeader.Text = header;
            EyeHealthMessage.Text = message;

            EyeHealthProgress.Maximum = 20;
            EyeHealthProgress.Value = 20;
            EyeHealthCountdown.Text = "Looking 20ft away... 20s";

            // Make bubble visible and smoothly fade in
            EyeHealthBubble.Visibility = Visibility.Visible;
            var fadeIn = new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(350));
            EyeHealthBubble.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            // Play gentle system chime
            try
            {
                SystemSounds.Asterisk.Play();
            }
            catch { }

            // Bring pet to calm idle stance during break
            StopCombo();
            PlayAnimation("idle");
        }

        public void DismissEyeHealthAlert(bool delayedFade = false)
        {
            _isEyeBreakActive = false;
            _eyeHealthSecondsRemaining = _eyeHealthIntervalMinutes * 60; // Reset next interval countdown

            var fadeOut = new DoubleAnimation(1.0, 0.0, TimeSpan.FromMilliseconds(delayedFade ? 1200 : 300));
            if (delayedFade)
            {
                fadeOut.BeginTime = TimeSpan.FromSeconds(1.5);
            }
            fadeOut.Completed += (s, e) =>
            {
                if (!_isEyeBreakActive)
                {
                    EyeHealthBubble.Visibility = Visibility.Collapsed;
                }
            };
            EyeHealthBubble.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }

        private void EyeHealthBubble_Click(object sender, MouseButtonEventArgs e)
        {
            DismissEyeHealthAlert(delayedFade: false);
        }

        private void MenuEyeHealthToggle_Click(object sender, RoutedEventArgs e)
        {
            _eyeHealthEnabled = MenuItemEyeHealthEnabled.IsChecked;
            if (!_eyeHealthEnabled && _isEyeBreakActive)
            {
                DismissEyeHealthAlert(delayedFade: false);
            }
        }

        private void MenuEyeHealthTest_Click(object sender, RoutedEventArgs e)
        {
            ShowEyeHealthAlert();
        }

        private void MenuEyeInterval20_Click(object sender, RoutedEventArgs e) => SetEyeInterval(20, MenuItemEyeInterval20);
        private void MenuEyeInterval30_Click(object sender, RoutedEventArgs e) => SetEyeInterval(30, MenuItemEyeInterval30);
        private void MenuEyeInterval45_Click(object sender, RoutedEventArgs e) => SetEyeInterval(45, MenuItemEyeInterval45);

        private void SetEyeInterval(int minutes, System.Windows.Controls.MenuItem selectedItem)
        {
            _eyeHealthIntervalMinutes = minutes;
            _eyeHealthSecondsRemaining = minutes * 60;
            MenuItemEyeInterval20.IsChecked = (selectedItem == MenuItemEyeInterval20);
            MenuItemEyeInterval30.IsChecked = (selectedItem == MenuItemEyeInterval30);
            MenuItemEyeInterval45.IsChecked = (selectedItem == MenuItemEyeInterval45);
        }

        #endregion

        private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            // Subscribed to both PreviewKeyDown and KeyDown: only handle each key press once
            if (e.Handled || e.IsRepeat) return;
            HandleKey(e.Key);
            e.Handled = true;
        }

        private void HandleKey(Key key)
        {
            if (key == Key.C)
            {
                var keys = _characters.Keys.ToList();
                int currentIndex = keys.IndexOf(_activeCharacter?.id ?? "");
                int nextIndex = (currentIndex + 1) % keys.Count;
                SwitchCharacter(keys[nextIndex]);
            }
            else if (key == Key.M)
            {
                JumpToNextScreen();
            }
            else if (key == Key.Space || key == Key.S)
            {
                TriggerPrimaryAction();
            }
            else if (key == Key.A)
            {
                TriggerSecondaryAction();
            }
            else if (key == Key.J)
            {
                TriggerJumpAction();
            }
            else if (key == Key.F)
            {
                TriggerStunt(() => StartFrontFlip());
            }
            else if (key == Key.B)
            {
                TriggerStunt(() => StartBackflip());
            }
            else if (key == Key.U)
            {
                TriggerStunt(() => StartSkyJump());
            }
            else if (key == Key.L)
            {
                TriggerStunt(() => StartScreenLeap());
            }
            else if (key == Key.D)
            {
                TriggerStunt(() => StartDance());
            }
            else if (key == Key.P)
            {
                if (_activeCharacter?.animations.ContainsKey("punch") == true) TriggerManualAction("punch");
                else TriggerPrimaryAction();
            }
            else if (key == Key.R)
            {
                TriggerManualAction(GetLocomotionAnimation());
            }
            else if (key == Key.I)
            {
                TriggerManualAction("idle");
            }
            else if (key == Key.Escape)
            {
                Close();
            }
        }

        private void TriggerPrimaryAction()
        {
            if (_activeCharacter == null) return;
            string primary = _activeCharacter.primaryAction;
            if (string.IsNullOrEmpty(primary) || !_activeCharacter.animations.ContainsKey(primary))
            {
                var locomotion = GetLocomotionAnimation();
                var actions = _activeCharacter.animations.Keys.Where(k => k != "idle" && k != locomotion).ToList();
                primary = actions.Count > 0 ? actions[0] : _activeCharacter.defaultAnimation;
            }
            TriggerManualAction(primary);
        }

        private void TriggerSecondaryAction()
        {
            if (_activeCharacter == null) return;
            string secondary = _activeCharacter.secondaryAction;
            if (string.IsNullOrEmpty(secondary) || !_activeCharacter.animations.ContainsKey(secondary))
            {
                var locomotion = GetLocomotionAnimation();
                var actions = _activeCharacter.animations.Keys.Where(k => k != "idle" && k != locomotion).ToList();
                secondary = actions.Count > 1 ? actions[1] : (actions.Count > 0 ? actions[0] : _activeCharacter.defaultAnimation);
            }
            TriggerManualAction(secondary);
        }

        private void TriggerJumpAction()
        {
            StopCombo();
            if (_activeCharacter?.animations.ContainsKey("jump") == true)
            {
                double distance = _rng.NextDouble() * 110 + 90;
                StartHop(PickDirection(distance, _facingLeft ? -1 : 1), distance, _rng.NextDouble() * 50 + 80);
            }
            else
            {
                double distance = _rng.NextDouble() * 90 + 70;
                StartHop(PickDirection(distance, _facingLeft ? -1 : 1), distance, _rng.NextDouble() * 40 + 60);
            }
        }

        private void TriggerStunt(Action startStunt)
        {
            if (!IsBlade) return;
            StopCombo();
            startStunt();
        }

        private void TriggerManualAction(string animName)
        {
            StopCombo();
            if (IsMovingAnimation(animName))
            {
                StartNewRunTarget(forceLongDistance: true);
            }
            PlayAnimation(animName);
        }

        public void SwitchCharacter(string characterId)
        {
            if (!_characters.TryGetValue(characterId, out var character)) return;

            StopCombo();
            _activeCharacter = character;
            
            UpdateCharacterMenuCheckmarks(characterId);

            if (MenuItemPower != null)
            {
                string act = FormatActionName(_activeCharacter.primaryAction);
                MenuItemPower.Header = $"⚡ {act} (Space / Click)";
            }
            if (MenuItemAttack != null)
            {
                string act = FormatActionName(_activeCharacter.secondaryAction);
                MenuItemAttack.Header = $"🗡️ {act} (A)";
            }
            if (MenuItemRun != null)
            {
                string loco = FormatActionName(_activeCharacter.locomotionAnimation);
                MenuItemRun.Header = $"🏃 {loco} (R)";
            }
            if (MenuItemJump != null)
            {
                MenuItemJump.Visibility = _activeCharacter.animations.ContainsKey("jump") ? Visibility.Visible : Visibility.Collapsed;
            }
            if (MenuItemStunts != null)
            {
                MenuItemStunts.Visibility = (IsBlade || _activeCharacter.animations.ContainsKey("jump")) ? Visibility.Visible : Visibility.Collapsed;
            }

            PopulateActionsMenu();

            Title = $"Desktop Pet - {character.name} & Eye Care";

            RootGrid.ToolTip = $"{character.name}: {character.description}. Right-click for options. 20-20-20 Eye health enabled.";

            SetFacing(false);
            _idleFramesRemaining = _rng.Next(25, 50);
            PlayAnimation(_activeCharacter.defaultAnimation);
        }

        private static BitmapImage LoadBitmapFromStream(Stream stream)
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.StreamSource = stream;
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }

        private void LoadAnimationConfig()
        {
            var candidatePaths = new[]
            {
                Path.Combine(AppContext.BaseDirectory, "animation-config.json"),
                Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "animation-config.json"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "animation-config.json"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "animation-config.json")
            };

            string configPath = string.Empty;
            foreach (var path in candidatePaths)
            {
                var full = Path.GetFullPath(path);
                if (File.Exists(full))
                {
                    configPath = full;
                    break;
                }
            }

            string json = string.Empty;
            if (!string.IsNullOrEmpty(configPath))
            {
                _baseDirectory = Path.GetDirectoryName(configPath)!;
                json = File.ReadAllText(configPath);
            }
            else
            {
                // Fallback to embedded assembly resource for zero-dependency standalone execution
                var assembly = typeof(MainWindow).Assembly;
                using var stream = assembly.GetManifestResourceStream("animation-config.json");
                if (stream != null)
                {
                    using var reader = new StreamReader(stream);
                    json = reader.ReadToEnd();
                    _baseDirectory = AppContext.BaseDirectory;
                }
            }

            if (string.IsNullOrEmpty(json))
            {
                MessageBox.Show("Could not find animation-config.json on disk or as embedded resource.", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            _config = JsonSerializer.Deserialize<AppConfig>(json);
            if (_config == null) return;

            if (_config.characters != null && _config.characters.Count > 0)
            {
                foreach (var (charId, character) in _config.characters)
                {
                    character.id = charId;
                    CacheCharacterBitmaps(character);
                    _characters[charId] = character;
                }
            }
            else if (_config.animations != null)
            {
                var fallbackChar = new CharacterData
                {
                    id = "default",
                    name = "Desktop Pet",
                    animations = _config.animations
                };
                CacheCharacterBitmaps(fallbackChar);
                _characters["default"] = fallbackChar;
            }

            // Dynamically scan extracted_frames folder for any new characters added by the user
            ScanExtractedFramesFolder();
        }

        private void CacheCharacterBitmaps(CharacterData character)
        {
            var assembly = typeof(MainWindow).Assembly;

            foreach (var (_, anim) in character.animations)
            {
                anim.CachedBitmaps = new List<BitmapImage>();
                string framesDir = string.IsNullOrEmpty(_baseDirectory) ? "" : Path.Combine(_baseDirectory, anim.framesDir);

                if (!string.IsNullOrEmpty(framesDir) && Directory.Exists(framesDir))
                {
                    var files = Directory.GetFiles(framesDir, "frame_*.png").OrderBy(f => f).ToList();
                    foreach (var file in files)
                    {
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.UriSource = new Uri(file, UriKind.Absolute);
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                        bitmap.EndInit();
                        bitmap.Freeze();
                        anim.CachedBitmaps.Add(bitmap);
                    }
                }

                // If no frames on disk, load from embedded assembly resources
                if (anim.CachedBitmaps.Count == 0 && anim.frames != null)
                {
                    string dirPrefix = anim.framesDir.Replace('\\', '/').Trim('/');
                    foreach (var frame in anim.frames)
                    {
                        string resName = $"{dirPrefix}/{frame.file}";
                        using var stream = assembly.GetManifestResourceStream(resName);
                        if (stream != null)
                        {
                            anim.CachedBitmaps.Add(LoadBitmapFromStream(stream));
                        }
                    }
                }
            }
        }

        private void SetupTimer()
        {
            _timer.Tick += Timer_Tick;
        }

        public void PlayAnimation(string name, double? customFps = null, int framesPerImage = 1)
        {
            if (_activeCharacter == null || !_activeCharacter.animations.TryGetValue(name, out var anim))
            {
                return;
            }

            if (anim.CachedBitmaps.Count == 0) return;

            if (name != "jump") CancelHop();
            if (customFps == null && name == "run" && IsBlade) customFps = BladeRunFps;

            _currentAnimation = anim;
            _sequenceIndex = 0;
            _framesPerImage = Math.Max(1, framesPerImage);
            _frameHoldCounter = 0;
            _defeatHoldTicks = 0;

            double fps = (customFps ?? anim.fps) * _speedMultiplier;
            if (fps <= 0) fps = 24;

            _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / fps);
            _timer.Stop();

            RenderCurrentFrame();
            _timer.Start();
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            if (_currentAnimation == null || _currentAnimation.CachedBitmaps.Count == 0) return;

            if (_isHopping && !_userIsDragging)
            {
                UpdateHop();
            }

            // Pause autonomous roaming during active eye breaks (and while a stunt is in control)
            if (_isAutonomous && !_userIsDragging && !_isEyeBreakActive && !IsStuntActive)
            {
                HandleAutonomousBehavior();
            }

            if (++_frameHoldCounter < _framesPerImage) return;
            _frameHoldCounter = 0;

            var seq = _currentAnimation.frameSequence;
            if (seq.Count == 0)
            {
                seq = Enumerable.Range(0, _currentAnimation.CachedBitmaps.Count).ToList();
            }

            if (_sequenceIndex + 1 < seq.Count)
            {
                _sequenceIndex++;
                RenderCurrentFrame();
            }
            else
            {
                if (_currentAnimation.loop)
                {
                    _sequenceIndex = 0;
                    RenderCurrentFrame();
                }
                else
                {
                    // A stunt is in control: hold the last frame until it says otherwise
                    if (IsStuntActive) return;

                    if (_isHopping) FinishHop();

                    if ((_currentAnimation.name == "death" || _currentAnimation.name == "shutdown") && _defeatHoldTicks < 30)
                    {
                        _defeatHoldTicks++;
                        return;
                    }
                    _defeatHoldTicks = 0;

                    // Action finished: Blade rests 2.5-5s, Robot rests peacefully for 6 to 14 seconds
                    ContinueAfterAction(_currentAnimation.nextAnimation ?? "idle");
                }
            }
        }

        private void HandleAutonomousBehavior()
        {
            string current = _currentAnimation?.name ?? "idle";

            // If moss-knight is rolling, physically glide forward along the floor!
            if (current == "roll")
            {
                double rollStep = (_facingLeft ? -1 : 1) * 3.8;
                _currentPosX += rollStep;
                double vLeft = SystemParameters.VirtualScreenLeft;
                double vRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
                _currentPosX = Math.Clamp(_currentPosX, vLeft, vRight);
                Left = _currentPosX;
                return;
            }

            if (IsMovingAnimation(current))
            {
                double dx = _targetX - _currentPosX;
                double dy = _targetY - _currentPosY;
                double dist = Math.Sqrt(dx * dx + dy * dy);

                if (dist > 10 && _runFramesRemaining > 0)
                {
                    _runFramesRemaining--;

                    double speed = Math.Min(dist * 0.08 + 2.8, _moveSpeed);
                    double stepX = (dx / dist) * speed;
                    double stepY = (dy / dist) * speed;

                    if (stepX < -0.3) SetFacing(true);
                    else if (stepX > 0.3) SetFacing(false);

                    _currentPosX += stepX;
                    _currentPosY += stepY;

                    double vLeft = SystemParameters.VirtualScreenLeft;
                    double vRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - Width;
                    double vTop = SystemParameters.VirtualScreenTop;
                    double vBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - Height;

                    _currentPosX = Math.Clamp(_currentPosX, vLeft, vRight);
                    _currentPosY = Math.Clamp(_currentPosY, vTop, vBottom);

                    Left = _currentPosX;
                    Top = _currentPosY;
                }
                else
                {
                    if (TryRunNextComboStep()) return;

                    // Arrived at destination: 75% chance to perform an action, 25% take a quick breather
                    if (_rng.Next(100) < 75)
                    {
                        PlayRandomActionForCharacter();
                    }
                    else
                    {
                        _idleFramesRemaining = _rng.Next(25, 55);
                        PlayAnimation("idle");
                    }
                }
            }
            else if (current == "idle")
            {
                _idleFramesRemaining--;
                if (_idleFramesRemaining <= 0)
                {
                    if (TryRunNextComboStep()) return;

                    if (_roamingPace == RoamingPace.Still)
                    {
                        int stillRoll = _rng.Next(100);
                        if (stillRoll < 30)
                        {
                            PlayRandomActionForCharacter();
                        }
                        else
                        {
                            _idleFramesRemaining = _rng.Next(100, 200);
                        }
                        return;
                    }

                    if (IsBlade)
                    {
                        StartRandomBladeMove();
                        return;
                    }

                    int roll = _rng.Next(100);
                    int roamChance = (_roamingPace == RoamingPace.Active) ? 75 : 60;

                    if (roll < roamChance)
                    {
                        StartNewRunTarget(forceLongDistance: false);
                        PlayAnimation(GetLocomotionAnimation());
                    }
                    else
                    {
                        PlayRandomActionForCharacter();
                    }
                }
            }
        }

        private void PlayRandomActionForCharacter()
        {
            if (_activeCharacter == null || _activeCharacter.animations.Count == 0) return;

            string locomotion = GetLocomotionAnimation();
            var actions = _activeCharacter.animations.Keys
                .Where(k => k != "idle" && k != locomotion && _activeCharacter.animations[k].CachedBitmaps.Count > 0)
                .ToList();

            if (actions.Count == 0)
            {
                _idleFramesRemaining = _rng.Next(25, 55);
                PlayAnimation("idle");
                return;
            }

            string chosen = actions[_rng.Next(actions.Count)];

            if (chosen == "jump")
            {
                double distance = _rng.NextDouble() * 80 + 60;
                StartHop(PickDirection(distance, _facingLeft ? -1 : 1), distance, _rng.NextDouble() * 35 + 50);
            }
            else
            {
                PlayAnimation(chosen);
            }
        }

        private void StartNewRunTarget(bool forceLongDistance = false)
        {
            var screens = GetConnectedScreens();
            var petCenter = new Point(Left + Width / 2, Top + Height / 2);
            var currentScreen = screens.FirstOrDefault(s => s.Contains(petCenter));
            if (currentScreen == default) currentScreen = screens[0];

            Rect targetScreen;

            // In Chill mode: 80% strolls nearby on current screen, 20% cross-monitor
            bool crossMonitor = (screens.Count > 1) && (forceLongDistance || (_rng.Next(100) < (_roamingPace == RoamingPace.Active ? 50 : 20)));

            if (crossMonitor)
            {
                var otherScreens = screens.Where(s => s != currentScreen).ToList();
                targetScreen = otherScreens[_rng.Next(otherScreens.Count)];

                double minX = targetScreen.Left + 30;
                double maxX = Math.Max(minX, targetScreen.Right - Width - 30);
                double minY = targetScreen.Top + targetScreen.Height * 0.20;
                double maxY = Math.Max(minY, targetScreen.Bottom - Height - 30);

                _targetX = _rng.NextDouble() * (maxX - minX) + minX;
                _targetY = _rng.NextDouble() * (maxY - minY) + minY;
            }
            else
            {
                // Local stroll on current screen (180 to 500 pixels away for healthy roaming)
                targetScreen = currentScreen;
                double strollDistance = IsBlade ? (_rng.NextDouble() * 350 + 200) : (_rng.NextDouble() * 320 + 180);
                double strollOffsetX = strollDistance * (_rng.Next(2) == 0 ? 1 : -1);
                double strollOffsetY = (_rng.NextDouble() * 100 - 50);

                double candX = Left + strollOffsetX;
                double candY = Top + strollOffsetY;

                double minX = targetScreen.Left + 25;
                double maxX = Math.Max(minX, targetScreen.Right - Width - 25);
                double minY = targetScreen.Top + targetScreen.Height * 0.15;
                double maxY = Math.Max(minY, targetScreen.Bottom - Height - 25);

                _targetX = Math.Clamp(candX, minX, maxX);
                _targetY = Math.Clamp(candY, minY, maxY);
            }

            _currentPosX = Left;
            _currentPosY = Top;

            double dx = _targetX - _currentPosX;
            double dy = _targetY - _currentPosY;
            double dist = Math.Sqrt(dx * dx + dy * dy);

            // Orient character towards destination immediately
            if (dx < -3) SetFacing(true);
            else if (dx > 3) SetFacing(false);

            // Normalize speed to animation FPS so 10-14 FPS walkers/marchers don't crawl!
            if (IsBlade)
            {
                _moveSpeed = GetBladeRunSpeed();
            }
            else
            {
                string loco = GetLocomotionAnimation();
                double animFps = (_activeCharacter != null && _activeCharacter.animations.TryGetValue(loco, out var a)) ? a.fps : 16.0;
                double fpsFactor = 24.0 / Math.Max(8.0, animFps);
                double baseSpeed = (_roamingPace == RoamingPace.Active) ? (_rng.NextDouble() * 1.8 + 4.2) : (_rng.NextDouble() * 1.2 + 3.2);
                _moveSpeed = baseSpeed * fpsFactor;
            }
            _runFramesRemaining = Math.Max(50, (int)(dist / _moveSpeed) + 30);
        }

        private double GetBladeRunSpeed()
        {
            // Pixels per tick at BladeRunFps (~200-290 px/s Chill, ~290-385 px/s Active)
            return (_roamingPace == RoamingPace.Active) ? (_rng.NextDouble() * 3.0 + 9.0) : (_rng.NextDouble() * 2.5 + 6.5);
        }

        private (double minX, double maxX, double minY, double maxY) GetRoamBounds()
        {
            var screens = GetConnectedScreens();
            var petCenter = new Point(Left + Width / 2, Top + Height / 2);
            var screen = screens.FirstOrDefault(s => s.Contains(petCenter));
            if (screen == default) screen = screens[0];

            double minX = screen.Left + 25;
            double maxX = Math.Max(minX, screen.Right - Width - 25);
            double minY = screen.Top + screen.Height * 0.15;
            double maxY = Math.Max(minY, screen.Bottom - Height - 25);
            return (minX, maxX, minY, maxY);
        }

        // Returns -1 (left) or +1 (right), preferring a direction that has room on screen
        private int PickDirection(double distance, int? preferred = null)
        {
            var b = GetRoamBounds();
            bool canLeft = Left - distance >= b.minX;
            bool canRight = Left + distance <= b.maxX;

            if (preferred == -1 && canLeft) return -1;
            if (preferred == 1 && canRight) return 1;
            if (canLeft && canRight) return _rng.Next(2) == 0 ? -1 : 1;
            if (canLeft) return -1;
            if (canRight) return 1;
            return (Left - b.minX) > (b.maxX - Left) ? -1 : 1;
        }

        private void StartDash(int dir, double distance)
        {
            var b = GetRoamBounds();
            _currentPosX = Left;
            _currentPosY = Top;
            _targetX = Math.Clamp(Left + dir * distance, b.minX, b.maxX);
            _targetY = Math.Clamp(Top + (_rng.NextDouble() * 60 - 30), b.minY, b.maxY);
            _moveSpeed = GetBladeRunSpeed();

            double dx = _targetX - _currentPosX;
            double dy = _targetY - _currentPosY;
            _runFramesRemaining = Math.Max(20, (int)(Math.Sqrt(dx * dx + dy * dy) / _moveSpeed) + 20);

            SetFacing(dir < 0);
            PlayAnimation("run");
        }

        private void StartHop(int dir, double distance, double height)
        {
            if (_activeCharacter == null || !_activeCharacter.animations.TryGetValue("jump", out var jump) || jump.CachedBitmaps.Count == 0)
            {
                return;
            }

            CancelHop();
            var b = GetRoamBounds();
            _hopStartX = Left;
            _hopStartY = Top;
            _hopEndX = Math.Clamp(Left + dir * distance, b.minX, b.maxX);
            _hopHeight = Math.Min(height, Math.Max(0, Top - SystemParameters.VirtualScreenTop));

            int frameCount = jump.frameSequence.Count > 0 ? jump.frameSequence.Count : jump.CachedBitmaps.Count;
            _hopTotalTicks = frameCount * HopFramesPerImage;
            _hopTick = 0;
            _isHopping = true;

            SetFacing(dir < 0);
            PlayAnimation("jump", HopFps, HopFramesPerImage);
        }

        private void UpdateHop()
        {
            _hopTick++;
            double t = Math.Min(1.0, (double)_hopTick / _hopTotalTicks);

            // Crouch briefly, fly along a parabola, then land on the last frames
            double u = Math.Clamp((t - 0.12) / 0.76, 0.0, 1.0);
            _currentPosX = _hopStartX + (_hopEndX - _hopStartX) * u;
            _currentPosY = _hopStartY - _hopHeight * 4 * u * (1 - u);
            Left = _currentPosX;
            Top = _currentPosY;

            if (t >= 1.0) FinishHop();
        }

        private void FinishHop()
        {
            _isHopping = false;
            _currentPosX = _hopEndX;
            _currentPosY = _hopStartY;
            Left = _currentPosX;
            Top = _currentPosY;
        }

        private void CancelHop()
        {
            if (!_isHopping) return;

            // Drop back to the ground line where the jump started
            _isHopping = false;
            _currentPosX = Left;
            _currentPosY = _hopStartY;
            Top = _currentPosY;
        }

        private void StopCombo(bool snapToGround = true)
        {
            _comboQueue.Clear();
            CancelHop();
            CancelStunt(snapToGround);
        }

        private bool TryRunNextComboStep()
        {
            if (_comboQueue.Count == 0) return false;

            if (!_isAutonomous || _isEyeBreakActive || _userIsDragging)
            {
                _comboQueue.Clear();
                return false;
            }

            _comboQueue.Dequeue().Invoke();
            return true;
        }

        private void IdleStep(int frames, bool? faceLeft = null)
        {
            if (faceLeft.HasValue) SetFacing(faceLeft.Value);
            _idleFramesRemaining = frames;
            PlayAnimation("idle");
        }

        // Picks a random (and hopefully funny) move for the Hooded Blade. Multi-step moves are queued
        // and continue automatically when each step finishes.
        private void StartRandomBladeMove()
        {
            _comboQueue.Clear();
            bool active = _roamingPace == RoamingPace.Active;

            var moves = new List<(int weight, Action start)>
            {
                (active ? 3 : 6, () => _idleFramesRemaining = _rng.Next(30, 72)), // Short breather
                (16, MoveDash),
                (5, MoveBigJump),
                (7, MoveBunnyHops),
                (5, MoveZigZag),
                (4, MoveThereAndBack),
                (5, MoveJumpAttack),
                (4, MoveLookAround),
                (3, MoveShowOff),
                (9, () => StartFrontFlip(turns: _rng.Next(100) < 25 ? 2 : 1)),
                (8, () => StartBackflip(turns: _rng.Next(100) < 25 ? 2 : 1)),
                (8, () => StartSkyJump()),
                (7, () => StartScreenLeap()),
                (10, () => StartDance()),
                (4, MoveFlipCombo),
            };

            int roll = _rng.Next(moves.Sum(m => m.weight));
            foreach (var (weight, start) in moves)
            {
                if (roll < weight)
                {
                    start();
                    return;
                }
                roll -= weight;
            }
        }

        private void MoveDash()
        {
            // Quick dash to a new spot, sometimes finishing with a slash
            StartNewRunTarget(forceLongDistance: false);
            PlayAnimation("run");
            if (_rng.Next(100) < 35)
            {
                _comboQueue.Enqueue(() => PlayAnimation(_rng.Next(2) == 0 ? "attack" : "sword-power"));
            }
        }

        private void MoveBigJump()
        {
            double distance = _rng.NextDouble() * 110 + 90;
            StartHop(PickDirection(distance), distance, _rng.NextDouble() * 50 + 80);
        }

        private void MoveFlipCombo()
        {
            // Dash, front flip, then a backflip to show off
            StartDash(PickDirection(200), _rng.NextDouble() * 120 + 120);
            _comboQueue.Enqueue(() => StartFrontFlip());
            _comboQueue.Enqueue(() => StartBackflip());
        }

        private void MoveBunnyHops()
        {
            // 2-4 small jumps in a row
            int hops = _rng.Next(2, 5);
            int dir = PickDirection(hops * 100);
            StartHop(dir, _rng.NextDouble() * 50 + 70, _rng.NextDouble() * 35 + 50);
            for (int i = 1; i < hops; i++)
            {
                _comboQueue.Enqueue(() => StartHop(PickDirection(100, dir), _rng.NextDouble() * 50 + 70, _rng.NextDouble() * 35 + 50));
            }
        }

        private void MoveZigZag()
        {
            // Short dashes back and forth
            int dashes = _rng.Next(3, 5);
            int dir = PickDirection(150);
            StartDash(dir, _rng.NextDouble() * 100 + 80);
            for (int i = 1; i < dashes; i++)
            {
                int stepDir = (i % 2 == 0) ? dir : -dir;
                _comboQueue.Enqueue(() => StartDash(PickDirection(130, stepDir), _rng.NextDouble() * 100 + 80));
            }
        }

        private void MoveThereAndBack()
        {
            // Jump over there... and jump right back
            double distance = _rng.NextDouble() * 80 + 100;
            int dir = PickDirection(distance);
            StartHop(dir, distance, _rng.NextDouble() * 40 + 80);
            _comboQueue.Enqueue(() => IdleStep(_rng.Next(8, 16), faceLeft: dir > 0));
            _comboQueue.Enqueue(() => StartHop(-dir, distance, _rng.NextDouble() * 40 + 80));
        }

        private void MoveJumpAttack()
        {
            // Leap forward, then unleash sword power
            double distance = _rng.NextDouble() * 80 + 90;
            StartHop(PickDirection(distance), distance, _rng.NextDouble() * 40 + 100);
            _comboQueue.Enqueue(() => PlayAnimation(_rng.Next(100) < 60 ? "sword-power" : "attack"));
        }

        private void MoveLookAround()
        {
            // Confused look-around: turn left/right a few times, then dash off
            bool left = _facingLeft;
            int looks = _rng.Next(3, 5);
            for (int i = 0; i < looks; i++)
            {
                left = !left;
                bool faceLeft = left;
                if (i == 0) IdleStep(_rng.Next(8, 16), faceLeft);
                else _comboQueue.Enqueue(() => IdleStep(_rng.Next(8, 16), faceLeft));
            }
            _comboQueue.Enqueue(() => StartDash(PickDirection(200), _rng.NextDouble() * 150 + 150));
        }

        private void MoveShowOff()
        {
            SetFacing(_rng.Next(2) == 0);
            PlayAnimation(_rng.Next(2) == 0 ? "attack" : "sword-power");
        }

        public void JumpToNextScreen()
        {
            var screens = GetConnectedScreens();
            if (screens.Count <= 1) return;

            StopCombo();
            var petCenter = new Point(Left + Width / 2, Top + Height / 2);
            var currentIdx = screens.FindIndex(s => s.Contains(petCenter));
            if (currentIdx < 0) currentIdx = 0;

            int nextIdx = (currentIdx + 1) % screens.Count;
            var nextScreen = screens[nextIdx];

            _currentPosX = nextScreen.Left + (nextScreen.Width - Width) / 2;
            _currentPosY = nextScreen.Bottom - Height - 60;
            Left = _currentPosX;
            Top = _currentPosY;
            _idleFramesRemaining = _rng.Next(150, 300);
            PlayAnimation("idle");
        }

        private void SetFacing(bool faceLeft)
        {
            _facingLeft = faceLeft;
            PetScaleTransform.ScaleX = NaturalFacingLeft ? (_facingLeft ? 1 : -1) : (_facingLeft ? -1 : 1);
        }

        private void RenderCurrentFrame()
        {
            if (_currentAnimation == null || _currentAnimation.CachedBitmaps.Count == 0) return;

            var seq = _currentAnimation.frameSequence;
            int frameIdx = 0;
            if (seq.Count > 0 && _sequenceIndex < seq.Count)
            {
                frameIdx = seq[_sequenceIndex];
            }

            if (frameIdx >= 0 && frameIdx < _currentAnimation.CachedBitmaps.Count)
            {
                PetImage.Source = _currentAnimation.CachedBitmaps[frameIdx];
            }
        }

        private void Window_MouseDown(object sender, MouseButtonEventArgs e)
        {
            Focus();
            Keyboard.Focus(this);

            if (e.ChangedButton == MouseButton.Left)
            {
                StopCombo(snapToGround: false);
                _userIsDragging = true;
                _dragStartPoint = e.GetPosition(this);
                DragMove();
                _userIsDragging = false;
                _currentPosX = Left;
                _currentPosY = Top;
            }
        }

        private void Window_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Left)
            {
                var keys = _characters.Keys.ToList();
                int currentIndex = keys.IndexOf(_activeCharacter?.id ?? "");
                int nextIndex = (currentIndex + 1) % keys.Count;
                SwitchCharacter(keys[nextIndex]);
            }
        }

        private void Window_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            _userIsDragging = false;
            _currentPosX = Left;
            _currentPosY = Top;
            var endPoint = e.GetPosition(this);
            double dist = (endPoint - _dragStartPoint).Length;

            if (dist < 6)
            {
                TriggerPrimaryAction();
            }
        }

        // Dynamic Context Menu & Auto-Discovery
        private void PopulateCharacterMenu()
        {
            if (MenuCharactersRoot == null) return;
            MenuCharactersRoot.Items.Clear();

            foreach (var (charId, character) in _characters)
            {
                string icon = GetCharacterIcon(charId, character.name);
                var item = new MenuItem
                {
                    Header = $"{icon} {character.name}",
                    IsCheckable = true,
                    IsChecked = (_activeCharacter?.id == charId),
                    Tag = charId,
                    FontWeight = (_activeCharacter?.id == charId) ? FontWeights.Bold : FontWeights.Normal
                };

                string cid = charId;
                item.Click += (s, e) => SwitchCharacter(cid);
                MenuCharactersRoot.Items.Add(item);
            }
        }

        private void UpdateCharacterMenuCheckmarks(string activeId)
        {
            if (MenuCharactersRoot == null) return;
            foreach (var obj in MenuCharactersRoot.Items)
            {
                if (obj is MenuItem item && item.Tag is string tag)
                {
                    bool isActive = (tag == activeId);
                    item.IsChecked = isActive;
                    item.FontWeight = isActive ? FontWeights.Bold : FontWeights.Normal;
                }
            }
        }

        private static string GetCharacterIcon(string id, string name)
        {
            string lower = (id + " " + name).ToLowerInvariant();
            if (lower.Contains("blade") || lower.Contains("ninja")) return "🥷";
            if (lower.Contains("robot")) return "🤖";
            if (lower.Contains("mech")) return "🦾";
            if (lower.Contains("lantern") || lower.Contains("samurai")) return "🏮";
            if (lower.Contains("knight") || lower.Contains("moss")) return "🌿";
            if (lower.Contains("mage") || lower.Contains("wizard")) return "🧙";
            if (lower.Contains("dragon")) return "🐉";
            if (lower.Contains("cat") || lower.Contains("dog")) return "🐾";
            return "✨";
        }

        private static string FormatCharacterName(string id)
        {
            var parts = id.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts.Select(p => char.ToUpper(p[0]) + p.Substring(1).ToLower()));
        }

        private static string FormatActionName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Action";
            var parts = name.Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts.Select(p => char.ToUpper(p[0]) + p.Substring(1).ToLower()));
        }

        private static string GetActionIcon(string name)
        {
            string lower = name.ToLowerInvariant();
            if (lower.Contains("fire") || lower.Contains("flame") || lower.Contains("burn")) return "🔥";
            if (lower.Contains("roll") || lower.Contains("dodge")) return "🔄";
            if (lower.Contains("flip")) return "🤸";
            if (lower.Contains("laser") || lower.Contains("beam")) return "🔴";
            if (lower.Contains("slash") || lower.Contains("sword") || lower.Contains("blade")) return "⚡";
            if (lower.Contains("parry") || lower.Contains("block") || lower.Contains("shield")) return "🛡️";
            if (lower.Contains("kick")) return "🥋";
            if (lower.Contains("punch")) return "🥊";
            if (lower.Contains("shoot") || lower.Contains("arrow") || lower.Contains("bow")) return "🏹";
            if (lower.Contains("hurt") || lower.Contains("hit")) return "💥";
            if (lower.Contains("death") || lower.Contains("die")) return "💀";
            if (lower.Contains("sleep") || lower.Contains("shutdown")) return "💤";
            return "✨";
        }

        private void PopulateActionsMenu()
        {
            if (MenuMoreActionsRoot == null || _activeCharacter == null) return;
            MenuMoreActionsRoot.Items.Clear();

            string locomotion = GetLocomotionAnimation();
            var actions = _activeCharacter.animations.Keys
                .Where(k => k != "idle" && k != locomotion && k != _activeCharacter.primaryAction && k != _activeCharacter.secondaryAction)
                .ToList();

            if (actions.Count == 0)
            {
                MenuMoreActionsRoot.Visibility = Visibility.Collapsed;
                return;
            }

            MenuMoreActionsRoot.Visibility = Visibility.Visible;
            foreach (var actName in actions)
            {
                string icon = GetActionIcon(actName);
                string formatted = FormatActionName(actName);
                var item = new MenuItem
                {
                    Header = $"{icon} {formatted}",
                    Tag = actName
                };
                string act = actName;
                item.Click += (s, e) => TriggerManualAction(act);
                MenuMoreActionsRoot.Items.Add(item);
            }
        }

        private void ScanExtractedFramesFolder()
        {
            try
            {
                var candidateDirs = new[]
                {
                    Path.Combine(AppContext.BaseDirectory, "extracted_frames"),
                    Path.Combine(Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory, "extracted_frames"),
                    Path.Combine(_baseDirectory, "extracted_frames"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "extracted_frames"),
                    Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "extracted_frames")
                };

                var validRoots = candidateDirs
                    .Where(d => !string.IsNullOrEmpty(d) && Directory.Exists(d))
                    .Select(Path.GetFullPath)
                    .Distinct(StringComparer.OrdinalIgnoreCase);

                foreach (var framesRoot in validRoots)
                {
                    var ignoredNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "idle", "kick", "punch", "run" };
                    var charDirs = Directory.GetDirectories(framesRoot);

                    foreach (var charDirPath in charDirs)
                    {
                        string charId = Path.GetFileName(charDirPath);
                        if (ignoredNames.Contains(charId)) continue;
                        if (_characters.TryGetValue(charId, out var existingChar) && existingChar.animations.Values.Any(a => a.CachedBitmaps.Count > 0)) continue;

                    var animDirs = Directory.GetDirectories(charDirPath);
                    if (animDirs.Length == 0) continue;

                    var character = new CharacterData
                    {
                        id = charId,
                        name = FormatCharacterName(charId),
                        description = $"Custom companion: {FormatCharacterName(charId)}",
                        facing = "right",
                        themeColor = "#38BDF8"
                    };

                    // Check for optional character.json
                    string metaPath = Path.Combine(charDirPath, "character.json");
                    if (File.Exists(metaPath))
                    {
                        try
                        {
                            var metaDoc = JsonDocument.Parse(File.ReadAllText(metaPath));
                            var root = metaDoc.RootElement;
                            if (root.TryGetProperty("name", out var prop)) character.name = prop.GetString() ?? character.name;
                            if (root.TryGetProperty("description", out prop)) character.description = prop.GetString() ?? character.description;
                            if (root.TryGetProperty("facing", out prop)) character.facing = prop.GetString() ?? character.facing;
                            if (root.TryGetProperty("themeColor", out prop)) character.themeColor = prop.GetString() ?? character.themeColor;
                            if (root.TryGetProperty("eyeHealthHeader", out prop)) character.eyeHealthHeader = prop.GetString() ?? character.eyeHealthHeader;
                            if (root.TryGetProperty("eyeHealthQuote", out prop)) character.eyeHealthQuote = prop.GetString() ?? character.eyeHealthQuote;
                            if (root.TryGetProperty("locomotionAnimation", out prop)) character.locomotionAnimation = prop.GetString() ?? character.locomotionAnimation;
                            if (root.TryGetProperty("primaryAction", out prop)) character.primaryAction = prop.GetString() ?? character.primaryAction;
                            if (root.TryGetProperty("secondaryAction", out prop)) character.secondaryAction = prop.GetString() ?? character.secondaryAction;
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Error reading {metaPath}: {ex.Message}");
                        }
                    }

                    if (string.IsNullOrEmpty(character.eyeHealthHeader))
                    {
                        character.eyeHealthHeader = $"🌟 {character.name}: Eye Care Break";
                    }
                    if (string.IsNullOrEmpty(character.eyeHealthQuote))
                    {
                        character.eyeHealthQuote = $"{character.name} reminds you: 20 minutes of focus have passed! Rest your eyes 20 feet away for 20 seconds. ✨";
                    }

                    foreach (var animDirPath in animDirs)
                    {
                        string animName = Path.GetFileName(animDirPath);
                        var pngFiles = Directory.GetFiles(animDirPath, "*.png").OrderBy(f => f).ToList();
                        if (pngFiles.Count == 0) continue;

                        bool loop = (animName == "idle" || animName == "walk" || animName == "run" || animName == "march" || animName == "fly");
                        var animData = new AnimationData
                        {
                            name = animName,
                            description = $"{character.name} {animName}",
                            fps = (animName == "run" ? 16 : (animName == "walk" || animName == "march" ? 12 : 12)),
                            loop = loop,
                            nextAnimation = loop ? null : "idle",
                            totalFrames = pngFiles.Count,
                            frameSequence = Enumerable.Range(0, pngFiles.Count).ToList(),
                            framesDir = Path.GetRelativePath(_baseDirectory, animDirPath).Replace('\\', '/')
                        };

                        foreach (var file in pngFiles)
                        {
                            var bitmap = new BitmapImage();
                            bitmap.BeginInit();
                            bitmap.UriSource = new Uri(file, UriKind.Absolute);
                            bitmap.CacheOption = BitmapCacheOption.OnLoad;
                            bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
                            bitmap.EndInit();
                            bitmap.Freeze();
                            animData.CachedBitmaps.Add(bitmap);
                        }

                        character.animations[animName] = animData;
                    }

                    if (character.animations.Count > 0)
                    {
                        if (character.animations.ContainsKey("idle")) character.defaultAnimation = "idle";
                        else character.defaultAnimation = character.animations.Keys.First();

                        var animKeys = character.animations.Keys.ToList();
                        string? foundLoco = animKeys.FirstOrDefault(k => k == "run" || k == "walk" || k == "march" || k == "fly" || k == "glide");
                        character.locomotionAnimation = foundLoco ?? character.defaultAnimation;

                        var actionPool = animKeys.Where(k => k != "idle" && k != character.locomotionAnimation).ToList();
                        if (string.IsNullOrEmpty(character.primaryAction) || !character.animations.ContainsKey(character.primaryAction))
                        {
                            character.primaryAction = actionPool.Count > 0 ? actionPool[0] : character.defaultAnimation;
                        }
                        if (string.IsNullOrEmpty(character.secondaryAction) || !character.animations.ContainsKey(character.secondaryAction))
                        {
                            character.secondaryAction = actionPool.Count > 1 ? actionPool[1] : character.primaryAction;
                        }

                        _characters[charId] = character;
                    }
                }
            }
        }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error scanning extracted_frames: {ex.Message}");
            }
        }

        private void MenuPower_Click(object sender, RoutedEventArgs e) => TriggerPrimaryAction();
        private void MenuAttack_Click(object sender, RoutedEventArgs e) => TriggerSecondaryAction();
        private void MenuJump_Click(object sender, RoutedEventArgs e) => TriggerJumpAction();
        private void MenuFrontFlip_Click(object sender, RoutedEventArgs e) => TriggerStunt(() => StartFrontFlip());
        private void MenuBackflip_Click(object sender, RoutedEventArgs e) => TriggerStunt(() => StartBackflip());
        private void MenuSkyJump_Click(object sender, RoutedEventArgs e) => TriggerStunt(() => StartSkyJump());
        private void MenuScreenLeap_Click(object sender, RoutedEventArgs e) => TriggerStunt(() => StartScreenLeap());
        private void MenuDance_Click(object sender, RoutedEventArgs e) => TriggerStunt(() => StartDance());
        private void MenuRun_Click(object sender, RoutedEventArgs e) => TriggerManualAction(GetLocomotionAnimation());
        private void MenuIdle_Click(object sender, RoutedEventArgs e) => TriggerManualAction("idle");

        private void MenuAutonomous_Click(object sender, RoutedEventArgs e)
        {
            _isAutonomous = MenuItemAutonomous.IsChecked;
            if (!_isAutonomous && _currentAnimation?.name == "run")
            {
                PlayAnimation("idle");
            }
        }

        private void MenuPaceCalm_Click(object sender, RoutedEventArgs e) => SetPace(RoamingPace.Chill);
        private void MenuPaceActive_Click(object sender, RoutedEventArgs e) => SetPace(RoamingPace.Active);
        private void MenuPaceStill_Click(object sender, RoutedEventArgs e) => SetPace(RoamingPace.Still);

        private void SetPace(RoamingPace pace)
        {
            _roamingPace = pace;
            MenuItemPaceCalm.IsChecked = (pace == RoamingPace.Chill);
            MenuItemPaceActive.IsChecked = (pace == RoamingPace.Active);
            MenuItemPaceStill.IsChecked = (pace == RoamingPace.Still);

            if (pace == RoamingPace.Still)
            {
                StopCombo();
                if (_currentAnimation?.name == "run") PlayAnimation("idle");
            }
            _idleFramesRemaining = IsBlade ? _rng.Next(30, 60) : ((pace == RoamingPace.Chill) ? 200 : 80);
        }

        private void MenuNextScreen_Click(object sender, RoutedEventArgs e) => JumpToNextScreen();

        private void MenuFps12_Click(object sender, RoutedEventArgs e) => SetFpsPreset(12);
        private void MenuFps24_Click(object sender, RoutedEventArgs e) => SetFpsPreset(24);
        private void MenuFps30_Click(object sender, RoutedEventArgs e) => SetFpsPreset(30);
        private void MenuFps48_Click(object sender, RoutedEventArgs e) => SetFpsPreset(48);

        private void SetFpsPreset(double fps)
        {
            if (_currentAnimation != null)
            {
                _speedMultiplier = fps / 24.0;
                double effectiveFps = _currentAnimation.fps * _speedMultiplier;
                _timer.Interval = TimeSpan.FromMilliseconds(1000.0 / effectiveFps);
            }
        }

        private void MenuScaleSmall_Click(object sender, RoutedEventArgs e) => SetScale(256, 256, MenuItemScaleSmall);
        private void MenuScaleMedium_Click(object sender, RoutedEventArgs e) => SetScale(384, 384, MenuItemScaleMedium);
        private void MenuScaleOriginal_Click(object sender, RoutedEventArgs e) => SetScale(512, 512, MenuItemScaleOriginal);

        private void SetScale(double petW, double petH, System.Windows.Controls.MenuItem selectedItem)
        {
            PetImage.Width = petW;
            PetImage.Height = petH;
            Width = petW + 64;
            Height = petH + 104;

            MenuItemScaleSmall.IsChecked = (selectedItem == MenuItemScaleSmall);
            MenuItemScaleMedium.IsChecked = (selectedItem == MenuItemScaleMedium);
            MenuItemScaleOriginal.IsChecked = (selectedItem == MenuItemScaleOriginal);
        }

        private void MenuTopmost_Click(object sender, RoutedEventArgs e)
        {
            Topmost = MenuItemTopmost.IsChecked;
        }

        private void MenuResetPos_Click(object sender, RoutedEventArgs e)
        {
            StopCombo();
            var screens = GetConnectedScreens();
            var primary = screens[0];

            _currentPosX = primary.Left + (primary.Width - Width) / 2;
            _currentPosY = primary.Top + (primary.Height - Height) / 2;
            Left = _currentPosX;
            Top = _currentPosY;
            _idleFramesRemaining = _rng.Next(150, 300);
            PlayAnimation("idle");
        }

        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
