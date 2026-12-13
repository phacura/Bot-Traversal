#nullable disable
using System;

namespace BotTraversal.CoreV2.Crowd
{
    /// <summary>Lower value = higher right of way. The player never yields.</summary>
    internal enum YieldPriority { Player = 0, Executing = 1, PortalHolder = 2, Moving = 3, Stationary = 4 }

    /// <summary>
    /// RC165 collision yield (PassThrough OFF), pure decision functions (offline-testable).
    ///
    /// Contact: bodies closer than the sum of radii + 0.25 m, a predicted contact within 0.6 s from current
    /// velocities, or the player walking toward a follower within 0.9 m.
    /// Who yields: the body with the lower right of way (higher <see cref="YieldPriority"/> value); ties
    /// are broken by id so two bots never yield to each other at the same time.
    /// Where: to the side of the other body's travel direction (keeping the side it already stands on, or
    /// the world direction it stepped last time within 6 s), the other side, then straight away. A stationary other
    /// body has no travel direction, so "away" is tried first. 0.8-1.5 m (0.5 m under a Hold command).
    /// The host validates every candidate (NavMesh, no drop, no traversal lane, not occupied).
    /// </summary>
    internal static class YieldPolicy
    {
        internal const float ContactMargin = 0.25f;
        internal const float PredictSeconds = 0.6f;
        /// <summary>RC165e: the player is predicted further ahead and noticed earlier (RC165d raid: yields
        /// started at 0.2-0.8 m separation, i.e. already touching).</summary>
        internal const float PlayerPredictSeconds = 1.2f;
        internal const float PlayerApproachMetres = 1.6f;
        internal const float MovingSpeed = 0.3f;
        internal const float CooldownSeconds = 1.5f;
        /// <summary>RC165e: yielding to the player may repeat almost immediately (RC165d: 2 s gaps).</summary>
        internal const float PlayerCooldownSeconds = 0.25f;
        internal const float SideMemorySeconds = 6f;
        internal const float HoldDistance = 0.5f;
        internal const float MinDistance = 0.8f, MaxDistance = 1.5f;

        internal const int SideLeft = 1, SideRight = -1, SideBack = 0;

        /// <summary>
        /// RC171c (raid 20261116-122626: Chris did not yield to the player 12 times, "legacyRecovery"): the legacy terminal
        /// recovery latch (LearningV350TerminalRecoveryEligible) stayed set from 490 s to 991 s while ordinary Follow owned
        /// the movement writer and the bot stood idle near the leader. The latch alone, under Follow, is no recovery at
        /// work; a failure strategy or capability return, a lifecycle recovery mission, a low step or a jump landing still
        /// is, and so is the latch while another writer (Recovery) owns the body.
        /// </summary>
        internal static bool LegacyRecoveryBlocksYield(bool strategyOrReturn, bool lifecycleMission, bool lowStep, bool jumpLanding,
                                                       bool terminalLatched, bool followOwnsWriter)
            => strategyOrReturn || lifecycleMission || lowStep || jumpLanding || (terminalLatched && !followOwnsWriter);

        internal struct Body
        {
            public int Id;
            public float X, Z, VX, VZ, Radius;
            public YieldPriority Priority;
            public bool CanYield;
            public bool IsPlayer;
        }

        internal struct Input
        {
            public Body Self, Other;
            public float Now, LastYieldAt, LastDirAt;
            /// <summary>
            /// RC165b: world direction of the previous step (unit, planar). "Left/right" is relative to the
            /// other body's travel direction, so remembering the side label flipped the step whenever the
            /// other body changed (RC165 raid: 17 flips within 3 s). The world direction does not.
            /// </summary>
            public float LastDirX, LastDirZ;
            public bool HoldCommand;
            public float Distance;
        }

        internal struct Candidate
        {
            public float X, Z;
            public int Side;
        }

        internal struct Decision
        {
            public bool Yield;
            public string Reason;
            public float Distance;
            public Candidate First, Second, Third;
            public int Count;

            public Candidate Get(int i) => i == 0 ? First : i == 1 ? Second : Third;
        }

        // ---------------- RC208: two followers running after the player together ----------------
        // Raid 20261129-202507 (Interchange), 1086.9 - 1096.8 s: the player sprinted away (4 - 5 m/s); Ghost gave way to Knight
        // and Chris four times in 8 s ("contact", both Moving, 1.3 - 1.7 s each, every one starting with a BotMover.Stop). The
        // player was 24 m ahead at the watchdog's first stage and Ghost was teleported at the second (27 m). Two followers that
        // run the same way after a player who moves away part by themselves; stopping one to step aside only drops it behind.

