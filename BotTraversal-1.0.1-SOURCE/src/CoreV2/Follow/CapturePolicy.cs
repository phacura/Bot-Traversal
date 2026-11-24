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

        // ---------------- Jump ----------------
        internal const float JumpMinSeconds = 0.08f, JumpMaxSeconds = 2.25f, JumpMinPlanar = 0.65f, JumpMaxPlanar = 5.5f, JumpMaxDy = 1.35f;
        internal const float JumpExtendedMaxPlanar = 8.5f, JumpExtendedMaxDy = 3.25f, JumpDropDy = -0.65f;

        /// <summary>The legacy Jump plausibility: normal, or the extended reach of a jump that lands lower.</summary>
        internal static bool JumpPlausible(float seconds, float planar, float dy)
        {
            if (seconds < JumpMinSeconds || seconds > JumpMaxSeconds || planar < JumpMinPlanar) return false;
            if (planar <= JumpMaxPlanar && Math.Abs(dy) <= JumpMaxDy) return true;
            return dy <= JumpDropDy && planar <= JumpExtendedMaxPlanar && Math.Abs(dy) <= JumpExtendedMaxDy;
        }

        // ---------------- DropDown ----------------
        internal const float DropMinDrop = 0.55f, DropMaxDrop = 3f, DropMinPlanar = 0.1f, DropMaxPlanar = 3.25f, DropMaxSeconds = 2.75f, DropMinAirborneSeconds = 0.16f;

        /// <summary>The body left the ground without a jump or a vault and landed 0.55 - 3 m lower, 0.1 - 3.25 m on, within 2.75 s.</summary>
        internal static bool DropPlausible(float airborneSeconds, float totalSeconds, float planar, float dy)
            => airborneSeconds >= DropMinAirborneSeconds && totalSeconds <= DropMaxSeconds && planar >= DropMinPlanar && planar <= DropMaxPlanar &&
               dy <= -DropMinDrop && dy >= -DropMaxDrop;

        // ---------------- the NavMesh cannot do it ----------------
        internal const float ShortcutRatio = 1.6f, ShortcutExtra = 3f;

        /// <summary>A Jump / DropDown teaches something only where the plain NavMesh does not walk it (incomplete, or a long detour).</summary>
        internal static bool Shortcut(bool plainComplete, float plainLength, float direct)
            => !plainComplete || plainLength >= Math.Max(direct * ShortcutRatio, direct + ShortcutExtra);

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
    }
}
