#nullable disable
using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;
using BotTraversal.Core;
using BotTraversal.CoreV2.Host;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC173i pure rules of the follower movement-quality record. Raid 20261119-200217 ("跑步動畫是 Sprint 但速度只有 Run 甚至
    /// Walk"; "一邊前進一邊前後左右來回瞬移"): the 20 Hz black box holds where the body was, not what the screen showed - no
    /// animator, no camera, no per-frame steps. These rules sort every frame of a moving follower: the gait the game shows
    /// (sprint flag) against the speed the body makes, input that points sideways or flips, frame steps a body cannot walk,
    /// reversals, a grounded body bouncing, a look away from the movement, the animator off or frozen.
    /// </summary>
    internal static class MotionQualityPolicy
    {
        internal const float WindowSeconds = 3f;
        internal const float MovingMetresPerSecond = 0.5f;
        internal const float SprintSlowMetresPerSecond = 4.0f;   // a sprinting body slower than the run ceiling
        internal const float RunMetresPerSecond = 2.2f;          // walk below, run above (no sprint flag)
        internal const float SideInputDegrees = 45f;
        internal const float InputFlipDegrees = 60f;
        internal const float FrameJumpMetres = 0.5f, FrameJumpSpeed = 12f;
        internal const float ReversalDegrees = 120f, ReversalMinSpeed = 1f;
        internal const float BounceVerticalSpeed = 1f;
        internal const float LookOffDegrees = 60f, LookOffMinSpeed = 1.5f;
        internal const float NearBodyMetres = 1f;

        internal static bool Moving(float speed, float inputMagnitude) => speed >= MovingMetresPerSecond || inputMagnitude > 0.1f;

        /// <summary>0 walk, 1 run, 2 sprint (the sprint flag is the gait the animator plays).</summary>
        internal static int Gait(bool sprintFlag, float speed) => sprintFlag ? 2 : speed >= RunMetresPerSecond ? 1 : 0;

        internal static bool SprintSlow(bool sprintFlag, float speed) => sprintFlag && speed < SprintSlowMetresPerSecond;

        /// <summary>Angle of the input from straight ahead (x = right, y = forward), 0 - 180; NaN for no input.</summary>
        internal static float InputAngle(float x, float y)
            => x * x + y * y < 0.01f ? float.NaN : (float)(Math.Abs(Math.Atan2(x, y)) * 180.0 / Math.PI);

        internal static bool SideInput(float inputAngle) => !float.IsNaN(inputAngle) && inputAngle > SideInputDegrees;

        /// <summary>Signed input heading (degrees) for flip detection.</summary>
        internal static float InputHeading(float x, float y) => x * x + y * y < 0.01f ? float.NaN : (float)(Math.Atan2(x, y) * 180.0 / Math.PI);

        internal static bool InputFlip(float previousHeading, float heading)
            => !float.IsNaN(previousHeading) && !float.IsNaN(heading) && DeltaDegrees(previousHeading, heading) > InputFlipDegrees;

        internal static bool FrameJump(float metres, float dt)
            => metres > FrameJumpMetres || dt > 1e-4f && metres / dt > FrameJumpSpeed;

        internal static bool Reversal(float vx0, float vz0, float vx1, float vz1)
        {
            float s0 = (float)Math.Sqrt(vx0 * vx0 + vz0 * vz0), s1 = (float)Math.Sqrt(vx1 * vx1 + vz1 * vz1);
            if (s0 < ReversalMinSpeed || s1 < ReversalMinSpeed) return false;
            return PlanarAngle(vx0, vz0, vx1, vz1) > ReversalDegrees;
        }

        internal static bool Bounce(bool grounded, float verticalSpeed) => grounded && Math.Abs(verticalSpeed) > BounceVerticalSpeed;

        internal static bool LookOff(float lookX, float lookZ, float vx, float vz)
        {
            float s = (float)Math.Sqrt(vx * vx + vz * vz);
            if (s < LookOffMinSpeed || lookX * lookX + lookZ * lookZ < 1e-4f) return false;
            return PlanarAngle(lookX, lookZ, vx, vz) > LookOffDegrees;
        }

        /// <summary>The animator played no time while the body moved (off, throttled or culled).</summary>
        internal static bool Frozen(bool enabled, float normalizedTime, float previousNormalizedTime)
            => !enabled || !float.IsNaN(previousNormalizedTime) && Math.Abs(normalizedTime - previousNormalizedTime) < 1e-6f;

        // RC208: the three RC207 raids called 288 / 509 / 308 windows "animatorFrozen" (55 - 85 % of them), and the verdict, checked
        // first, hid every other sign (factory, Ghost 1621 - 1627 s: turned 479 degrees, read "animatorFrozen"). Off screen the
        // frozen share was 34 - 61 %, on screen 15 - 31 %: EFT throttles the animator of a bot nobody looks at. A window is frozen
        // only for what was seen: at least 0.5 s on screen, frozen for more than a quarter of that time.
        internal const float FrozenMinOnScreenSeconds = 0.5f;
        internal const float FrozenShare = 0.25f;

        /// <summary>RC208: the animator froze on screen (at least 0.5 s seen, frozen for more than 25 % of it).</summary>
        internal static bool FrozenVerdict(float frozenOnScreenSeconds, float onScreenSeconds)
            => onScreenSeconds >= FrozenMinOnScreenSeconds && frozenOnScreenSeconds > FrozenShare * onScreenSeconds;

        internal static float PlanarAngle(float ax, float az, float bx, float bz)
        {
            double la = Math.Sqrt(ax * ax + az * az), lb = Math.Sqrt(bx * bx + bz * bz);
            if (la < 1e-6 || lb < 1e-6) return 0f;
            double c = (ax * bx + az * bz) / (la * lb);
            if (c > 1) c = 1; else if (c < -1) c = -1;
            return (float)(Math.Acos(c) * 180.0 / Math.PI);
        }

        internal static float DeltaDegrees(float a, float b)
        {
            float d = Math.Abs(a - b) % 360f;
            return d > 180f ? 360f - d : d;
        }

        // ---------------- RC173j: teleports, measured bounce, turning round ----------------
        // Raid 20261119-214635: 13 F4 teleports (steps up to 414 m) counted as frame jumps and as distance; "bounce" (71 of 260
        // windows) read EFT's Velocity.y, which is not the body's vertical motion for a bot. And the turn the user saw - a body
        // running round in circles - had no measure at all (DropDown #72: 1116 degrees in 3.7 s; WalkThrough #1000056: 763).
        internal const float TeleportMetres = 2f;          // one frame step this long is a teleport, not a jump
        internal const float BounceFlipSpeed = 0.5f;       // a vertical reversal between speeds at least this fast
        internal const int BounceFlipsPerWindow = 6;
        internal const float TurnMinSpeed = 0.8f;          // headings of a slower body are noise
        internal const float CircleDegrees = 300f;         // turned this far one way: a turn round / a circle

        internal static bool Teleport(float metres) => metres > TeleportMetres;

        /// <summary>RC173j: the measured vertical speed changed sign between two speeds of at least 0.5 m/s on the ground.</summary>
        internal static bool VerticalFlip(bool grounded, float previousVy, float vy)
            => grounded && !float.IsNaN(previousVy) && !float.IsNaN(vy) && Math.Abs(previousVy) >= BounceFlipSpeed && Math.Abs(vy) >= BounceFlipSpeed &&
               Math.Sign(previousVy) != Math.Sign(vy);

        internal static bool Circled(float maxAbsTurnDegrees) => !float.IsNaN(maxAbsTurnDegrees) && maxAbsTurnDegrees >= CircleDegrees;

        /// <summary>
        /// RC173j pure accumulator of how far the movement heading turned one way (signed sum of the heading changes of a
        /// body moving at 0.8 m/s or more). Net: the sum now; MaxAbs: the largest |sum| seen (a full circle reaches 360).
        /// </summary>
        internal sealed class TurnMeter
        {
            private float last = float.NaN;
            internal float Net, MaxAbs;

            internal void Reset() { last = float.NaN; Net = MaxAbs = 0f; }

            /// <summary>
            /// RC173k: a frame of an EFT Vault / Climb action state (ClimbUp, ClimbOver, VaultingLanding, VaultingFallDown):
            /// the animation moves the body a few centimetres back and forth (raid 20261119-230430, Climb #1000060: headings
            /// 153, 45, -45, -112 degrees within 0.6 s of ClimbUp read 546 / 574 degrees "turned" on a straight climb). Those
            /// frames are not counted and the heading before the action is not compared with the one after it.
            /// </summary>
            internal void Gap() { last = float.NaN; }

            /// <summary>RC173k: Add for a locomotion frame, Gap for an action-state frame.</summary>
            internal void Add(float vx, float vz, bool actionState)
            {
                if (actionState) { Gap(); return; }
                Add(vx, vz);
            }

            internal void Add(float vx, float vz)
            {
                if (float.IsNaN(vx) || float.IsNaN(vz) || vx * vx + vz * vz < TurnMinSpeed * TurnMinSpeed) return;
                float h = (float)(Math.Atan2(vx, vz) * 180.0 / Math.PI);
                if (!float.IsNaN(last))
                {
                    float d = h - last;
                    while (d > 180f) d -= 360f;
                    while (d < -180f) d += 360f;
                    Net += d;
                    if (Math.Abs(Net) > MaxAbs) MaxAbs = Math.Abs(Net);
                }
                last = h;
            }
        }

        /// <summary>One window of frames (pure accumulator; the host feeds it every frame a follower moves).</summary>
        internal sealed class Window
        {
            internal float Seconds, Distance, SprintSeconds, RunSeconds, WalkSeconds, SprintSlowSeconds, SideInputSeconds, LookOffSeconds;
            internal float OnScreenSeconds, AnimatorOffSeconds, FrozenSeconds, NearBodySeconds, AnimatorSpeedSum, CameraDistanceSum;
            internal int Frames, InputFlips, FrameJumps, Reversals, BounceFrames, FrozenFrames, OnScreenFrames;
            /// <summary>RC208: frozen frames while the body was on screen (off screen EFT throttles a bot's animator by itself).</summary>
            internal float FrozenOnScreenSeconds;
            internal float MaxStep;
            internal int Teleports;                                   // RC173j: frame steps over 2 m (not distance, not jumps)
            internal readonly TurnMeter Turn = new TurnMeter();       // RC173j: how far the movement turned one way

            internal void AddTeleport() => Teleports++;

            internal void Add(float dt, float step, int gait, bool sprintSlow, bool sideInput, bool flip, bool jump, bool reversal, bool bounce,
                              bool lookOff, bool onScreen, float cameraDistance, bool animatorEnabled, float animatorSpeed, bool frozen, bool nearBody)
            {
                if (!(dt > 0f) || dt > 0.5f) return;
                Frames++; Seconds += dt; Distance += step;
                if (step > MaxStep) MaxStep = step;
                if (gait == 2) SprintSeconds += dt; else if (gait == 1) RunSeconds += dt; else WalkSeconds += dt;
                if (sprintSlow) SprintSlowSeconds += dt;
                if (sideInput) SideInputSeconds += dt;
                if (flip) InputFlips++;
                if (jump) FrameJumps++;
                if (reversal) Reversals++;
                if (bounce) BounceFrames++;
                if (lookOff) LookOffSeconds += dt;
                if (onScreen) { OnScreenSeconds += dt; OnScreenFrames++; CameraDistanceSum += cameraDistance; }
                if (!animatorEnabled) AnimatorOffSeconds += dt; else AnimatorSpeedSum += animatorSpeed * dt;
                if (frozen) { FrozenSeconds += dt; FrozenFrames++; if (onScreen) FrozenOnScreenSeconds += dt; }
                if (nearBody) NearBodySeconds += dt;
            }

            internal bool Full => Seconds >= WindowSeconds;
            internal float Speed => Seconds > 0f ? Distance / Seconds : 0f;

            /// <summary>What the window points at: the first matching sign, or "ok".</summary>
            internal string Verdict()
            {
                if (Seconds <= 0f) return "empty";
                if (MotionQualityPolicy.FrozenVerdict(FrozenOnScreenSeconds, OnScreenSeconds)) return "animatorFrozen";   // RC208: on screen only (was: FrozenSeconds > 25 % of the window)
                if (FrameJumps >= 3) return "frameJumps";
                if (SprintSlowSeconds > 0.3f * Seconds) return SideInputSeconds > 0.3f * Seconds ? "sprintSideways" : NearBodySeconds > 0.3f * Seconds ? "sprintBlocked" : "sprintSlow";
                if (Circled(Turn.MaxAbs) && Distance < 2f * WindowSeconds) return "circling";   // RC173j: round and round, not along
                if (InputFlips >= 4 || Reversals >= 3) return "inputFlips";
                if (BounceFrames >= BounceFlipsPerWindow) return "bounce";   // RC173j: measured vertical reversals (was 5 frames over 1 m/s of Velocity.y)
                if (LookOffSeconds > 0.3f * Seconds) return "lookOff";
                return "ok";
            }

            internal void Clear()
            {
                Seconds = Distance = SprintSeconds = RunSeconds = WalkSeconds = SprintSlowSeconds = SideInputSeconds = LookOffSeconds = 0f;
                OnScreenSeconds = AnimatorOffSeconds = FrozenSeconds = NearBodySeconds = AnimatorSpeedSum = CameraDistanceSum = MaxStep = 0f;
                FrozenOnScreenSeconds = 0f;   // RC208
                Frames = InputFlips = FrameJumps = Reversals = BounceFrames = FrozenFrames = OnScreenFrames = 0;
                Teleports = 0; Turn.Reset();   // RC173j
            }
        }
    }

    /// <summary>
    /// RC173i pure rule: a running PIT follower faces where it runs. A look write that points more than 60 degrees away from
    /// the movement turns a forward run into a side or back run (sideways input: the sprint animation at run speed, the body
    /// sliding left and right). With no enemy, not under fire, no player command, not held by a traversal agent, moving at
    /// 1.5 m/s or more with 2 m or more of path left, such a write is replaced by EFT's own "look where you move".
    /// </summary>
    internal static class RunFacingPolicy
    {
        internal const float MinSpeed = 1.5f, MinPathLeft = 2f, OffDegrees = 60f;

        internal static bool Wanted(bool follower, bool heldByAgent, bool enemy, bool underFire, bool command, float speed, float pathLeft)
            => follower && !heldByAgent && !enemy && !underFire && !command && speed >= MinSpeed && !float.IsNaN(pathLeft) && pathLeft >= MinPathLeft;

        internal static bool OffMovement(float angleDegrees) => !float.IsNaN(angleDegrees) && angleDegrees > OffDegrees;
    }

    /// <summary>
    /// RC173i host of the movement-quality record and of the run-facing state: ticked every frame for the player's
    /// followers (BotTraversalPlugin), it measures per frame (the black box samples at 20 Hz) and writes one
    /// "v2.motion.quality" line per ~3 s of movement. Reads only; the run-facing state it sets is used by LookGuard.
    /// </summary>
    internal static class MotionQuality
    {
        private sealed class State
        {
            internal BotOwner Bot;
            internal Vector3 LastPos; internal float LastAt = -1f; internal float LastSeen;
            internal float Vx, Vz, Heading = float.NaN, AnimTime = float.NaN;
            internal Animator Animator; internal bool AnimatorSearched;
            internal readonly MotionQualityPolicy.Window Window = new MotionQualityPolicy.Window();
            internal int Redirected, OffWrites, Windows;
            internal float WindowStartedAt = -1f;
            internal readonly Agent.VerticalSpeedMeter Vertical = new Agent.VerticalSpeedMeter();   // RC173j
            internal float LastVy = float.NaN;                                                      // RC173j
        }

        private static readonly Dictionary<int, State> States = new Dictionary<int, State>();
        private static readonly Dictionary<int, Vector3> RunFacingNow = new Dictionary<int, Vector3>();
        private static readonly List<int> Stale = new List<int>();
        private static readonly List<Vector3> Bodies = new List<Vector3>();
        internal static int WindowsWritten, Redirects, OffMovementWrites;
        internal static readonly Dictionary<string, int> Verdicts = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, int> OffBy = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Any follower may have its look write turned to the movement now (cheap check for LookGuard).</summary>
        internal static bool AnyRunFacing => RunFacingNow.Count > 0;

        /// <summary>LookGuard: the follower is running with run-facing wanted; its movement direction.</summary>
        internal static bool RunFacing(BotOwner bot, out Vector3 move)
        {
            move = default(Vector3);
            return bot != null && RunFacingNow.TryGetValue(bot.GetInstanceID(), out move);
        }

        /// <summary>LookGuard: an off-movement look write of a running follower (redirected or not) and who wrote it.</summary>
        internal static void NoteOffMovement(BotOwner bot, bool redirected, string source)
        {
            OffMovementWrites++;
            if (redirected) Redirects++;
            if (source != null) { OffBy.TryGetValue(source, out int n); OffBy[source] = n + 1; }
            if (bot != null && States.TryGetValue(bot.GetInstanceID(), out State s)) { s.OffWrites++; if (redirected) s.Redirected++; }
        }

        private static bool ActionState(Player p) { try { return Agent.MotionDriver.IsActionState(p.CurrentStateName); } catch { return false; } }   // RC173k

        internal static void Tick(List<BotOwner> followers, Player leader, float now, float dt)
        {
            RunFacingNow.Clear();
            if (followers == null || followers.Count == 0) { if (States.Count > 0) States.Clear(); return; }
            try
            {
                Camera cam = Camera.main;
                Bodies.Clear();
                if (leader != null) Bodies.Add(leader.Position);
                foreach (BotOwner b in followers) if (b != null && b.GetPlayer != null) Bodies.Add(b.GetPlayer.Position);
                foreach (BotOwner bot in followers)
                {
                    if (bot == null || bot.IsDead || bot.GetPlayer == null) continue;
                    int id = bot.GetInstanceID();
                    if (!States.TryGetValue(id, out State s)) States[id] = s = new State { Bot = bot };
                    s.LastSeen = now;
                    Frame(s, bot, cam, now);
                }
                Stale.Clear();
                foreach (var kv in States) if (now - kv.Value.LastSeen > 5f) Stale.Add(kv.Key);
                foreach (int k in Stale) States.Remove(k);
            }
            catch (Exception e) { WarnOnce(e); }
        }

        private static void Frame(State s, BotOwner bot, Camera cam, float now)
        {
            Player player = bot.GetPlayer;
            Vector3 pos = player.Position;
            if (s.LastAt < 0f) { s.LastPos = pos; s.LastAt = now; return; }
            float dt = now - s.LastAt;
            if (!(dt > 0f)) return;
            Vector3 d = pos - s.LastPos; d.y = 0f;
            float step = d.magnitude;
            // RC173j: a teleport is not movement (F4: up to 414 m in one frame); the vertical speed is measured from the height
            bool teleport = MotionQualityPolicy.Teleport(step);
            if (teleport) { s.Vertical.Reset(); s.LastVy = float.NaN; }
            float vy = s.Vertical.Update(pos.y, now);
            Vector3 v = player.Velocity;
            float speed = new Vector2(v.x, v.z).magnitude;
            Vector2 input = player.InputDirection;
            MovementContext mc = player.MovementContext;
            bool sprint = mc != null && mc.IsSprintEnabled, grounded = mc != null && mc.IsGrounded;

            // run-facing: what LookGuard may do this frame
            bool held = Agent.AgentHost.HoldsBody(bot);
            bool enemy = false, underFire = false, command = false;
            try { enemy = bot.Memory != null && bot.Memory.GoalEnemy != null; underFire = bot.Memory != null && bot.Memory.IsUnderFire; } catch { }
            try { command = PitFollowers.HasCommand(bot.ProfileId); } catch { }
            float pathLeft = float.NaN;
            try { BotMover m = bot.Mover; if (m != null && m.HasPathAndNoComplete) { Vector3 to = m.RealDestPoint - pos; to.y = 0f; pathLeft = to.magnitude; } } catch { }
            if (RunFacingPolicy.Wanted(true, held, enemy, underFire, command, speed, pathLeft)) RunFacingNow[bot.GetInstanceID()] = new Vector3(v.x, 0f, v.z);

            bool moving = MotionQualityPolicy.Moving(speed, input.magnitude) && !held;
            if (moving)
            {
                float inAngle = MotionQualityPolicy.InputAngle(input.x, input.y), heading = MotionQualityPolicy.InputHeading(input.x, input.y);
                bool flip = MotionQualityPolicy.InputFlip(s.Heading, heading);
                bool reversal = MotionQualityPolicy.Reversal(s.Vx, s.Vz, v.x, v.z);
                Vector3 look = player.LookDirection;
                bool onScreen = false; float camDist = 0f;
                if (cam != null)
                {
                    Vector3 vp = cam.WorldToViewportPoint(pos + Vector3.up);
                    onScreen = vp.z > 0f && vp.x >= 0f && vp.x <= 1f && vp.y >= 0f && vp.y <= 1f;
                    camDist = vp.z;
                }
                Animator an = AnimatorOf(s, player);
                bool anEnabled = an != null && an.enabled && an.gameObject.activeInHierarchy;
                float anTime = float.NaN, anSpeed = 0f;
                if (an != null && anEnabled) { try { anTime = an.GetCurrentAnimatorStateInfo(0).normalizedTime; anSpeed = an.speed; } catch { } }
                bool frozen = an != null && MotionQualityPolicy.Frozen(anEnabled, anTime, s.AnimTime);
                bool near = false;
                foreach (Vector3 b in Bodies)
                {
                    Vector3 o = b - pos; if (Mathf.Abs(o.y) > 1.5f) continue; o.y = 0f;
                    float m = o.magnitude;
                    if (m > 0.05f && m < MotionQualityPolicy.NearBodyMetres) { near = true; break; }
                }
                if (s.WindowStartedAt < 0f) s.WindowStartedAt = now;
                if (teleport) s.Window.AddTeleport();
                s.Window.Add(dt, teleport ? 0f : step, MotionQualityPolicy.Gait(sprint, speed), MotionQualityPolicy.SprintSlow(sprint, speed),
                    MotionQualityPolicy.SideInput(inAngle), flip, !teleport && MotionQualityPolicy.FrameJump(step, dt), reversal,
                    MotionQualityPolicy.VerticalFlip(grounded, s.LastVy, vy), MotionQualityPolicy.LookOff(look.x, look.z, v.x, v.z),   // RC173j
                    onScreen, camDist, anEnabled, anSpeed, frozen, near);
                if (!teleport) s.Window.Turn.Add(v.x, v.z, ActionState(player));   // RC173j; RC173k: not the Vault / Climb animation
                s.Heading = heading; s.AnimTime = anTime;
                if (s.Window.Full) Write(s, bot, now, pos);
            }
            else
            {
                s.Heading = float.NaN; s.AnimTime = float.NaN;
                if (s.Window.Seconds >= 1f) Write(s, bot, now, pos); else { s.Window.Clear(); s.WindowStartedAt = -1f; }
            }
            s.Vx = v.x; s.Vz = v.z; s.LastPos = pos; s.LastAt = now;
            if (!float.IsNaN(vy)) s.LastVy = vy;   // RC173j: the last closed window's vertical speed
        }

        /// <summary>The body's animator: the one on the GameObject named "Player" if there is one, else the first found.</summary>
        private static Animator AnimatorOf(State s, Player player)
        {
            if (s.AnimatorSearched) return s.Animator;
            s.AnimatorSearched = true;
            try
            {
                Animator[] all = player.GetComponentsInChildren<Animator>(true);
                foreach (Animator a in all) if (a != null && a.gameObject.name == "Player") { s.Animator = a; break; }
                if (s.Animator == null && all.Length > 0) s.Animator = all[0];
            }
            catch { }
            return s.Animator;
        }

        private static void Write(State s, BotOwner bot, float now, Vector3 pos)
        {
            MotionQualityPolicy.Window w = s.Window;
            string verdict = w.Verdict();
            Verdicts.TryGetValue(verdict, out int n); Verdicts[verdict] = n + 1;
            WindowsWritten++; s.Windows++;
            float sec = Math.Max(w.Seconds, 1e-3f);
            V2Log.Event("v2.motion.quality", bot, new
            {
                verdict, seconds = R(w.Seconds), frames = w.Frames, speed = R(w.Speed), maxStep = R(w.MaxStep),
                sprint = R(w.SprintSeconds), run = R(w.RunSeconds), walk = R(w.WalkSeconds), sprintSlow = R(w.SprintSlowSeconds),
                sideInput = R(w.SideInputSeconds), inputFlips = w.InputFlips, frameJumps = w.FrameJumps, reversals = w.Reversals,
                bounce = w.BounceFrames, lookOff = R(w.LookOffSeconds), nearBody = R(w.NearBodySeconds),
                teleports = w.Teleports, turned = R(w.Turn.MaxAbs), turnNet = R(w.Turn.Net),   // RC173j: bounce = measured vertical reversals
                onScreen = R(w.OnScreenSeconds), cameraDistance = w.OnScreenFrames > 0 ? R(w.CameraDistanceSum / w.OnScreenFrames) : -1,
                animatorOff = R(w.AnimatorOffSeconds), animatorFrozen = R(w.FrozenSeconds), frozenFrames = w.FrozenFrames, animatorFrozenOnScreen = R(w.FrozenOnScreenSeconds),   // RC208
                animatorSpeed = R(w.AnimatorSpeedSum / sec), animator = s.Animator != null,
                runFacing = new { redirected = s.Redirected, offWrites = s.OffWrites },
                logic = global::BotTraversal.CoreV2.Follow.OwnLogic.Of(bot), agent = global::BotTraversal.CoreV2.Agent.AgentHost.StateOf(bot),   // RC173v: who drove the window
                crowd = global::BotTraversal.CoreV2.Crowd.YieldController.IsYielding(bot) ? "yield" : global::BotTraversal.CoreV2.Crowd.YieldController.IsResting(bot) ? "rest" : null,   // RC173w
                at = new[] { R(pos.x), R(pos.y), R(pos.z) }
            });
            s.Redirected = s.OffWrites = 0;
            w.Clear(); s.WindowStartedAt = -1f;
        }

        private static double R(float v) => Math.Round(v, 2);

        private static bool warned;
        private static void WarnOnce(Exception e)
        {
            if (warned) return;
            warned = true;
            V2Log.Warning("[BT][MotionQuality] tick failed (reported once): " + e);
        }

        internal static void ResetRaid()
        {
            States.Clear(); RunFacingNow.Clear();
            WindowsWritten = Redirects = OffMovementWrites = 0;
            Verdicts.Clear(); OffBy.Clear();
        }

        internal static object Summary()
            => new { windows = WindowsWritten, verdicts = new Dictionary<string, int>(Verdicts), runFacing = new { redirects = Redirects, offMovementWrites = OffMovementWrites, by = new Dictionary<string, int>(OffBy) } };
    }
}