        /// <summary>RC208: the player moves at least this fast (planar m/s) for a chase together (a walking leader, MovingLeaderFollowPolicy).</summary>
        internal const float ChaseLeaderSpeed = 1.0f;
        /// <summary>RC208: the follower is at least this far from the player (planar) - it chases, it is not settling beside him.</summary>
        internal const float ChaseMinLeaderMetres = 3f;
        /// <summary>RC208: both run within 60 degrees of one direction.</summary>
        internal const float ChaseSameWayCos = 0.5f;

        /// <summary>
        /// RC208: a moving follower touching a moving teammate while the player moves away from it (at least 1 m/s, at least 3 m
        /// ahead, his travel not toward the follower) and both running the same way (within 60 degrees, each at least the moving
        /// speed): no yield - the two go on after the player. A teammate that stands, comes the other way, or a player close by
        /// or coming back is unchanged.
        /// </summary>
        internal static bool ChaseTogether(in Body self, in Body other, in Body player)
        {
            if (self.Priority != YieldPriority.Moving || other.IsPlayer || other.Priority != YieldPriority.Moving || !player.IsPlayer) return false;
            float ps = Planar(player.VX, player.VZ), ss = Planar(self.VX, self.VZ), os = Planar(other.VX, other.VZ);
            if (!(ss >= MovingSpeed) || !(os >= MovingSpeed)) return false;
            if (!((self.VX * other.VX + self.VZ * other.VZ) / (ss * os) >= ChaseSameWayCos)) return false;
            float dx = player.X - self.X, dz = player.Z - self.Z, d = Planar(dx, dz);
            if (!(d >= ChaseMinLeaderMetres)) return false;
            // RC209: two followers far behind and both heading for the player catch up together, however slowly he moves
            if (!float.IsNaN(ps) && CatchingUp(self, ss, player, d) && CatchingUp(other, os, player, Planar(player.X - other.X, player.Z - other.Z))) return true;
            if (!(ps >= ChaseLeaderSpeed)) return false;
            return (player.VX * dx + player.VZ * dz) / (ps * d) > 0f;   // the player's travel goes away from the follower
        }

        // RC209 (raid 20261129-214646, Interchange, 615 - 627 s): Ghost and Chris, 12 - 16 m behind a player walking slowly
        // (0.6 - 1.2 m/s, below ChaseLeaderSpeed), gave way to each other four times in 7 s and both were teleported by the
        // watchdog at 626 - 627 s. A follower at least CatchUpLeaderMetres from the player whose travel heads for him (within
        // 60 degrees) is catching up: two of them touching go on together.
        /// <summary>RC209: a follower this far (planar) from the player catches up (ChaseTogether's catch-up branch).</summary>
        internal const float CatchUpLeaderMetres = 8f;

        private static bool CatchingUp(in Body b, float speed, in Body player, float d)
        {
            if (!(d >= CatchUpLeaderMetres) || !(speed > 0f)) return false;
            return (b.VX * (player.X - b.X) + b.VZ * (player.Z - b.Z)) / (speed * d) >= ChaseSameWayCos;
        }

        private static float Planar(float x, float z) => (float)Math.Sqrt(x * x + z * z);

        internal const float LaneHalfWidth = 0.9f, LaneBehindEntry = 2.5f, LanePastExit = 1.0f, LaneVertical = 1.5f, LaneNoAxisRadius = 1.5f;

        /// <summary>
        /// Is point p inside a traversal lane: from 2.5 m behind the entry to 1 m past the exit along the
        /// planar axis (ax, az), 0.9 m either side, within 1.5 m vertically. Without a usable axis the lane
        /// is a 1.5 m circle around the entry.
        /// </summary>
        internal static bool InLane(float px, float py, float pz, float ex, float ey, float ez,
            float xx, float xy, float xz, float ax, float az)
        {
            float am = (float)Math.Sqrt(ax * ax + az * az);
            if (am < 0.1f)
            {
                float dx0 = px - ex, dz0 = pz - ez;
                return dx0 * dx0 + dz0 * dz0 <= LaneNoAxisRadius * LaneNoAxisRadius && Math.Abs(py - ey) <= LaneVertical;
            }
            ax /= am; az /= am;
            float aX = ex - ax * LaneBehindEntry, aY = ey, aZ = ez - az * LaneBehindEntry;
            float bX = xx + ax * LanePastExit, bY = xy, bZ = xz + az * LanePastExit;
            float abx = bX - aX, abz = bZ - aZ;
            float len2 = abx * abx + abz * abz;
            float t = len2 > 1e-4f ? ((px - aX) * abx + (pz - aZ) * abz) / len2 : 0f;
            t = Math.Max(0f, Math.Min(1f, t));
            float cx = aX + abx * t, cy = aY + (bY - aY) * t, cz = aZ + abz * t;
            float dx = px - cx, dz = pz - cz;
            return dx * dx + dz * dz <= LaneHalfWidth * LaneHalfWidth && Math.Abs(py - cy) <= LaneVertical;
        }

