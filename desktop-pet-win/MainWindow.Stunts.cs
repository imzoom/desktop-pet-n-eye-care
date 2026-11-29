using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace DesktopPet
{
    // Smooth, time-based stunts for the Hooded Blade: flips, sky jumps that leave the screen,
    // leaps between monitors and Michael Jackson style dance moves.
    // Stunts are driven by a fast DispatcherTimer (~60 fps). CompositionTarget.Rendering is not used because it
    // stops firing for this transparent window while it is off-screen (e.g. during a sky jump).
    public partial class MainWindow
    {
        private sealed class Stunt
        {
            public double Duration;
            public Action<double> Update = _ => { };
            public Action? Completed;
        }

        private Stunt? _stunt;
        private readonly Stopwatch _stuntClock = new();
        private DispatcherTimer? _stuntTimer;

        // Safe on-screen spot to drop back to if a stunt is interrupted (e.g. while off-screen)
        private double _groundX, _groundY;

        private bool IsStuntActive => _stunt != null;
        private int FacingSign => _facingLeft ? -1 : 1;

        // Jump sprite frames: 0-3 are tucked (good for flips), 6 is stretched out (good for launch / fall)
        private const int TuckFrame = 2;
        private const int StretchFrame = 6;

        #region Stunt engine

        private void RunStunt(double durationSec, Action<double> update, Action? completed = null)
        {
            _stunt = new Stunt { Duration = Math.Max(0.01, durationSec), Update = update, Completed = completed };
            _stuntClock.Restart();
            if (_stuntTimer == null)
            {
                _stuntTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) };
                _stuntTimer.Tick += OnStuntFrame;
            }
            _stuntTimer.Start();
            update(0);
        }

        private void OnStuntFrame(object? sender, EventArgs e)
        {
            var stunt = _stunt;
            if (stunt == null)
            {
                StopStuntTimer();
                return;
            }

            double t = Math.Min(1.0, _stuntClock.Elapsed.TotalSeconds / stunt.Duration);
            stunt.Update(t);

            if (t >= 1.0 && _stunt == stunt)
            {
                _stunt = null;
                stunt.Completed?.Invoke();
                if (_stunt == null) StopStuntTimer();
            }
        }

        private void StopStuntTimer()
        {
            _stuntTimer?.Stop();
        }

        private bool PrepareStunt()
        {
            if (_activeCharacter == null) return false;

            CancelHop();
            CancelStunt(snapToGround: false);
            ResetPose();
            _currentPosX = Left;
            _currentPosY = Top;
            _groundX = Left;
            _groundY = Top;
            return true;
        }

        private void CancelStunt(bool snapToGround = true)
        {
            if (_stunt == null) return;

            _stunt = null;
            StopStuntTimer();
            ResetPose();

            if (snapToGround)
            {
                // Off-screen (mid sky jump): reappear at the landing spot. Otherwise just drop to the ground line.
                var petRect = new Rect(Left, Top, Width, Height);
                bool visible = GetConnectedScreens().Any(s => s.IntersectsWith(petRect));
                MoveTo(visible ? Left : _groundX, _groundY);
            }
            else
            {
                _currentPosX = Left;
                _currentPosY = Top;
            }

            // Poses stop the frame timer, so always resume a normal animation
            _idleFramesRemaining = (_roamingPace == RoamingPace.Active) ? _rng.Next(15, 35) : _rng.Next(25, 55);
            PlayAnimation("idle");
        }

        // Called when any action (animation, hop or stunt) finishes: run the next combo step or rest
        private void ContinueAfterAction(string next = "idle")
        {
            ResetPose();
            if (TryRunNextComboStep()) return;

            _idleFramesRemaining = (_roamingPace == RoamingPace.Active) ? _rng.Next(15, 35) : _rng.Next(25, 55);
            PlayAnimation(next);
        }

        private void ResetPose()
        {
            PetRotateTransform.Angle = 0;
            PetRotateTransform.CenterX = 0;
            PetRotateTransform.CenterY = 0;
            PetScaleTransform.ScaleY = 1;
            PetScaleTransform.CenterY = 0;
            SetFacing(_facingLeft);
            HideDanceNotes();
        }

        // Freeze on a single sprite frame while a stunt controls the motion
        private void ShowPose(string animName, int frame)
        {
            if (_activeCharacter == null || !_activeCharacter.animations.TryGetValue(animName, out var anim) || anim.CachedBitmaps.Count == 0)
            {
                return;
            }

            _timer.Stop();
            _currentAnimation = anim;
            PetImage.Source = anim.CachedBitmaps[Math.Clamp(frame, 0, anim.CachedBitmaps.Count - 1)];
        }

        private void MoveTo(double x, double y)
        {
            _currentPosX = x;
            _currentPosY = y;
            Left = x;
            Top = y;
        }

        // Squash/stretch anchored at the feet (positive = stretch, negative = squash)
        private void SetSquash(double amount)
        {
            PetScaleTransform.CenterY = PetImage.ActualHeight * 0.36;
            PetScaleTransform.ScaleY = 1 + amount;
        }

        private void SetRotation(double angle, bool aroundFeet = false)
        {
            PetRotateTransform.CenterX = 0;
            PetRotateTransform.CenterY = aroundFeet ? PetImage.ActualHeight * 0.36 : 0;
            PetRotateTransform.Angle = angle;
        }

        private Rect GetCurrentScreenRect()
        {
            var screens = GetConnectedScreens();
            var petCenter = new Point(Left + Width / 2, Top + Height / 2);
            var screen = screens.FirstOrDefault(s => s.Contains(petCenter));
            return screen == default ? screens[0] : screen;
        }

        private Point PickLandingSpot(Rect screen)
        {
            double minX = screen.Left + 25;
            double maxX = Math.Max(minX, screen.Right - Width - 25);
            double minY = screen.Top + screen.Height * 0.15;
            double maxY = Math.Max(minY, screen.Bottom - Height - 25);

            double x = _rng.NextDouble() * (maxX - minX) + minX;
            double y = maxY - _rng.NextDouble() * (maxY - minY) * 0.5; // Lower half of the roaming area
            return new Point(x, y);
        }

        private static double Lerp(double a, double b, double t) => a + (b - a) * t;
        private static double EaseIn(double t) => t * t;
        private static double EaseOut(double t) => 1 - (1 - t) * (1 - t);
        private static double EaseInOut(double t) => t < 0.5 ? 2 * t * t : 1 - Math.Pow(-2 * t + 2, 2) / 2;
        private static double Segment(double t, double start, double end) => Math.Clamp((t - start) / (end - start), 0.0, 1.0);

        #endregion

        #region Flips

        public void StartFrontFlip(int turns = 1, Action? next = null) => StartFlip(front: true, turns, next);
        public void StartBackflip(int turns = 1, Action? next = null) => StartFlip(front: false, turns, next);

        private void StartFlip(bool front, int turns, Action? next)
        {
            if (!PrepareStunt()) return;

            int wantedDir = front ? FacingSign : -FacingSign;
            double distance = front ? _rng.NextDouble() * 100 + 130 : _rng.NextDouble() * 80 + 70;
            int moveDir = PickDirection(distance, wantedDir);
            if (moveDir != wantedDir)
            {
                // Not enough room: turn around so it is still a proper front/back flip
                SetFacing(front ? moveDir < 0 : moveDir > 0);
            }

            var b = GetRoamBounds();
            double startX = Left, startY = Top;
            double endX = Math.Clamp(startX + moveDir * distance, b.minX, b.maxX);
            double height = Math.Min((turns > 1 ? 190 : 130) + _rng.NextDouble() * 40, Math.Max(0, startY - SystemParameters.VirtualScreenTop));
            double spin = 360.0 * turns * moveDir;
            double duration = turns > 1 ? 1.15 : 0.85;

            RunStunt(duration, t =>
            {
                if (t < 0.15)
                {
                    // Crouch before take-off
                    ShowPose("idle", 0);
                    SetSquash(-0.15 * Math.Sin(Math.PI * Segment(t, 0, 0.15)));
                    return;
                }

                if (t < 0.9)
                {
                    double u = Segment(t, 0.15, 0.9);
                    SetSquash(0);
                    ShowPose("jump", (u < 0.12 || u > 0.88) ? StretchFrame : TuckFrame);
                    SetRotation(spin * EaseInOut(u));
                    MoveTo(Lerp(startX, endX, u), startY - height * 4 * u * (1 - u));
                    return;
                }

                // Landing squash
                SetRotation(0);
                MoveTo(endX, startY);
                ShowPose("idle", 0);
                SetSquash(-0.15 * Math.Sin(Math.PI * Segment(t, 0.9, 1.0)));
            },
            () =>
            {
                MoveTo(endX, startY);
                (next ?? (() => ContinueAfterAction()))();
            });
        }

        #endregion

        #region Sky jump (out of the top of the screen and back)

        public void StartSkyJump(bool toOtherScreen = false, Action? next = null)
        {
            if (!PrepareStunt()) return;

            var screens = GetConnectedScreens();
            var current = GetCurrentScreenRect();
            var others = screens.Where(s => s != current).ToList();

            // Sometimes land on the other monitor as a surprise
            Rect target = current;
            if (others.Count > 0 && (toOtherScreen || _rng.Next(100) < 30))
            {
                target = others[_rng.Next(others.Count)];
            }

            var landing = PickLandingSpot(target);
            double startX = Left, startY = Top;
            double exitX = startX + (_rng.NextDouble() * 120 - 60);
            double exitY = current.Top - Height - 80;
            double entryY = target.Top - Height - 80;
            bool flipOnWayUp = _rng.Next(100) < 50;
            bool flipOnWayDown = _rng.Next(100) < 60;
            int spinDir = _rng.Next(2) == 0 ? -1 : 1;

            // 1. Crouch
            RunStunt(0.2, t =>
            {
                ShowPose("idle", 0);
                SetSquash(-0.2 * Math.Sin(Math.PI * 0.5 * t));
            },
            // 2. Rocket up and out of the top of the screen
            () => RunStunt(0.55, t =>
            {
                SetSquash(0.12 * (1 - t));
                ShowPose("jump", flipOnWayUp && t > 0.2 ? TuckFrame : StretchFrame);
                if (flipOnWayUp) SetRotation(360 * spinDir * EaseInOut(Segment(t, 0.2, 1.0)));
                MoveTo(Lerp(startX, exitX, t), Lerp(startY, exitY, Math.Pow(t, 1.6)));
            },
            // 3. Hang out off-screen for a moment, then teleport above the landing spot
            () =>
            {
                ResetPose();
                _groundX = landing.X;
                _groundY = landing.Y;
                MoveTo(landing.X, entryY);
                RunStunt(_rng.NextDouble() * 0.7 + 0.6, _ => { },
                // 4. Fall back in from the top
                () =>
                {
                    SetFacing(landing.X + Width / 2 > target.Left + target.Width / 2); // Face toward the middle of the screen
                    RunStunt(0.65, t =>
                    {
                        ShowPose("jump", flipOnWayDown && t > 0.15 && t < 0.8 ? TuckFrame : StretchFrame);
                        if (flipOnWayDown) SetRotation(-360 * FacingSign * EaseInOut(Segment(t, 0.15, 0.8)));
                        else SetRotation(0);
                        SetSquash(0.1 * t);
                        MoveTo(landing.X, Lerp(entryY, landing.Y, EaseIn(t)));
                    },
                    // 5. Heavy landing
                    () => RunStunt(0.3, t =>
                    {
                        SetRotation(0);
                        MoveTo(landing.X, landing.Y);
                        ShowPose("idle", 0);
                        SetSquash(-0.25 * Math.Sin(Math.PI * t));
                    },
                    () => (next ?? (() => ContinueAfterAction()))()));
                });
            }));
        }

        #endregion

        #region Leap to the other screen

        public void StartScreenLeap(Action? next = null)
        {
            var screens = GetConnectedScreens();
            if (screens.Count <= 1)
            {
                // Only one monitor: do a sky jump instead
                StartSkyJump(next: next);
                return;
            }

            if (!PrepareStunt()) return;

            var current = GetCurrentScreenRect();
            var others = screens.Where(s => s != current).ToList();
            var target = others[_rng.Next(others.Count)];
            var landing = PickLandingSpot(target);

            double startX = Left, startY = Top;
            double distance = Math.Abs(landing.X - startX);
            double height = _rng.NextDouble() * 120 + 260;
            double duration = Math.Clamp(0.9 + distance / 1800.0, 1.0, 1.8);
            int dir = landing.X >= startX ? 1 : -1;
            bool withFlip = _rng.Next(100) < 60;

            SetFacing(dir < 0);
            _groundX = landing.X;
            _groundY = landing.Y;

            // Crouch, then a huge arc across the monitors
            RunStunt(0.2, t =>
            {
                ShowPose("idle", 0);
                SetSquash(-0.18 * Math.Sin(Math.PI * 0.5 * t));
            },
            () => RunStunt(duration, t =>
            {
                SetSquash(t < 0.15 ? 0.1 : 0);
                bool tucked = withFlip && t > 0.3 && t < 0.75;
                ShowPose("jump", tucked ? TuckFrame : StretchFrame);
                SetRotation(withFlip ? 360 * dir * EaseInOut(Segment(t, 0.3, 0.75)) : 0);
                MoveTo(Lerp(startX, landing.X, t), Lerp(startY, landing.Y, t) - height * 4 * t * (1 - t));
            },
            () => RunStunt(0.3, t =>
            {
                SetRotation(0);
                MoveTo(landing.X, landing.Y);
                ShowPose("idle", 0);
                SetSquash(-0.22 * Math.Sin(Math.PI * t));
            },
            () => (next ?? (() => ContinueAfterAction()))())));
        }

        #endregion

        #region Michael Jackson style dance moves

        public void StartDance(Action? next = null)
        {
            if (!PrepareStunt()) return;

            Action done = next ?? (() => ContinueAfterAction());
            switch (_rng.Next(3))
            {
                case 0:
                    // Moonwalk -> spin -> "Hee-hee!" toe stand
                    Moonwalk(() => Spin(() => ToeStand(done)));
                    break;
                case 1:
                    // Groove -> anti-gravity lean -> spin
                    Groove(() => AntiGravityLean(() => Spin(() => ToeStand(done))));
                    break;
                default:
                    // Anti-gravity lean -> moonwalk -> spin
                    AntiGravityLean(() => Moonwalk(() => Spin(() => ToeStand(done))));
                    break;
            }
        }

        // Glide backwards while the feet keep "walking" forward
        private void Moonwalk(Action next)
        {
            double distance = _rng.NextDouble() * 120 + 200;
            int moveDir = PickDirection(distance, -FacingSign);
            SetFacing(moveDir > 0); // Face away from the direction of travel

            var b = GetRoamBounds();
            double startX = Left, startY = Top;
            double endX = Math.Clamp(startX + moveDir * distance, b.minX, b.maxX);
            double duration = _rng.NextDouble() * 0.8 + 2.4;

            PlayAnimation("run", 11);
            ShowDanceNotes("♪ ♫ ♪");
            RunStunt(duration, t =>
            {
                MoveTo(Lerp(startX, endX, t), startY - 3 * Math.Abs(Math.Sin(t * Math.PI * 8)));
                AnimateDanceNotes(t * duration);
            },
            () =>
            {
                MoveTo(endX, startY);
                ResetPose();
                next();
            });
        }

        // Fast 3D-looking spin on the spot
        private void Spin(Action next)
        {
            int turns = _rng.Next(2, 4);
            bool startFacingLeft = _facingLeft;
            bool visualFacingLeft = NaturalFacingLeft ? !startFacingLeft : startFacingLeft;
            ShowPose("idle", 0);
            ShowDanceNotes("♫");

            RunStunt(0.35 * turns, t =>
            {
                double angle = 2 * Math.PI * turns * EaseOut(t);
                double scaleX = Math.Cos(angle) * (visualFacingLeft ? -1 : 1);
                if (Math.Abs(scaleX) < 0.08) scaleX = scaleX < 0 ? -0.08 : 0.08; // Never fully disappear
                PetScaleTransform.ScaleX = scaleX;
                AnimateDanceNotes(t);
            },
            () =>
            {
                _facingLeft = startFacingLeft;
                ResetPose();
                next();
            });
        }

        // Rise up on the toes and shout
        private void ToeStand(Action next)
        {
            double startY = Top;
            ShowPose("idle", 0);
            ShowDanceNotes("Hee-hee! ♪");

            RunStunt(1.1, t =>
            {
                double lift = Math.Sin(Math.PI * Segment(t, 0, 1));
                SetSquash(0.08 * lift);
                MoveTo(Left, startY - 10 * lift);
                AnimateDanceNotes(t);
            },
            () =>
            {
                MoveTo(Left, startY);
                ResetPose();
                next();
            });
        }

        // The famous "Smooth Criminal" lean: tilt forward from the feet, hold, and come back up
        private void AntiGravityLean(Action next)
        {
            double maxAngle = (_rng.NextDouble() * 10 + 35) * FacingSign;
            ShowPose("idle", 0);
            ShowDanceNotes("♪");

            RunStunt(2.0, t =>
            {
                double lean = t < 0.3 ? EaseOut(Segment(t, 0, 0.3))
                            : t < 0.7 ? 1
                            : 1 - EaseInOut(Segment(t, 0.7, 1.0));
                SetRotation(maxAngle * lean, aroundFeet: true);
                AnimateDanceNotes(t * 2);
            },
            () =>
            {
                ResetPose();
                next();
            });
        }

        // Side-to-side groove: bounce on the beat and switch direction every two beats
        private void Groove(Action next)
        {
            double startY = Top;
            const int beats = 8;
            const double duration = 2.6;
            PlayAnimation("idle", 34);
            ShowDanceNotes("♪ ♫ ♪");

            RunStunt(duration, t =>
            {
                double beat = t * beats;
                int beatIndex = Math.Min(beats - 1, (int)beat);
                SetFacing(beatIndex / 2 % 2 == 1);
                double bounce = Math.Abs(Math.Sin(Math.PI * beat));
                MoveTo(Left, startY - 14 * bounce);
                SetRotation(8 * Math.Sin(Math.PI * beat), aroundFeet: true);
                AnimateDanceNotes(t * duration);
            },
            () =>
            {
                MoveTo(Left, startY);
                ResetPose();
                next();
            });
        }

        private void ShowDanceNotes(string text)
        {
            DanceNotes.Text = text;
            DanceNotes.Opacity = 1;
        }

        private void AnimateDanceNotes(double phase)
        {
            DanceNotesTranslate.X = 10 * Math.Sin(phase * Math.PI * 2);
            DanceNotesTranslate.Y = -6 * Math.Abs(Math.Sin(phase * Math.PI * 3));
        }

        private void HideDanceNotes()
        {
            DanceNotes.Opacity = 0;
            DanceNotesTranslate.X = 0;
            DanceNotesTranslate.Y = 0;
        }

        #endregion
    }
}
