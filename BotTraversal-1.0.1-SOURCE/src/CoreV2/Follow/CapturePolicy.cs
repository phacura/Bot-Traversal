#nullable disable
using System;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>F12 "13": who records the player's footprint and demonstrations (RC185, retirement items 12 / 13 B).</summary>
    internal enum CaptureSource { CoreV2, Legacy }

    /// <summary>
    /// RC185 (retirement plan, items 12 "capture" and 13 B): the rules of Core v2's own recording of the player - the
    /// footprint (breadcrumbs) and each demonstration (Vault / Climb / Jump / DropDown / WalkThrough). The numbers are the
    /// legacy learner's (FollowerTraversalTestRuntime: BreadcrumbMinDistance, PlayerNaturalDropDown*, PlayerJumpCandidate*,
    /// WalkThroughCandidate*, WalkThroughEpisode*, TraversalSettledCapture*), so a demonstration is the same crossing in either
    /// core. Pure, offline-tested; no map, place or object names.
    /// RC188: what the player finished is learned. The legacy size windows (a Drop of 0.55 - 3.5 m and 0.1 - 3.25 m on, a
    /// Jump of 0.65 - 5.5 m / 8.5 m on) are gone; a demonstration is refused only when it failed (it never landed, timed out,
    /// a teleport, the time in the air cannot explain the landing), when it was not needed (the plain NavMesh walks it, the
    /// learning audit's verdicts) or when nothing moved (a landing in place, a walk of a few centimetres).
    /// </summary>
    internal static class CapturePolicy
    {
        // ---------------- the footprint ----------------
        internal const float CheckSeconds = 0.1f, MinDistance = 0.5f, MaxIntervalSeconds = 0.5f, TurnDegrees = 25f;
        internal const int Capacity = 256;
        internal const float KeepSeconds = 60f, NavMeshRadius = 0.5f;

        /// <summary>A new breadcrumb: forced (a state change), the first one, a posture change, 0.5 m on, 0.5 s on, or a 25 degree turn.</summary>
        internal static bool Record(bool force, bool haveLast, bool postureBoundary, float metres, float seconds, float turnDegrees)
            => force || !haveLast || postureBoundary || metres >= MinDistance || seconds >= MaxIntervalSeconds || turnDegrees >= TurnDegrees;

        /// <summary>The oldest breadcrumb goes when there are more than 256 or it is older than 60 s (the newest stays).</summary>
        internal static bool Prune(int count, float ageSeconds) => count > 1 && (count > Capacity || ageSeconds > KeepSeconds);

        // ---------------- states ----------------
        /// <summary>EFT's Vault / Climb states (EPlayerState names): ClimbOver, ClimbUp, VaultingFallDown, VaultingLanding.</summary>
        internal static bool VaultState(string state) => state == "ClimbOver" || state == "ClimbUp" || state == "VaultingFallDown" || state == "VaultingLanding";

        /// <summary>The state that starts a Vault / Climb demonstration, and its kind (null: none).</summary>
        internal static string VaultKindOf(string state) => state == "ClimbUp" ? "Climb" : state == "ClimbOver" ? "Vault" : null;

        internal static bool JumpState(string state) => state == "Jump";

        /// <summary>A traversal state (the legacy IsTraversalStateName): no WalkThrough is read across it.</summary>
        internal static bool TraversalState(string state) =>
            !string.IsNullOrEmpty(state) && (state.IndexOf("Jump", StringComparison.OrdinalIgnoreCase) >= 0 || state.IndexOf("Vault", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                             state.IndexOf("Climb", StringComparison.OrdinalIgnoreCase) >= 0 || state.IndexOf("Fall", StringComparison.OrdinalIgnoreCase) >= 0);

        internal static bool Locomotion(string state) => state == "Run" || state == "Idle" || state == "Walk";

        /// <summary>The gait of a demonstration's approach (the legacy CapturePlayerTraversalMotion: 4.25 / 1.55 m/s).</summary>
        internal const float SprintSpeed = 4.25f, RunSpeed = 1.55f, ApproachMinSpeed = 0.15f, ApproachWindowSeconds = 0.6f;

        internal static string ModeOf(float speed, bool sprinting) => sprinting || speed >= SprintSpeed ? "Sprint" : speed >= RunSpeed ? "Run" : "Walk";

        /// <summary>WalkThrough suppression after an explicit traversal (2.5 s) and after a drop (1 s).</summary>
        internal const float SuppressAfterTraversalSeconds = 2.5f, SuppressAfterDropSeconds = 1f;

        /// <summary>A frame step this long is a teleport: every open demonstration is dropped.</summary>
        internal const float TeleportMetres = 6f;

        // ---------------- Vault / Climb ----------------
        internal const float VaultMaxSeconds = 6f, VaultMinMetres = 0.3f;

        /// <summary>A Vault / Climb demonstration moved the body (planar or up / down) and ended in time.</summary>
        internal static bool VaultPlausible(float seconds, float planar, float dy)
            => seconds > 0f && seconds <= VaultMaxSeconds && (planar >= VaultMinMetres || Math.Abs(dy) >= VaultMinMetres);

        // ---------------- RC188: the time in the air explains the landing ----------------
        // Raid 20261124-211634 asked: "learn what the player demonstrated, avoid only failed or needless demonstrations". The
        // size windows refused real crossings (RC187: the 3.02 - 3.2 m drop beside the bridge; a sprint off a ledge carries a
        // body more than 3.25 m), and any new window would refuse the next one. What is left is physics: in t seconds in the
        // air a body travels at most 8 m/s across (a sprint, with 1 m to spare) and falls at most 1.25 x g t^2 / 2 (+ 1 m); a
        // landing further than that is a teleport or a glitch, never a crossing.
        internal const float AirMaxSpeed = 8f, AirSlackMetres = 1f, Gravity = 9.81f, FallSlack = 1.25f;

        /// <summary>The furthest a body falls in this many seconds in the air (with the slack).</summary>
        internal static float MaxFall(float seconds) => FallSlack * 0.5f * Gravity * seconds * seconds + AirSlackMetres;

        /// <summary>The furthest a body travels across in this many seconds in the air (with the slack).</summary>
        internal static float MaxAirPlanar(float seconds) => AirMaxSpeed * seconds + AirSlackMetres;

        /// <summary>A landing this far across and this far down is reachable in this many seconds in the air.</summary>
        internal static bool AirReach(float seconds, float planar, float dy)
            => Finite(seconds) && Finite(planar) && Finite(dy) && seconds >= 0f && planar <= MaxAirPlanar(seconds) && -dy <= MaxFall(seconds);

        private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);

        // ---------------- Jump ----------------
        // RC188: JumpMaxPlanar 5.5 m and the extended 8.5 m / 3.25 m are gone (AirReach). A jump still rises at most 1.35 m (a
        // body cannot jump higher; a higher landing is a climb the animator took over) and must go 0.65 m across (a jump in
        // place teaches nothing).
        internal const float JumpMinSeconds = 0.08f, JumpMaxSeconds = 2.25f, JumpMinPlanar = 0.65f, JumpMaxDy = 1.35f;

        /// <summary>A Jump that landed: 0.08 - 2.25 s, 0.65 m across or more, at most 1.35 m up, reachable in that time.</summary>
        internal static bool JumpPlausible(float seconds, float planar, float dy) => JumpRefusal(seconds, planar, dy) == null;

        /// <summary>RC188: why a landed Jump is not a demonstration, or null.</summary>
        internal static string JumpRefusal(float seconds, float planar, float dy)
        {
            if (!Finite(seconds) || seconds < JumpMinSeconds) return "notAJump";
            if (seconds > JumpMaxSeconds) return "timeout";
            if (!Finite(planar) || planar < JumpMinPlanar) return "inPlace";
            if (!Finite(dy) || dy > JumpMaxDy) return "aboveReach";
            return AirReach(seconds, planar, dy) ? null : "unreachable";
        }

        // ---------------- DropDown ----------------
        // RC187 (raid 20261124-181020, the ledge beside the bridge): the 3 m maximum refused the player's 3.02 - 3.2 m drop
        // every time. RC188: no maximum of height or distance (AirReach); Core v2's Drop executor has no height limit of its own.
        internal const float DropMinDrop = 0.55f, DropMinPlanar = 0.1f, DropMaxSeconds = 2.75f, DropMinAirborneSeconds = 0.16f;

        /// <summary>The body left the ground without a jump or a vault and landed 0.55 m lower or more, 0.1 m on or more, reachable in that time.</summary>
        internal static bool DropPlausible(float airborneSeconds, float totalSeconds, float planar, float dy)
            => DropRefusal(airborneSeconds, totalSeconds, planar, dy) == null;

        /// <summary>
        /// RC188: why a landing is not a drop of its own, or null. "notADrop": rough ground (under 0.16 s in the air, or under
        /// 0.55 m lower - see SmallDrop); "inPlace": a landing where it took off (a teleport's landing); "timeout": over 2.75 s;
        /// "unreachable": further than the time in the air explains.
        /// </summary>
        internal static string DropRefusal(float airborneSeconds, float totalSeconds, float planar, float dy)
        {
            if (!Finite(airborneSeconds) || !Finite(planar) || !Finite(dy)) return "notADrop";
            if (totalSeconds > DropMaxSeconds) return "timeout";
            if (airborneSeconds < DropMinAirborneSeconds || dy > -DropMinDrop) return "notADrop";
            if (planar < DropMinPlanar) return "inPlace";
            return AirReach(airborneSeconds, planar, dy) ? null : "unreachable";
        }

        // RC188: a drop under 0.55 m that is not a crossing of a known drop link (KnownDropCandidate) is a drop of its own
        // where the plain NavMesh does not walk it (Shortcut): the body was in the air 0.16 s or more and came down 0.15 m or
        // more (the Drop executor's own least descent, DropPolicy.MinDescentMetres 0.14).
        internal const float SmallDropMinDrop = 0.15f;

        /// <summary>RC188: the legacy learner's highest drop (3 m) - a drop above it is counted as one the legacy windows refused.</summary>
        internal const float LegacyDropMaxDrop = 3f;

        /// <summary>RC188: a short drop of its own (0.15 - 0.55 m lower, 0.16 s in the air, 0.1 m on, reachable in that time).</summary>
        internal static bool SmallDrop(float airborneSeconds, float totalSeconds, float planar, float dy)
            => Finite(airborneSeconds) && Finite(planar) && Finite(dy) && totalSeconds <= DropMaxSeconds && airborneSeconds >= DropMinAirborneSeconds &&
               dy <= -SmallDropMinDrop && dy > -DropMinDrop && planar >= DropMinPlanar && AirReach(airborneSeconds, planar, dy);

        // ---------------- the NavMesh cannot do it ----------------
        internal const float ShortcutRatio = 1.6f, ShortcutExtra = 3f;

        /// <summary>A Jump / DropDown teaches something only where the plain NavMesh does not walk it (incomplete, or a long detour).</summary>
        internal static bool Shortcut(bool plainComplete, float plainLength, float direct)
            => !plainComplete || plainLength >= Math.Max(direct * ShortcutRatio, direct + ShortcutExtra);

        /// <summary>
        /// RC206: a link-shaped pair of breadcrumbs the plain NavMesh walks short (complete, not a shortcut) is not a crossing
        /// of the known link (raid 20261129-170302: a 1 m step on the rugged walk's far side matched it).
        /// </summary>
        internal static bool KnownWalkedShort(bool complete, float length, float direct) => complete && !Shortcut(complete, length, direct);

        // ---------------- WalkThrough ----------------
        internal const float WalkMinStep = 0.35f, WalkMaxStep = 1.75f, WalkMaxStepDy = 0.85f;
        internal const float WalkMaxGapSeconds = 0.7f, WalkMaxTurnDegrees = 68f, WalkMaxDirect = 24f, WalkCloseSeconds = 0.36f, WalkMinDirect = 0.85f;
        internal const float WalkDetourRatio = 2f, WalkDetourExtra = 3.5f, WalkBypassExtra = 1.25f;

        /// <summary>A breadcrumb step that may be a WalkThrough step (the legacy candidate window).</summary>
        internal static bool WalkStep(float direct, float dy) => direct >= WalkMinStep && direct <= WalkMaxStep && Math.Abs(dy) <= WalkMaxStepDy;

        /// <summary>
        /// The step is a passage the NavMesh cannot represent: a crouch step, or no plain path between the two breadcrumbs, or
        /// a detour of 2x and 3.5 m more - unless a cheap local way round exists (the legacy cheap-bypass suppression).
        /// </summary>
        internal static bool WalkCandidate(bool crouchStep, bool plainComplete, float plainLength, float direct, bool cheapBypass)
        {
            if (crouchStep) return true;
            if (cheapBypass) return false;
            return !plainComplete || plainLength >= Math.Max(direct * WalkDetourRatio, direct + WalkDetourExtra);
        }

        /// <summary>A cheap local way round: both ends near the NavMesh and a plain path at most 1.25 m longer than the step.</summary>
        internal static bool CheapBypass(bool complete, float length, float direct, float snaps) => complete && length <= direct + WalkBypassExtra + snaps;

        /// <summary>The open WalkThrough takes the next step: same pose, contiguous, soon enough, not too far, not turning back.</summary>
        internal static bool WalkExtends(bool samePose, bool contiguous, float gapSeconds, float directFromStart, float turnDegrees)
            => samePose && contiguous && gapSeconds <= WalkMaxGapSeconds && directFromStart <= WalkMaxDirect && (float.IsNaN(turnDegrees) || turnDegrees <= WalkMaxTurnDegrees);

        /// <summary>A WalkThrough worth a demonstration: a crouch passage, or at least 0.85 m from its start.</summary>
        internal static bool WalkKept(bool crouch, float direct) => crouch || direct >= WalkMinDirect;

        /// <summary>
        /// RC188: a shorter walk (0.35 m or more, one breadcrumb step) is kept when the plain NavMesh does not walk its own ends
        /// (WalkCandidate on the run's start and end, no cheap way round) - a needed step is learned however short it is.
        /// </summary>
        internal static bool WalkKept(bool crouch, float direct, bool needed) => WalkKept(crouch, direct) || needed && direct >= WalkMinStep;

        // ---------------- crouch passages (FollowerCapabilityPosturePolicy) ----------------
        internal static bool CrouchStep(float fromPose, float toPose, string fromState, string toState, float metres, float dy, float seconds)
            => Agent.PosturePolicy.Crouched(fromPose) && Agent.PosturePolicy.Crouched(toPose) && Locomotion(fromState) && Locomotion(toState) &&
               !float.IsNaN(metres) && metres >= 0.15f && metres <= WalkMaxStep && dy >= 0f && dy <= WalkMaxStepDy && seconds > 0f && seconds <= 2f;

        internal static float RequiredPose(float fromPose, float toPose, string fromState, string toState)
            => Agent.PosturePolicy.Crouched(fromPose) && Agent.PosturePolicy.Crouched(toPose) && Locomotion(fromState) && Locomotion(toState)
                ? Math.Min(Agent.PosturePolicy.Normalize(fromPose), Agent.PosturePolicy.Normalize(toPose)) : 1f;

        internal static bool SamePose(float a, float b)
            => Agent.PosturePolicy.Crouched(a) == Agent.PosturePolicy.Crouched(b) &&
               (!Agent.PosturePolicy.Crouched(a) || Math.Abs(Agent.PosturePolicy.Normalize(a) - Agent.PosturePolicy.Normalize(b)) <= 0.1f);

        internal static bool PostureBoundary(float lastPose, float pose) => Agent.PosturePolicy.Crouched(lastPose) != Agent.PosturePolicy.Crouched(pose);

        // ---------------- settled ends ----------------
        internal const float SettleMinSeconds = 0.12f, SettleTimeoutSeconds = 1.5f, SettleMaxMetres = 3.25f, SettleNavRadius = 1.05f, SettleMaxNavDy = 0.5f;

        /// <summary>A breadcrumb after the landing may settle the exit: grounded, out of the traversal states, near the raw exit, after 0.12 s.</summary>
        internal static bool SettleCandidate(bool grounded, bool traversalState, float sinceSeconds, float metresFromExit)
            => grounded && !traversalState && sinceSeconds >= SettleMinSeconds && metresFromExit <= SettleMaxMetres;

        /// <summary>A NavMesh point is a settled end when it lies under the requested point (at most 0.5 m up or down).</summary>
        internal static bool SettledAnchor(bool sampled, float dy) => sampled && Math.Abs(dy) <= SettleMaxNavDy;

        /// <summary>The settle radius at a start: a Walk passage's ends 0.8 m (the legacy WalkThrough anchors), others 1.05 m.</summary>
        internal const float WalkAnchorRadius = 0.8f;

        /// <summary>A Jump up onto something (0.55 m or more) and a Climb get 2.25 s to settle (the legacy extended egress).</summary>
        internal const float JumpRise = 0.55f, LongSettleSeconds = 2.25f;

        internal static float SettleSecondsFor(string kind, float dy) => kind == "Jump" && dy >= JumpRise || kind == "Climb" ? LongSettleSeconds : SettleTimeoutSeconds;

        // ---------------- holds of Core v2's own demonstrations ----------------
        /// <summary>
        /// "disabled" (as the legacy learner's own Disabled): a DropDown whose top is off the NavMesh (only a leg of a chain), or
        /// a Jump up onto something that never settled on its landing (the legacy "noStableExitOrPlatformEgress"). Null otherwise.
        /// </summary>
        internal static string Disabled(string kind, float dy, bool settledStart, bool settledEnd, bool settleOpen)
        {
            if (kind == "DropDown" && !settledStart) return "disabled";
            if (kind == "Jump" && dy >= JumpRise && !settledEnd && !settleOpen) return "disabled";
            return null;
        }

        /// <summary>The F12 "13" choice for the raid: the legacy learner only while it is there.</summary>
        internal static CaptureSource Choose(CaptureSource setting, bool legacyRegistered)
            => setting == CaptureSource.Legacy && legacyRegistered ? CaptureSource.Legacy : CaptureSource.CoreV2;

        // ---------------- chains (the legacy TraversalChainMaxEpisodeGapSeconds / MaxSpatialGap) ----------------
        internal const float ChainMaxGapSeconds = 2.25f, ChainMaxMetres = 5.5f;

        /// <summary>A demonstration that starts within 2.25 s and 5.5 m of the last one's end continues its chain.</summary>
        internal static bool SameChain(float gapSeconds, float metres) => gapSeconds >= 0f && gapSeconds <= ChainMaxGapSeconds && metres <= ChainMaxMetres;

        // ---------------- the learning audit's holds, by place ----------------
        internal const float HoldNearMetres = 1.25f, HoldMaxDy = 1f;

        internal static bool Near(V3 a, V3 b) => (a - b).PlanarLength <= HoldNearMetres && Math.Abs(a.Y - b.Y) <= HoldMaxDy;

        /// <summary>
        /// A new demonstration at a held record's place (the legacy learner merges it into that record, so the hold reaches
        /// it): both ends near, or - a Walk passage, walked either way - both ends near the other way round.
        /// </summary>
        internal static bool SamePlace(bool eitherWay, V3 start, V3 end, V3 heldStart, V3 heldEnd)
            => Near(start, heldStart) && Near(end, heldEnd) || eitherWay && Near(start, heldEnd) && Near(end, heldStart);

        // ---------------- RC186: crossings of a known Walk link (the legacy "known WalkThrough route facts") ----------------
        // Raid 20261124-163528: the small door was walked 20 times and Core v2 registered none of it - both sides are on the
        // NavMesh and the step through is 0.4 m, so no new walk starts. The legacy learner registered each one as a crossing
        // of the WalkThrough it already knew (forward V3.39 / reverse V3.14); without it the followers had nothing owed there
        // (v2.trail.onMeshDetour: plain path 97 m for a 0.4 m step). Core v2 matches its own published Walk links instead.
        internal const float KnownEntryRadius = 1.55f, KnownExitRadius = 1.85f, KnownFarSlack = 0.45f, KnownMaxLateral = 1.25f;
        internal const float KnownMaxDy = 0.85f, KnownMinSpan = 0.35f, KnownMaxGapSeconds = 0.7f, KnownRefreshSeconds = 1f;

        /// <summary>
        /// The player crossed the link a -> b: the newest breadcrumb is past b (0.45 m beyond it along the link, within the exit
        /// radius and 0.85 m height of b), and a breadcrumb at most 0.7 s older is at a (within the entry radius and 0.85 m
        /// height, still before b along the link); both within 1.25 m of the link's line. The legacy radii: forward 1.55 m at
        /// the entry and 1.85 m at the exit, the other way round for a reverse crossing.
        /// </summary>
        internal static bool KnownCrossing(V3 a, V3 b, V3 entry, V3 current, float entryRadius, float exitRadius)
        {
            float ax = b.X - a.X, az = b.Z - a.Z;
            float span = (float)Math.Sqrt(ax * ax + az * az);
            if (!(span >= KnownMinSpan)) return false;
            float ux = ax / span, uz = az / span;
            if (!(PlanarDist(current, b) <= exitRadius) || !(Math.Abs(current.Y - b.Y) <= KnownMaxDy)) return false;
            Along(a, ux, uz, current, out float cp, out float cl);
            if (!(cp >= span + KnownFarSlack) || !(cl <= KnownMaxLateral)) return false;
            if (!(PlanarDist(entry, a) <= entryRadius) || !(Math.Abs(entry.Y - a.Y) <= KnownMaxDy)) return false;
            Along(a, ux, uz, entry, out float ep, out float el);
            return ep < span && el <= KnownMaxLateral;
        }

        // RC192 (raid 20261125-132612): the first time through the small door the player ran (2.7 m/s) and hopped the
        // threshold - 0.47 s in the air, a hop the drop tracker does not keep (notADrop: the same height both sides). The
        // breadcrumbs in the air are not an entry, and the last one on the ground before the door was 1.11 s before the first
        // one past it: past the 0.7 s window, so no crossing was registered and the followers took the plain NavMesh's 97 m
        // detour. The later crossings were a sprint (0.56 s) and a drop. The time in the air (at most 1 s) does not count
        // against the window: a crossing is 0.7 s on the ground, whatever the gait and however the step through is taken.
        internal const float KnownMaxAirborneSeconds = 1f;

        /// <summary>
        /// The crossing that took <paramref name="seconds"/>, <paramref name="airborneSeconds"/> of them in the air, is within
        /// the window: at most 0.7 s on the ground (the time in the air counts up to 1 s). A shorter crossing, or more of the
        /// same one in the air, is never outside where this one is within.
        /// </summary>
        internal static bool KnownWithinGap(float seconds, float airborneSeconds)
        {
            if (!(seconds >= 0f)) return false;
            float air = airborneSeconds > 0f ? Math.Min(airborneSeconds, Math.Min(seconds, KnownMaxAirborneSeconds)) : 0f;
            return seconds - air <= KnownMaxGapSeconds;
        }

        /// <summary>The links matched: Walk class (WalkThrough), enabled, not a leg chain.</summary>
        internal static bool KnownLink(string kind, bool disabled, bool legChain) => kind == "WalkThrough" && !disabled && !legChain;

        /// <summary>Entry and exit radii by direction (forward: the link's own entry to its exit).</summary>
        internal static float KnownEntryRadiusFor(bool forward) => forward ? KnownEntryRadius : KnownExitRadius;
        internal static float KnownExitRadiusFor(bool forward) => forward ? KnownExitRadius : KnownEntryRadius;

        // ---------------- RC189: a short demonstration at a known Walk link ----------------
        // Raid 20261124-222449: the player stepped through the small door 0.23 m lower. RC188 kept that as a drop of its own
        // (smallDrop) - the followers crossed it on a temporary drop link and a new candidate was created at the door - where
        // the published WalkThrough links of the door (#162, #171) already are that crossing (the legacy learner registered
        // them, legacy #212 / #222). A short demonstration RC188 keeps (a drop of 0.15 - 0.55 m, a walk under 0.85 m) whose
        // ends are those of a published WalkThrough, the same way round, is a crossing of that link; nothing new is learned.
        //
        // RC190 (raid 20261125-103438): on the rugged slope the player ran down the west lane; a hop cut the run and the
        // 0.31 m drop in the middle of the slope (start 1.5 m below the top, end 1.3 m short of the bottom) matched the east
        // lane's published WalkThrough (#159, 3.3 m) the other way round, by the radii of a walk past the exit (1.55 / 1.85 m).
        // Registered at that link's ends, it sent the followers 1.1 m east and on past where the player was; the player's
        // next step began back up the slope - Chris turned 438 degrees, Ghost 381. A short demonstration is a link's crossing
        // only when both its ends are the link's ends: within 0.85 m of each (the legacy rule for a known drop, V417, as RC187's
        // KnownDropPlanar). A piece of a longer link is a demonstration of its own, as before RC189.
        internal const float KnownShortEndRadius = KnownDropPlanar;

        /// <summary>
        /// The demonstration start -> end is the link a -> b: the start within the entry radius (at most 0.85 m, RC190) and
        /// 0.85 m height of a, the end within the exit radius (at most 0.85 m) and 0.85 m height of b, both within 1.25 m of the
        /// link's line and the end further along it than the start (the link's way). Unlike <see cref="KnownCrossing"/> the
        /// end need not be past b: a short demonstration ends where the player landed or stopped walking. RC207 (raid
        /// 20261129-192123, the small door): an end past b along the link within the walk's own exit radius (1.85 m forward,
        /// 1.55 m reverse) is the link's end too - the player hopped the door and landed 1 m on (0.97 m from b). A piece of a
        /// longer link (RC190: a start or an end inside the link) is still not its crossing.
        /// </summary>
        internal static bool KnownShortCrossing(V3 a, V3 b, V3 start, V3 end, float entryRadius, float exitRadius, out float score)
        {
            score = float.MaxValue;
            float pastExitRadius = exitRadius;   // RC207: an end past b keeps the walk's own exit radius
            entryRadius = Math.Min(entryRadius, KnownShortEndRadius);   // RC190: the ends of a short demonstration are the link's
            exitRadius = Math.Min(exitRadius, KnownShortEndRadius);
            float ax = b.X - a.X, az = b.Z - a.Z;
            float span = (float)Math.Sqrt(ax * ax + az * az);
            if (!(span >= KnownMinSpan)) return false;
            float ux = ax / span, uz = az / span;
            float sp = PlanarDist(start, a), ep = PlanarDist(end, b);
            Along(a, ux, uz, start, out float s, out float sl);
            Along(a, ux, uz, end, out float e, out float el);
            // RC207: or the end is past b along the link (a crossing that ran on, KnownCrossing's exit radius), the start still at a
            bool endAt = ep <= exitRadius || (ep <= pastExitRadius && e >= span);
            if (!(sp <= entryRadius) || !endAt || !(Math.Abs(start.Y - a.Y) <= KnownMaxDy) || !(Math.Abs(end.Y - b.Y) <= KnownMaxDy)) return false;
            if (!(sl <= KnownMaxLateral) || !(el <= KnownMaxLateral) || !(e > s)) return false;
            score = sp + ep;
            return true;
        }

        private static void Along(V3 a, float ux, float uz, V3 p, out float along, out float lateral)
        {
            float dx = p.X - a.X, dz = p.Z - a.Z;
            along = dx * ux + dz * uz;
            float lx = dx - ux * along, lz = dz - uz * along;
            lateral = (float)Math.Sqrt(lx * lx + lz * lz);
        }

        internal static float PlanarDist(V3 a, V3 b) { float dx = a.X - b.X, dz = a.Z - b.Z; return (float)Math.Sqrt(dx * dx + dz * dz); }

        // ---------------- RC187: crossings of a known drop link (the legacy "native-proven DropDown portal") ----------------
        // Raid 20261124-181020: the step from the bridge onto the ledge is 0.549 m - just short of the drop minimum - so Core
        // v2 registered nothing; the legacy learner registered it as a crossing of the DropDown it already knew (V417: a drop of
        // 0.08 - 0.55 m whose ends are both within 0.85 m and 1.25 m height of a proven DropDown's, the same way round). Core
        // v2's own link there (#251) is not published (its exit is off the NavMesh) and drops 0.38 m by its own ends, but the
        // bots crossed it 84 times: every imported DropDown counts, by its own drop of 0.08 m or more.
        internal const float KnownDropMinDrop = 0.08f, KnownDropPlanar = 0.85f, KnownDropVertical = 1.25f;

        /// <summary>A landing too short for a drop of its own (0.08 - 0.55 m lower, 0.1 m on, within 2.75 s, reachable in that time).</summary>
        internal static bool KnownDropCandidate(float seconds, float planar, float dy)
            => dy <= -KnownDropMinDrop && dy > -DropMinDrop && planar >= DropMinPlanar && seconds <= DropMaxSeconds && AirReach(seconds, planar, dy);

        /// <summary>The links matched: Drop class (DropDown), enabled, not a leg chain, a drop of its own of 0.08 m or more (RC188: no maximum).</summary>
        internal static bool KnownDropLink(string kind, bool disabled, bool legChain, float linkDrop)
            => kind == "DropDown" && !disabled && !legChain && linkDrop >= KnownDropMinDrop;

        // ---------------- RC188: the largest span a demonstration of Core v2's own can have ----------------
        // PublishPolicy.SpanPlausible keeps corrupt legacy records (chained, hundreds of metres) out; Core v2's own records
        // (the learning store, this raid's demonstrations) are held to what this recorder can keep, so nothing it kept is
        // refused later for its size.
        /// <summary>The furthest a captured Walk passage reaches (a run is split at WalkMaxDirect), with 1 m to spare.</summary>
        internal static float WalkSpanMax => WalkMaxDirect + AirSlackMetres;

        /// <summary>A captured Drop / Jump span: reachable in the longest time in the air the recorder keeps.</summary>
        internal static bool AirSpan(bool jump, float planar, float dy)
        {
            float t = jump ? JumpMaxSeconds : DropMaxSeconds;
            return Finite(planar) && Finite(dy) && planar <= MaxAirPlanar(t) && -dy <= MaxFall(t) && dy <= (jump ? JumpMaxDy + AirSlackMetres : 0.5f);
        }

        /// <summary>Both ends within 0.85 m and 1.25 m height of the link's, the same way round; the score ranks the closest.</summary>
        internal static bool SameDropPortal(V3 start, V3 end, V3 a, V3 b, out float score)
        {
            float sp = PlanarDist(start, a), ep = PlanarDist(end, b), sv = Math.Abs(start.Y - a.Y), ev = Math.Abs(end.Y - b.Y);
            score = sp + ep + 0.25f * (sv + ev);
            return sp <= KnownDropPlanar && ep <= KnownDropPlanar && sv <= KnownDropVertical && ev <= KnownDropVertical;
        }

        // ---------------- bookkeeping ----------------
        internal const float EpisodeKeepSeconds = 120f;
        internal const int EpisodeCapacity = 128, EventsPerRaid = 300;

        // ---------------- parity with the legacy learner (diagnostic, until it is removed) ----------------
        internal const float ParityAfterSeconds = 4f, ParityMetres = 1.5f, ParitySeconds = 5f;

        /// <summary>Walk kinds are one family (WalkThrough / PhysicalCorridor), so are Vault and Climb.</summary>
        internal static string Family(string kind) =>
            kind == "WalkThrough" || kind == "PhysicalCorridor" ? "Walk" : kind == "Vault" || kind == "Climb" ? "VaultClimb" : kind;

        /// <summary>The same demonstration in both recorders: the same family, both ends within 1.5 m, within 5 s.</summary>
        internal static bool SameDemonstration(string kindA, V3 startA, V3 endA, float atA, string kindB, V3 startB, V3 endB, float atB)
            => Family(kindA) == Family(kindB) && Dist(startA, startB) <= ParityMetres && Dist(endA, endB) <= ParityMetres && Math.Abs(atA - atB) <= ParitySeconds;

        internal static float Dist(V3 a, V3 b) { V3 d = a - b; return (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z); }

        /// <summary>
        /// RC186: a legacy PhysicalCorridor is the legacy follower's own backfill of a gap in the footprint (it is registered
        /// for a bot, never for the player), so it is not a demonstration either recorder should have.
        /// </summary>
        internal static bool ParityCounts(string legacyKind) => legacyKind != "PhysicalCorridor";

        /// <summary>
        /// RC186: the legacy learner registers every known WalkThrough the player's steps fit (the plank: five overlapping
        /// records at once); one of Core v2's of the same family within 5 s sharing one end (1.5 m) covers them.
        /// </summary>
        internal static bool Covers(string kindA, V3 startA, V3 endA, float atA, string kindB, V3 startB, V3 endB, float atB)
            => Family(kindA) == Family(kindB) && Math.Abs(atA - atB) <= ParitySeconds && (Dist(startA, startB) <= ParityMetres || Dist(endA, endB) <= ParityMetres);

        // ---------------- RC189: why the legacy learner has one Core v2 has not (the gate for removing it) ----------------
        // Raid 20261124-222449: 12 legacy-only records, none of them a place the followers missed: the legacy record's own
        // link is one Core v2 does not need (the learning audit set it aside, the plain NavMesh walks it, it never proved
        // itself again), one a published link of the same crossing stands for (a duplicate), or Core v2 registered a
        // demonstration of its own there at the same time (a short walk inside the passage, the drops off the ledge). Only
        // one with none of these is a gap - the removal of the legacy core waits for raids with none.
        internal const float ParityNearMetres = 2.5f;

        /// <summary>One of Core v2's own demonstrations within 5 s with an end within 2.5 m of one of the legacy record's ends.</summary>
        internal static bool NearOwn(V3 startA, V3 endA, float atA, V3 startB, V3 endB, float atB)
            => Math.Abs(atA - atB) <= ParitySeconds &&
               (Dist(startA, startB) <= ParityNearMetres || Dist(startA, endB) <= ParityNearMetres || Dist(endA, startB) <= ParityNearMetres || Dist(endA, endB) <= ParityNearMetres);

        /// <summary>
        /// The legacy-only verdict: "notNeeded" (Core v2's link of the record is set aside by the learning audit, already
        /// connected by the NavMesh, or walked by it again), "duplicate" (a published link of the same crossing stands for it),
        /// "nearOwn" (Core v2 registered a demonstration there), else "gap" (also when Core v2 has no link of the record).
        /// </summary>
        internal static string LegacyOnlyVerdict(bool found, string reason, bool nearOwn)
        {
            if (found && (reason == "learningAudit" || reason == "nativeAlreadyConnected" || reason == "navMeshReproof")) return "notNeeded";
            if (found && (reason == "duplicate" || reason == "sameWayPublished")) return "duplicate";
            return nearOwn ? "nearOwn" : "gap";
        }
    }
}