        /// <summary>Does <paramref name="self"/> have to give way to <paramref name="other"/>?</summary>
        internal const float AboutToBumpMetres = 1.3f, AboutToBumpClosingSpeed = 0.5f;

        /// <summary>
        /// RC165f: a moving follower is about to run into the player - within 1.3 m and still closing
        /// faster than 0.5 m/s. PIT stops a catching-up follower at its follow distance well before this,
        /// so this does not fire on an ordinary catch-up.
        /// </summary>
        internal static bool AboutToBump(in Body self, in Body player)
        {
            float dx = player.X - self.X, dz = player.Z - self.Z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            if (d > AboutToBumpMetres || d < 1e-3f) return false;
            float closing = ((self.VX - player.VX) * dx + (self.VZ - player.VZ) * dz) / d;
            return closing > AboutToBumpClosingSpeed;
        }

        internal static bool MustGiveWay(in Body self, in Body other)
        {
            if (self.IsPlayer || !self.CanYield) return false;
            if (other.IsPlayer) return true;
            if ((int)self.Priority != (int)other.Priority) return (int)self.Priority > (int)other.Priority;
            return self.Id > other.Id;
        }

        internal static bool Touching(in Body self, in Body other, out string reason)
        {
            reason = null;
            float dx = self.X - other.X, dz = self.Z - other.Z;
            float d = (float)Math.Sqrt(dx * dx + dz * dz);
            float rr = self.Radius + other.Radius;
            if (d < rr + ContactMargin) { reason = "contact"; return true; }
            float ovx = other.VX, ovz = other.VZ;
            float otherSpeed = (float)Math.Sqrt(ovx * ovx + ovz * ovz);
            if (other.IsPlayer && otherSpeed >= MovingSpeed && d < PlayerApproachMetres && (ovx * dx + ovz * dz) > 0f)
            {
                reason = "playerApproach";
                return true;
            }
            float vx = self.VX - other.VX, vz = self.VZ - other.VZ;
            float vv = vx * vx + vz * vz;
            float horizon = other.IsPlayer || self.IsPlayer ? PlayerPredictSeconds : PredictSeconds;
            if (vv > 1e-4f)
            {
                // Closest separation within the prediction horizon (still closing at its end is clamped).
                float t = -(dx * vx + dz * vz) / vv;
                if (t > 0f)
                {
                    if (t > horizon) t = horizon;
                    float cx = dx + vx * t, cz = dz + vz * t;
                    if (cx * cx + cz * cz < rr * rr) { reason = "predicted"; return true; }
                }
            }
            return false;
        }

        internal static Decision Decide(in Input input)
        {
            var decision = new Decision { Yield = false, Reason = "none", Count = 0 };
            Body self = input.Self, other = input.Other;
            if (!self.CanYield) { decision.Reason = "cannotYield"; return decision; }
            if (!MustGiveWay(self, other)) { decision.Reason = "hasRightOfWay"; return decision; }
            if (!Touching(self, other, out string touch)) { decision.Reason = "clear"; return decision; }
            float cooldown = other.IsPlayer ? PlayerCooldownSeconds : CooldownSeconds;
            if (input.Now - input.LastYieldAt < cooldown) { decision.Reason = "cooldown"; return decision; }

            float ax = self.X - other.X, az = self.Z - other.Z;
            float am = (float)Math.Sqrt(ax * ax + az * az);
            if (am > 1e-3f) { ax /= am; az /= am; } else { ax = 1f; az = 0f; }
            float speed = (float)Math.Sqrt(other.VX * other.VX + other.VZ * other.VZ);
            bool otherMoving = speed >= MovingSpeed;
            float mx = otherMoving ? other.VX / speed : -ax;
            float mz = otherMoving ? other.VZ / speed : -az;
            // Left of the other body's travel direction m is (-mz, mx).
            float lx = -mz, lz = mx;
            int standing = ax * lx + az * lz >= 0f ? SideLeft : SideRight;
            bool remember = input.Now - input.LastDirAt < SideMemorySeconds && (input.LastDirX * input.LastDirX + input.LastDirZ * input.LastDirZ) > 0.25f;
            int preferred = remember ? (input.LastDirX * lx + input.LastDirZ * lz >= 0f ? SideLeft : SideRight) : standing;
            Candidate Side(int s) => new Candidate { X = lx * s, Z = lz * s, Side = s };
            var back = new Candidate { X = ax, Z = az, Side = SideBack };
            if (otherMoving)
            {
                decision.First = Side(preferred); decision.Second = Side(-preferred); decision.Third = back;
            }
            else
            {
                decision.First = back; decision.Second = Side(preferred); decision.Third = Side(-preferred);
            }
            decision.Count = 3;
            decision.Yield = true;
            decision.Reason = touch;
            float d = input.Distance;
            if (float.IsNaN(d)) d = 1f;
            decision.Distance = input.HoldCommand ? HoldDistance : Math.Max(MinDistance, Math.Min(MaxDistance, d));
            return decision;
        }

        // ---------------- RC165d: NavMesh spot search ----------------
        // RC165c raid (counter, 341-397 s): four followers and the player in a single-file lane under 1 m
        // wide. The three fixed 1 m spots (left, right, back) were off the NavMesh, blocked or occupied for
        // 56 s. The host now samples rings around the follower (configured distance, then 1.2/1.8/2.5/3.5 m,
        // 16 directions each), keeps spots reachable by a NavMesh path of at most 5 m, and scores them here.

        internal const float SweepAhead = 2.5f, SweepBehind = 0.5f, SweepHalfWidth = 1.0f;
        internal const float SweepAheadPerSpeed = 1.2f, SweepAheadMax = 7f;
        internal const float StationaryClearance = 1.2f, PlayerClearance = 1.5f, AwayMargin = 0.4f;
        /// <summary>RC165e: a yield path keeps at least this far from the threat once past its first 0.3 m.</summary>
        internal const float PathClearance = 0.9f, PathSampleStep = 0.2f, PathIgnoreStart = 0.3f;

        /// <summary>Length of the strip ahead of the threat that a yield spot must stay out of.</summary>
        internal static float SweepAheadFor(float threatSpeed)
            => Math.Max(SweepAhead, Math.Min(SweepAheadMax, 2.0f + SweepAheadPerSpeed * Math.Max(0f, threatSpeed)));
        internal const float SpotOccupiedMetres = 0.75f;
        internal const float MaxPathMetres = 5.0f, MaxDetourFactor = 2.5f;
        internal const float ReversalPenalty = 1.0f;
        internal static readonly float[] OuterRings = { 1.2f, 1.8f, 2.5f, 3.5f };
        internal const int RingDirections = 16;

        /// <summary>
        /// RC171b stairs. A ring point is sampled at the yielding body's own height (0.5 m radius); on a staircase the
        /// steps 1.2 - 3.5 m away lie 0.6 - 2 m lower or higher and every one of them was "offNavMesh" (raid
        /// 20261116-103339: Chris_Redfield on the top step at Customs (606.1, 4.45, -126.2), the player beside him,
        /// 19 s of "groupNoSpot" with 37 - 48 offNavMesh rejections each time, never down the stairs). A point that
        /// misses at the body's height is probed again at these heights (metres from the body).
        /// </summary>
        internal static readonly float[] StairProbeOffsets = { -0.6f, -1.2f, -1.8f, 0.6f, 1.2f, 1.8f };
        /// <summary>The flat-ground height limit of a yield spot (RC165) and the limit on a staircase.</summary>
        internal const float FlatSpotHeight = 1.0f, MaxStairSpotHeight = 2.2f;
        /// <summary>A stair spot's NavMesh path may be at most this times the planar distance, plus the climb and 0.5 m.</summary>
        internal const float StairPathRatio = 1.6f;

        /// <summary>
        /// A spot more than a metre above or below the body is used only when the NavMesh path to it is the flight of
        /// steps itself (about as long as the distance plus the climb), not a walk round to another floor.
        /// </summary>
        internal static bool StairSpotOk(float dy, float planar, float pathLength) => StairSpotOk(dy, planar, pathLength, MaxStairSpotHeight);

        /// <summary>RC267: the same with another height limit (a walk-ahead down or up a long flight, <see cref="FlightLeadHeight"/>).</summary>
        internal static bool StairSpotOk(float dy, float planar, float pathLength, float maxHeight)
        {
            float ady = Math.Abs(dy);
            if (float.IsNaN(ady) || float.IsNaN(planar) || float.IsNaN(pathLength) || float.IsNaN(maxHeight)) return false;
            if (ady <= FlatSpotHeight) return true;
            if (ady > maxHeight) return false;
            return pathLength <= planar * StairPathRatio + ady + 0.5f;
        }

        /// <summary>
        /// RC267 (raid 20261213-174709, a large map: the player walked down a long, steep flight past a follower standing on it; the
        /// flight's foot lay 2.5 m below the follower, every spot along the flight was over the 2.2 m stair limit, so no spot was
        /// found and the player pushed through it for 1.4 s): a walk-ahead on a stair flight may end as far below or above as
        /// the flight goes over its planar distance (1 m a metre, plus 0.6 m), up to 4 m; never less than the stair limit.
        /// </summary>
        internal const float FlightLeadSlope = 1.0f, FlightLeadExtra = 0.6f, FlightLeadMaxHeight = 4.0f;

        internal static float FlightLeadHeight(float planar)
            => float.IsNaN(planar) || float.IsInfinity(planar) || planar <= 0f
                ? MaxStairSpotHeight
                : Math.Max(MaxStairSpotHeight, Math.Min(FlightLeadMaxHeight, planar * FlightLeadSlope + FlightLeadExtra));

        /// <summary>
        /// RC258 (raid 20261212-143125, a large map): an outside staircase whose flights the NavMesh does not join - each
        /// landing is a small island, the flights are tied together only by published walk-through links. A follower on a
        /// landing found no spot 72 times (the whole rest of the raid: once): about 40 ring points off the NavMesh, about 20 in
        /// the lane of a link a teammate was crossing, about 12 on the next flight but "noPath" (the plain NavMesh does not
        /// reach them), and was bumped where it stood. A spot the plain NavMesh cannot reach may now be reached over one
        /// published walk link (the next flight): no trial link, no crouch link, no leg chain, none that failed this raid,
        /// none another follower is crossing or yielding over, short, and a short way in all.
        /// </summary>
        internal const int LinkYieldMaxLinks = 1;
        internal const float LinkYieldMaxLinkPlanar = 3f, LinkYieldMaxPath = 8f;   // RC259: 5 -> 8 m (raid 20261212-155036: 447 ways refused at 5 m)
        /// <summary>
        /// RC259 (raid 20261212-155036): 400 link ways were refused as trial links though the followers had crossed them
        /// all raid. A trial link that bots crossed this many times this raid, none failing, makes a yield way too.
        /// </summary>
        internal const int LinkYieldTrialCrossings = 2;
        /// <summary>Link path queries per yield search (the plain ones are counted apart).</summary>
        internal const int LinkPathCalculationsPerSearch = 4;

        /// <summary>RC258: why a way over a link does not make a yield spot (null: it does).</summary>
        internal static string LinkYieldRefusal(int links, bool published, bool trial, bool walkClass, bool crouch, bool chain,
            bool failedThisRaid, bool busy, float linkPlanar, float pathLength, int crossedThisRaid = 0)
        {
            if (links <= 0) return "linkNone";
            if (links > LinkYieldMaxLinks) return "linkTooMany";
            if (!published) return "linkNotPublished";
            if (trial && !(crossedThisRaid >= LinkYieldTrialCrossings && !failedThisRaid)) return "linkTrial";   // RC259
            if (chain) return "linkChain";
            if (!walkClass) return "linkNotWalk";
            if (crouch) return "linkCrouch";
            if (failedThisRaid) return "linkFailed";
            if (busy) return "linkBusy";
            if (!(linkPlanar <= LinkYieldMaxLinkPlanar)) return "linkLong";
            if (!(pathLength <= LinkYieldMaxPath)) return "linkPathLong";
            return null;
        }

        internal struct SpotInput
        {
            public float SelfX, SelfZ;
            public float ThreatX, ThreatZ;
            /// <summary>Unit travel (or intended travel) direction of the threat; ignored when not moving.</summary>
            public float ThreatDirX, ThreatDirZ;
            public bool ThreatMoving;
            public float ThreatSpeed;
            public bool ThreatIsPlayer;
            public float SpotX, SpotZ;
            /// <summary>NavMesh path length to the spot; pass the straight distance for a pre-check.</summary>
            public float PathLength;
            /// <summary>Distance from the spot to the nearest other body or reserved yield target.</summary>
            public float NearestOther;
            public float LastDirX, LastDirZ;
            public bool HasLastDir;
        }

        /// <summary>
        /// Accept or reject a candidate spot and give it a cost (lower is better).
        ///  - Never inside the strip the threat is about to walk through (2.5 m ahead, 0.5 m behind, 0.8 m
        ///    either side of its travel direction), and never closer than 1.2 m to it.
        ///  - A threat standing still: the spot must be at least 0.4 m farther from it than the follower is.
        ///  - Not within 0.75 m of another body or another follower's reserved spot.
        ///  - NavMesh path at most 5 m and at most 2.5 times the straight distance (plus 1 m).
        /// Cost = path length, plus 1 m when it reverses the follower's previous step direction.
        /// </summary>
        internal static bool ScoreSpot(in SpotInput s, out float cost, out string reject)
        {
            cost = float.MaxValue;
            reject = null;
            float dx = s.SpotX - s.SelfX, dz = s.SpotZ - s.SelfZ;
            float straight = (float)Math.Sqrt(dx * dx + dz * dz);
            if (float.IsNaN(s.PathLength) || s.PathLength > MaxPathMetres) { reject = "pathTooLong"; return false; }
            if (s.PathLength > straight * MaxDetourFactor + 1f) { reject = "detour"; return false; }
            if (s.NearestOther < SpotOccupiedMetres) { reject = "occupied"; return false; }
            float rx = s.SpotX - s.ThreatX, rz = s.SpotZ - s.ThreatZ;
            float toThreat = (float)Math.Sqrt(rx * rx + rz * rz);
            if (toThreat < (s.ThreatIsPlayer ? PlayerClearance : StationaryClearance)) { reject = "tooCloseToThreat"; return false; }
            if (s.ThreatMoving)
            {
                float along = rx * s.ThreatDirX + rz * s.ThreatDirZ;
                float lateral = Math.Abs(rx * s.ThreatDirZ - rz * s.ThreatDirX);
                if (along >= -SweepBehind && along <= SweepAheadFor(s.ThreatSpeed) && lateral < SweepHalfWidth) { reject = "inThreatPath"; return false; }
            }
            else
            {
                float sx = s.SelfX - s.ThreatX, sz = s.SelfZ - s.ThreatZ;
                float selfToThreat = (float)Math.Sqrt(sx * sx + sz * sz);
                if (toThreat < selfToThreat + AwayMargin) { reject = "notAway"; return false; }
            }
            cost = s.PathLength;
            if (s.HasLastDir && straight > 0.05f && (dx * s.LastDirX + dz * s.LastDirZ) / straight < -0.3f) cost += ReversalPenalty;
            return true;
        }

        /// <summary>
        /// RC165e: does a yield path (corner list) stay clear of a body? Samples every 0.2 m after the first
        /// 0.3 m. Clear when it never comes closer than 0.9 m, or - when the follower already starts closer
        /// than that - never closer than it started (it only moves away). RC165d checked only the endpoint,
        /// so a path could run straight through the player.
        /// </summary>
        internal static bool PathKeepsClear(float[] xs, float[] zs, int count, float bodyX, float bodyZ, out float minDistance)
        {
            minDistance = float.MaxValue;
            if (xs == null || zs == null || count < 2) return true;
            float sx = xs[0] - bodyX, sz = zs[0] - bodyZ;
            float start = (float)Math.Sqrt(sx * sx + sz * sz);
            float required = Math.Min(PathClearance, start) - 0.05f;
            float walked = 0f;
            for (int i = 1; i < count; i++)
            {
                float ax = xs[i - 1], az = zs[i - 1], bx = xs[i], bz = zs[i];
                float seg = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Math.Max(1, (int)Math.Ceiling(seg / PathSampleStep));
                for (int k = 1; k <= steps; k++)
                {
                    float f = (float)k / steps;
                    float along = walked + seg * f;
                    if (along < PathIgnoreStart) continue;
                    float px = ax + (bx - ax) * f, pz = az + (bz - az) * f;
                    float d = (float)Math.Sqrt((px - bodyX) * (px - bodyX) + (pz - bodyZ) * (pz - bodyZ));
                    if (d < minDistance) minDistance = d;
                }
                walked += seg;
            }
            return minDistance >= required;
        }

        // ---------------- RC166c: walk ahead in a single-file lane ----------------
        // RC166b raid (counter): the player walking down a lane under 1 m wide toward a follower. Every spot
        // to the side was off the NavMesh and every spot along the lane was inside the player's sweep, so
        // the follower stood still and was bumped. When no ordinary spot exists the follower walks ahead
        // along the lane, away from the player, to a spot beyond the sweep.

        internal const float LeadAheadExtra = 0.8f, LeadAheadStep = 1.5f, LeadAheadMaxPath = 9f, LeadAheadSlack = 0.25f, LeadAheadCost = 6f;

        /// <summary>Distance from the player a walk-ahead spot must reach (just past the player's sweep).</summary>
        internal static float LeadAheadReach(float playerSpeed) => SweepAheadFor(playerSpeed) + LeadAheadExtra;

        /// <summary>
        /// A walk-ahead path never turns back toward the player (each 0.2 m sample stays no more than 0.25 m
        /// closer to the player than the start) and ends at least <paramref name="reach"/> from the player.
        /// </summary>
        // ---------------- RC166e ----------------
        // RC166d raid 299.5 s: a follower 1.5 m in front of the player in a lane under 1 m wide yielded
        // "away" along the lane, which was back past the player: PathKeepsClear only asks a path that
        // starts closer than 0.9 m to never get closer than it started, so it slid past the player's
        // shoulder (0.16 m). A path near the player must also stay on the follower's own side of the player.

        internal const float OwnSideNear = 2.5f, OwnSideMargin = 0.25f;

        /// <summary>
        /// A follower within 2.5 m of the player: every sample of its path (every 0.2 m after the first
        /// 0.3 m) stays at least 0.25 m on the follower's side of the player, measured along the line from
        /// the player to the follower's start. Farther away the ordinary clearance rule is enough.
        /// </summary>
        internal static bool PathStaysOnOwnSide(float[] xs, float[] zs, int count, float playerX, float playerZ)
        {
            if (xs == null || zs == null || count < 2) return true;
            float ux = xs[0] - playerX, uz = zs[0] - playerZ;
            float d = (float)Math.Sqrt(ux * ux + uz * uz);
            if (d > OwnSideNear || d < 1e-3f) return true;
            ux /= d; uz /= d;
            float walked = 0f;
            for (int i = 1; i < count; i++)
            {
                float ax = xs[i - 1], az = zs[i - 1], bx = xs[i], bz = zs[i];
                float seg = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Math.Max(1, (int)Math.Ceiling(seg / PathSampleStep));
                for (int k = 1; k <= steps; k++)
                {
                    float f = (float)k / steps;
                    if (walked + seg * f < PathIgnoreStart) continue;
                    float px = ax + (bx - ax) * f - playerX, pz = az + (bz - az) * f - playerZ;
                    if (px * ux + pz * uz < OwnSideMargin) return false;
                }
                walked += seg;
            }
            return true;
        }

        internal const float BodyAheadTeammate = 0.8f, BodyAheadPlayer = 0.95f, BodyAheadLateral = 0.55f, BodyAheadClearingSpeed = 0.3f;

        /// <summary>
        /// RC166e: is a body standing in the way of a yielding follower's next step? It is in front
        /// (along the walking direction), within 0.8 m (0.95 m for the player), less than 0.55 m to the side,
        /// and not itself moving away along the walking direction at 0.3 m/s or more.
        /// The follower waits instead of walking through it.
        /// </summary>
        internal static bool BodyAhead(float x, float z, float dirX, float dirZ, float bodyX, float bodyZ, float bodyVX, float bodyVZ, bool isPlayer)
        {
            float dm = (float)Math.Sqrt(dirX * dirX + dirZ * dirZ);
            if (dm < 1e-4f) return false;
            dirX /= dm; dirZ /= dm;
            float rx = bodyX - x, rz = bodyZ - z;
            float d = (float)Math.Sqrt(rx * rx + rz * rz);
            if (d >= (isPlayer ? BodyAheadPlayer : BodyAheadTeammate)) return false;
            float along = rx * dirX + rz * dirZ;
            if (along <= 0.05f) return false;
            if (Math.Abs(rx * dirZ - rz * dirX) >= BodyAheadLateral) return false;
            return bodyVX * dirX + bodyVZ * dirZ < BodyAheadClearingSpeed;
        }

        // ---------------- RC166f: rest after a yield ----------------
        // RC166e raid: of 90 completed yields, 22 followers walked back toward a player who stood still
        // (0.4-3.2 m) within 4 s - PIT's formation target sits 1-2 m from the player - and bumped into the
        // player or a teammate again. After a yield the follower rests: destinations closer to the player
        // than it now stands (and closer than 3 m) are refused until the player relocates.

        internal const float RestKeepOut = 3.0f, RestKeepOutSlack = 0.2f;
        internal const float RestPlayerMoved = 2.0f, RestFollowerFar = 7.0f, RestMaxSeconds = 60f;

        /// <summary>A resting follower may not be sent to a destination this close to the player.</summary>
        internal static bool RestRefuses(float followerToPlayer, float destinationToPlayer)
            => destinationToPlayer < Math.Min(followerToPlayer, RestKeepOut) - RestKeepOutSlack;

        /// <summary>
        /// RC173w rule 3 (raid 20261121-115454, Knight 489 - 552 s): PIT's formation slot lay 3 m beyond the standing player, no
        /// closer than Knight stood, so the rest let the walk through; the way ran through the player (0.13 m from his centre),
        /// "predicted" fired and Knight stepped back to the same spot every 3 s. While resting, a way whose straight line passes
        /// within RestPathClearance of the player is refused as well (the follower stays where it stepped to).
        /// </summary>
        internal const float RestPathClearance = 1.0f;

        /// <summary>
        /// RC267 (raid 20261213-174709, a follower resting after a yield on a stairwell's middle landing, the player on the top
        /// landing beside a door): its own follow's destination lay 4 m past the player through the door - no nearer the player
        /// than the follower stood, and the straight line to it passed 2.5 m from him - but the path the follower walked bent
        /// round the player at the door, 0.75 m from him. The way the follower would walk (its corners, the body first) is
        /// refused while resting when any point of it comes nearer the player than the body now stands (less 0.2 m) and within
        /// <see cref="RestPathClearance"/>; a piece more than 1 m above or below the player is another floor.
        /// </summary>
        internal const float RestWaySlack = 0.2f, RestWayVertical = 1.0f;

        internal static bool RestWayThroughPlayer(float[] xs, float[] ys, float[] zs, int count, float playerX, float playerY, float playerZ)
        {
            if (xs == null || ys == null || zs == null || count < 2 || count > xs.Length || count > ys.Length || count > zs.Length) return false;
            float bx = xs[0] - playerX, bz = zs[0] - playerZ;
            float limit = Math.Min(RestPathClearance, (float)Math.Sqrt(bx * bx + bz * bz) - RestWaySlack);
            if (!(limit > 0f)) return false;
            for (int i = 0; i + 1 < count; i++)
            {
                float ax = xs[i], ay = ys[i], az = zs[i], dx = xs[i + 1] - ax, dy = ys[i + 1] - ay, dz = zs[i + 1] - az;
                float len2 = dx * dx + dz * dz;
                float t = len2 > 1e-6f ? ((playerX - ax) * dx + (playerZ - az) * dz) / len2 : 0f;
                if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
                if (Math.Abs(ay + dy * t - playerY) > RestWayVertical) continue;
                float cx = ax + dx * t - playerX, cz = az + dz * t - playerZ;
                if (cx * cx + cz * cz < limit * limit) return true;
            }
            return false;
        }

        internal static bool RestPathThroughPlayer(float fromX, float fromZ, float toX, float toZ, float playerX, float playerZ)
        {
            float dx = toX - fromX, dz = toZ - fromZ, len2 = dx * dx + dz * dz;
            if (!(len2 > 1e-6f)) return false;
            float t = ((playerX - fromX) * dx + (playerZ - fromZ) * dz) / len2;
            if (t <= 0f || t >= 1f) return false;   // the player is not between the follower and the destination
            float cx = fromX + dx * t - playerX, cz = fromZ + dz * t - playerZ;
            return cx * cx + cz * cz < RestPathClearance * RestPathClearance;
        }

        /// <summary>
        /// Rest ends when the player has moved more than 2 m since it began (ordinary following resumes),
        /// the follower is more than 7 m from the player, or after 60 s. Null while it continues.
        /// </summary>
        internal static string RestRelease(float playerMoved, float followerToPlayer, float seconds)
        {
            if (playerMoved > RestPlayerMoved) return "playerMoved";
            if (followerToPlayer > RestFollowerFar) return "far";
            if (seconds > RestMaxSeconds) return "timeout";
            return null;
        }

        internal static bool LeadAheadPathOk(float[] xs, float[] zs, int count, float playerX, float playerZ, float reach, out string reject)
        {
            reject = null;
            if (xs == null || zs == null || count < 2) { reject = "leadNoPath"; return false; }
            float sx = xs[0] - playerX, sz = zs[0] - playerZ;
            float floor = (float)Math.Sqrt(sx * sx + sz * sz) - LeadAheadSlack;
            for (int i = 1; i < count; i++)
            {
                float ax = xs[i - 1], az = zs[i - 1], bx = xs[i], bz = zs[i];
                float seg = (float)Math.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Math.Max(1, (int)Math.Ceiling(seg / PathSampleStep));
                for (int k = 1; k <= steps; k++)
                {
                    float f = (float)k / steps;
                    float px = ax + (bx - ax) * f - playerX, pz = az + (bz - az) * f - playerZ;
                    if ((float)Math.Sqrt(px * px + pz * pz) < floor) { reject = "leadTowardPlayer"; return false; }
                }
            }
            float ex = xs[count - 1] - playerX, ez = zs[count - 1] - playerZ;
            if ((float)Math.Sqrt(ex * ex + ez * ez) < reach) { reject = "leadNotFarEnough"; return false; }
            return true;
        }
    }
}
