#nullable disable
using System;
using System.Collections.Generic;

namespace BotTraversal.CoreV2.Knowledge
{
    /// <summary>RC174: what the generalizer proposes for one measured obstacle (Ok false: Refused says why).</summary>
    internal struct RescuePlan
    {
        public bool Ok;
        public string Refused;
        public string Strategy;            // Walk / Vault / Climb
        public EdgeClass Class;
        public float Estimate, Similarity, Feasibility, Score;
        public TemplateGroup Template;     // null: only the legacy prior
        public string TemplateKey => Template?.Key;
    }

    /// <summary>
    /// RC174a (raid 20261121-201741: 18 probes, 15 plans, 0 rescues). The rays started at the body: 13 of the 15 plans saw no
    /// face (the body stood past the obstacle after landing, or short of it before the run-in) and became "walk on level
    /// ground" plans for a Vault link, and 2 real faces were 1.57 / 1.60 m away (over the 1.5 m limit). The obstacle of a failed
    /// edge is measured from that edge's own entry, along it, past its far end - whatever the body did. Pure.
    /// </summary>
    internal static class RescueProbePolicy
    {
        internal const float MinReach = 2f, MaxReach = 4f, PastEnd = 0.5f;

        /// <summary>How far the rays look from the edge's entry: past its far end, at least 2 m, at most 4 m.</summary>
        internal static float Reach(float planarSpan)
            => float.IsNaN(planarSpan) || float.IsInfinity(planarSpan) ? MinReach : Math.Max(MinReach, Math.Min(MaxReach, planarSpan + PastEnd));

        /// <summary>
        /// F12 test tools "18": a test bot's test-forced failure ("forced:") starts the ladder at its rescue step, so the RC174
        /// acceptance (20+ rescues) can be run. Never a real failure, never a follower or a general bot.
        /// </summary>
        internal static bool RescueFirst(bool optionOn, bool testBot, string detail)
            => optionOn && testBot && detail != null && detail.StartsWith("forced:", StringComparison.Ordinal);
    }

    /// <summary>
    /// RC174b (raid 20261121-214917: Vault #133 / #278, a 5 cm metal sheet on falling ground, measured as a step 0.18 / 0.13 m
    /// BELOW the entry and walked - #133 failed 3 times; Vault #146 no face at all along 4 m). The face is looked for with more
    /// rays (7 heights, the edge's line and 0.2 m either side); the top is looked for from 1 cm past the face (the old first
    /// down-ray 5 cm past it went over a thin sheet to the ground behind); a top found below where a face ray hit is a miss, and
    /// the top is then where the rays rising up the face stop hitting it. No place, object or version is named.
    /// </summary>
    /// <summary>
    /// RC174c (raid 20261121-224954: the raid-start warm-up looked ahead of the player, saw no face, and the first rescue's tick
    /// took 18.5 ms): the warm-up turns until a face is seen (8 headings), so the face, top, landing, plan, temporary edge and
    /// its trail points all have their first use at the raid start.
    /// </summary>
    internal static class RescueWarmPolicy
    {
        internal const int Headings = 8;

        /// <summary>The i-th heading's yaw from the player's forward, in degrees: 0, 45, ... 315.</summary>
        internal static float Yaw(int i) => (((i % Headings) + Headings) % Headings) * (360f / Headings);

        /// <summary>RC175 (raid 20261121-233414: the first face was too high, nothing was built): turn on until a face has a plan.</summary>
        internal static bool Done(bool hit, bool planOk) => hit && planOk;
    }

    /// <summary>
    /// RC174c (raids 20261121-214917 / -224954: one 74.2 / 72.7 ms frame each, the test tools' spawner): a test bot's profile
    /// and the start of its load are one frame, its spawn a later one, and at most one bot is spawned in a frame.
    /// </summary>
    /// <summary>
    /// RC175 (roadmap: automatic discovery, experimental; F12 test tools "19", off by default). One probe every 0.5 s from a
    /// NavMesh point around the player - 8 headings, 1 m then 3.5 m out - measured and planned as a rescue is. Kept as a
    /// hypothesis: a Vault or Climb plan of a strong template (similarity 0.8+, estimate 0.9+), 2 m+ from a known link's ends
    /// and from another hypothesis, one per 2 m cell, 64 per raid (RC175b: each of these only for the same way - HoldsBack). It saves a way when the plain NavMesh has no path between
    /// its ends, or one at least twice and 5 m longer than straight. A hypothesis is never published, saved or walked.
    /// </summary>
    internal static class DiscoveryPolicy
    {
        internal const float IntervalSeconds = 0.25f;   // RC175c: was 0.5 (see the follow-ups below)
        internal const int Headings = 8;
        internal static readonly float[] Rings = { 1f, 3.5f };
        internal const float CellMetres = 2f, NearKnownMetres = 2f;
        internal const int MaxHypotheses = 64;
        internal const float MinSimilarity = 0.8f, MinEstimate = 0.9f;
        internal const float ShortcutRatio = 2f, ShortcutMinSavedMetres = 5f;

        internal static int Heading(int probe) => ((probe % Headings) + Headings) % Headings;

        /// <summary>The ring of the probe: all 8 headings at 1 m, then all 8 at 3.5 m.</summary>
        internal static float Ring(int probe) => Rings[((Math.Max(0, probe) / Headings) % Rings.Length)];

        internal static long Cell(float x, float z)
            => ((long)(int)Math.Floor(x / CellMetres) << 32) | (uint)(int)Math.Floor(z / CellMetres);

        /// <summary>Why the probe is not kept (null: a hypothesis).</summary>
        internal static string Judge(bool planOk, string strategy, float similarity, float estimate, bool nearKnown, bool cellSeen, int count)
        {
            if (!planOk) return "notPlanned";
            if (strategy != "Vault" && strategy != "Climb") return "notAnObstacle";
            if (similarity < MinSimilarity || estimate < MinEstimate) return "weakTemplate";
            if (nearKnown) return "nearKnownLink";
            if (cellSeen) return "cellSeen";
            if (count >= MaxHypotheses) return "full";
            return null;
        }

        internal static bool SavesWay(bool plainComplete, float plainLength, float straight)
            => !plainComplete || (plainLength >= straight * ShortcutRatio && plainLength - straight >= ShortcutMinSavedMetres);

        // RC175b (raid 20261122-110641: every barrier was marked one way only, 149 probes "nearKnownLink"; one of four barriers
        // in a row had no mark): a find or a known link kept every probe within 2 m away, whichever way it crossed, and one per
        // 2 m cell. A find now holds back only a probe that crosses the same way (within 60 degrees): within 2 m on the same
        // obstacle (its collider), within 0.6 m (a body's width) on another one beside it. The cell is one per way and obstacle.
        internal const float SameWayDot = 0.5f, NearOtherMetres = 0.6f;
        internal const int Sectors = 8;

        /// <summary>The world direction of a crossing, in 8 sectors (0: +z, clockwise).</summary>
        internal static int Sector(float x, float z)
        {
            if (x * x + z * z < 1e-6f) return 0;
            double deg = Math.Atan2(x, z) * 180.0 / Math.PI;
            if (deg < 0) deg += 360.0;
            return ((int)Math.Floor((deg + 22.5) / 45.0)) % Sectors;
        }

        /// <summary>Two crossings go the same way (planar axes within 60 degrees).</summary>
        internal static bool SameWay(float ax, float az, float bx, float bz)
        {
            float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz);
            if (la < 1e-4f || lb < 1e-4f) return true;   // no axis: as before, any way
            return (ax * bx + az * bz) / (la * lb) >= SameWayDot;
        }

        /// <summary>
        /// RC175e (raid 20261122-154702, F12 "19": the face right in front of the player had no mark while both ends of the
        /// obstacle had one - that face already had two learned links, one each way, and its 82 probes were held back as
        /// "nearKnownLink", which the overlay never showed): a known link that holds a probe back is now drawn too, with its
        /// action and "known" (DebugOverlay), at the side it is crossed from, and written once (v2.discovery.known).
        /// </summary>
        internal const int MaxKnownShown = 64;

        internal static string KnownLabel(string kind, float height)
            => "= " + (kind ?? "?") + (!float.IsNaN(height) && !float.IsInfinity(height) && height > 0f ? " " + height.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " m" : "") + " (known) ->";

        /// <summary>An earlier find (or a known link: sameObstacle) holds this probe back.</summary>
        internal static bool HoldsBack(float distance, bool sameWay, bool sameObstacle)
            => sameWay && distance <= (sameObstacle ? NearKnownMetres : NearOtherMetres);

        /// <summary>The cell of a find: its 2 m cell, its way's sector and its obstacle.</summary>
        internal static long CellKey(long cell, int sector, int colliderId) => unchecked((cell * 31L + sector) * 1000003L + colliderId);

        // RC175c (raid 20261122-123724, F12 "19" walking a row of obstacles: 7 finds in about 4 minutes, every one from the side
        // the player stood on - the 16 probes around the player start beside the player and look away from it, so the far face
        // of an obstacle is seen only from the far side, and a probe meets a row's next obstacle only when the player walks up to
        // it). A find now asks for follow-up probes straight at its face (the way into the face, from its normal): one from its
        // far side looking back, and one 2.5 m to either side along the face (a row's next obstacle). A find from a side probe
        // asks for its own far side and the next one on that side; a side probe that finds nothing goes on once more. The
        // follow-ups come first, one every 0.1 s; the round of the player's probes is one every 0.25 s (was 0.5; a probe costs
        // at most 1.9 ms, raid 20261122-123724).
        internal const int Seed = 0, Reverse = 1, Left = 2, Right = 3;
        internal const float FollowUpIntervalSeconds = 0.1f;
        internal const float LateralMetres = 2.5f, ReverseBackMetres = 0.6f, FollowUpMaxFromPlayer = 40f;
        internal const int MaxFollowUps = 24, MaxLateralMisses = 1;

        internal static float Interval(bool followUpsQueued) => followUpsQueued ? FollowUpIntervalSeconds : IntervalSeconds;

        /// <summary>The follow-ups a find of this kind asks for.</summary>
        // RC175d: a probe that meets the face more than 20 degrees off its normal is measured again straight at it (the seed's
        // way was the player-relative heading; the shape rays then ran slanted along the face)
        internal const float SquareCos = 0.94f;
        /// <summary>RC175d: a refusal worth a trace (not one held back by a find, a known link or a full list).</summary>
        internal static bool TracesRefusal(string why) => why != null && why != "nearKnownLink" && why != "cellSeen" && why != "full";

        internal static bool Squares(float cosToFace) => !float.IsNaN(cosToFace) && cosToFace < SquareCos;

        // RC175d: a shape refusal closes a 0.5 m cell (was the find's 2 m cell): the rest of the obstacle is still measured
        internal const float ShapeCellMetres = 0.5f;
        internal static long ShapeCell(float x, float z)
            => ((long)(int)Math.Floor(x / ShapeCellMetres) << 32) | (uint)(int)Math.Floor(z / ShapeCellMetres);

        internal static int[] FollowUps(int kind)
        {
            switch (kind)
            {
                case Seed: return new[] { Reverse, Left, Right };
                case Left: return new[] { Reverse, Left };
                case Right: return new[] { Reverse, Right };
                default: return new int[0];
            }
        }

        /// <summary>A side follow-up that found nothing (or nothing new) goes on once more along the face.</summary>
        internal static bool GoesOn(int kind, int misses) => (kind == Left || kind == Right) && misses < MaxLateralMisses;

        /// <summary>A follow-up is queued while the queue has room and it is near the player.</summary>
        internal static bool Queues(int queued, float fromPlayer) => queued < MaxFollowUps && fromPlayer <= FollowUpMaxFromPlayer;

        /// <summary>
        /// The way into a face: its planar normal reversed, when it faces the probe (else the probe's own way, planar unit).
        /// </summary>
        internal static V3 FaceWay(V3 probeWay, V3 normal)
        {
            V3 w = new V3(probeWay.X, 0f, probeWay.Z).PlanarUnit;
            V3 n = new V3(-normal.X, 0f, -normal.Z).PlanarUnit;
            if (n.PlanarLength < 0.5f) return w;
            if (w.PlanarLength > 0.5f && n.X * w.X + n.Z * w.Z < SameWayDot) return w;   // more than 60 degrees off: keep the probe's way
            return n;
        }

        /// <summary>
        /// Where a follow-up of a find starts and which way it looks: the far side from past the exit, looking back; a side one
        /// from the entry 2.5 m along the face (a step further per miss), looking the find's way.
        /// </summary>
        internal static void FollowUp(int kind, V3 entry, V3 exit, V3 way, int step, out V3 start, out V3 look)
        {
            V3 w = new V3(way.X, 0f, way.Z).PlanarUnit;
            V3 side = new V3(-w.Z, 0f, w.X);
            float lateral = LateralMetres * Math.Max(1, step);
            switch (kind)
            {
                case Reverse: start = exit + w * ReverseBackMetres; look = w * -1f; return;
                case Left: start = entry + side * lateral; look = w; return;
                case Right: start = entry + side * -lateral; look = w; return;
                default: start = entry; look = w; return;
            }
        }
    }

    /// <summary>
    /// RC175a (raids 20261122-093801 / -094808: discovery marked a tank wagon's under-frame, a bus-stop bin under its rail, a
    /// barrier with a fence behind it, a box pile, a forklift wheel and sandbags under a leaning shield - none of them a way
    /// over): before a probe is kept as a hypothesis, the obstacle's shape must let a body over. Measured by rays
    /// (ObstacleProbe.Shape) only for a probe that passed DiscoveryPolicy.Judge. The rescue does not use these rules.
    /// </summary>
    internal static class DiscoveryShapePolicy
    {
        internal const float SideMetres = 0.3f;      // the face goes on 0.3 m to either side (a body is about 0.6 m wide)
        internal const float SideBelowTop = 0.1f;    // ... up to 0.1 m below the top
        internal const float SideAboveTop = 0.15f;   // nothing at either side rises 0.15 m over the top
        internal const float TopTolerance = 0.12f;   // the top is level across the body's width
        internal const float ClearanceBack = 0.4f;   // the body-room rays start this far before the face
        internal static readonly float[] VaultClearance = { 0.3f, 0.6f, 0.9f }, ClimbClearance = { 0.3f, 0.9f, 1.5f };
        internal static readonly float[] ClearanceLaterals = { -0.2f, 0f, 0.2f };

        /// <summary>
        /// RC175b (raid 20261122-110641: 24 of 28 shape refusals were "narrow", sloped road barriers among them): the side
        /// rays near the top reached only 0.3 m past the face's foot, and a sloped face stands back further than that near its
        /// top (more so for a probe at an angle). They now reach over the whole top: the run-in, the top's thickness and the
        /// same-face allowance.
        /// </summary>
        internal static float SideReach(float back, float thickness) => back + Math.Max(0.1f, thickness) + ObstacleTopPolicy.SameFace;

        /// <summary>
        /// RC175c (raid 20261122-123724: 35 of 42 shape refusals were still "narrow"): the probe goes along its own heading, which
        /// meets a face at up to 22.5 degrees off its normal (more on a ring point beside it), and the face 0.3 m to the side of
        /// the hit then stands up to 0.3 tan(angle) further back. The side rays reach that much further (the angle capped at 60
        /// degrees). cosToFace 1 (or NaN: no normal) is the reach as before.
        /// </summary>
        internal static float SideReach(float back, float thickness, float cosToFace)
        {
            float reach = SideReach(back, thickness);
            if (!(cosToFace < 1f)) return reach;
            float c = Math.Max(MinFaceCos, cosToFace);
            return reach + SideMetres * (float)Math.Sqrt(Math.Max(0f, 1f - c * c)) / c;
        }

        internal const float MinFaceCos = 0.5f;

        /// <summary>RC175d: the reach of a side ray this far to the side (the angle allowance grows with it).</summary>
        internal static float SideReach(float back, float thickness, float cosToFace, float lateral)
        {
            float reach = SideReach(back, thickness);
            if (!(cosToFace < 1f)) return reach;
            float c = Math.Max(MinFaceCos, cosToFace);
            return reach + Math.Abs(lateral) * (float)Math.Sqrt(Math.Max(0f, 1f - c * c)) / c;
        }

        /// <summary>
        /// RC175d (raid 20261122-144956, F12 "19" walked along both sides of a row of obstacles: one find on that row, 43
        /// "narrow" refusals and 331 probes refused unmeasured as "shapeSeen"): the face had to go on 0.3 m to both sides of
        /// the hit, so a probe that met an obstacle near its end (or a joint between two) was refused, and the refusal then
        /// closed that 2 m cell for the obstacle and way. The face is now looked for 0.3 m and 0.6 m to either side; it is wide
        /// enough when three neighbouring rays (0.6 m, a body) are on it - centred on the hit if it can be, else 0.3 m to the
        /// side that has the face. The top and the body room are then measured across that stretch.
        /// </summary>
        internal static readonly float[] WindowLaterals = { -0.6f, -0.3f, 0.3f, 0.6f };

        /// <summary>The centre of a body-wide stretch of face around the hit (the hit's own ray is on it); NaN: none.</summary>
        internal static float WindowCentre(bool left2, bool left1, bool right1, bool right2)
        {
            if (left1 && right1) return 0f;
            if (right1 && right2) return SideMetres;
            if (left1 && left2) return -SideMetres;
            return float.NaN;
        }

        /// <summary>The cosine between the probe's way and the way into the face (-normal, planar); NaN without a normal.</summary>
        internal static float FaceCos(float wx, float wz, float nx, float nz)
        {
            float lw = (float)Math.Sqrt(wx * wx + wz * wz), ln = (float)Math.Sqrt(nx * nx + nz * nz);
            if (lw < 1e-4f || ln < 1e-4f) return float.NaN;
            return Math.Max(0f, -(wx * nx + wz * nz) / (lw * ln));
        }

        internal static float[] Clearance(string strategy) => strategy == "Climb" ? ClimbClearance : VaultClearance;

        /// <summary>How far past the top the body needs room: a Climb stands on it, a Vault goes over and down.</summary>
        internal static float ClearancePast(string strategy) => strategy == "Climb" ? 0.3f : 0.8f;

        /// <summary>Why the obstacle is not a way over (null: it may be).</summary>
        internal static string Judge(bool movable, int sidesHit, int sidesHigher, float topSpread, int bodyBlocked)
        {
            if (movable) return "movable";
            if (sidesHit < 2) return "narrow";
            if (sidesHigher > 0) return "higherBeside";
            if (!(topSpread <= TopTolerance)) return "unevenTop";   // NaN (a side has no top) too
            if (bodyBlocked > 0) return "bodyBlocked";
            return null;
        }

        /// <summary>The plain NavMesh query between the ends ran (a path of at least one segment): else the ends are not usable.</summary>
        internal static bool PlainUsable(bool calculated, int corners, float length) => calculated && corners >= 2 && length > 0.05f;
    }

    /// <summary>
    /// RC175b (raid 20261122-110641: a blackDivLead test bot came without any gear and a pmcUSEC one with gear but no gun
    /// - the server's DB lacked four item ids - and neither ever moved): EFT turns a bot Active only once its weapon
    /// manager is ready (BotOwner.UpdateManual -> method_10 only when WeaponManager.IsReady), and that is set only when a
    /// firearm is in its hands (BotWeaponManager.UpdateFirearmsController). A profile without a firearm in a weapon slot
    /// would stand PreActive for the raid, so it is asked for again (another profile of the role) up to Retries times,
    /// then refused with the reason; a spawned bot that is still not Active after InactiveSeconds is reported with its state
    /// (test.spawn.inactive). Every role, no role list.
    /// </summary>
    internal static class SpawnReadinessPolicy
    {
        internal const string NoFirearm = "noFirearm";
        internal const int Retries = 2;
        internal const float InactiveSeconds = 10f;

        /// <summary>Why this profile is not spawned (null: it is).</summary>
        internal static string Refuse(bool hasFirearm) => hasFirearm ? null : NoFirearm;

        /// <summary>A refused profile is asked for again while retries remain.</summary>
        internal static bool AskAgain(string refused, int retries) => refused != null && retries < Retries;

        /// <summary>A spawned bot that is not Active this long after its callback is reported.</summary>
        internal static bool Inactive(bool active, float sinceCallback) => !active && sinceCallback >= InactiveSeconds;
    }

    internal static class SpawnStagePolicy
    {
        internal const int SpawnsPerFrame = 1;

        /// <summary>The spawn may run in this frame: the load ended in an earlier frame and no other bot spawned in this one.</summary>
        internal static bool MaySpawn(bool loadStartedThisFrame, int spawnedThisFrame)
            => !loadStartedThisFrame && spawnedThisFrame < SpawnsPerFrame;
    }

    internal static class ObstacleTopPolicy
    {
        internal static readonly float[] FaceHeights = { 0.15f, 0.25f, 0.35f, 0.5f, 0.7f, 0.9f, 1.2f };
        internal static readonly float[] Laterals = { 0f, -0.2f, 0.2f };
        internal const float SameFace = 0.2f;     // a hit this much behind the nearest is the same face
        internal const float TopSlack = 0.05f;    // a top this much below the highest face hit is not the top
        internal const float RiseStep = 0.05f;    // the rising rays' step up the face

        /// <summary>The i-th down-ray past the face: 1 cm, 3 cm, 6 cm, then every 10 cm (a 5 cm sheet's top is found).</summary>
        internal static float TopStep(int i) => i <= 0 ? 0.01f : i == 1 ? 0.03f : 0.06f + (i - 2) * 0.1f;

        /// <summary>The down-rays' top is below where the face itself was hit: they went past a thin face.</summary>
        internal static bool TopMissed(float topY, float faceTopY)
            => !float.IsNaN(faceTopY) && (float.IsNaN(topY) || topY < faceTopY - TopSlack);

        /// <summary>
        /// RC175e (raid 20261122-154702: 74 discovery probes refused "landingOffNavMesh" and 16 "topOffNavMesh", among them a
        /// landing 2.13 m up - the top of a taller obstacle standing 1 m behind - and landings in the gap before one): the
        /// landing was looked for at one point, 0.6 m past the top. It is now looked for at 0.6 m, then 0.3, 0.9 and 1.2 m:
        /// the first that is on the NavMesh and not over the top by more than OverheadAbove (a surface that high is another
        /// obstacle or a roof, not a landing) is taken; with none, the 0.6 m one as before (its refusal says why).
        /// </summary>
        internal static readonly float[] LandingPasts = { 0.6f, 0.3f, 0.9f, 1.2f };
        internal const float OverheadAbove = 0.5f;

        internal static bool Landable(float topY, float landY) => !float.IsNaN(landY) && !(landY > topY + OverheadAbove);

        /// <summary>The landing taken: the first found, landable and on the NavMesh; else the first found; -1: none found.</summary>
        internal static int PickLanding(bool[] found, bool[] landable, bool[] onNavMesh)
        {
            int first = -1;
            for (int i = 0; i < found.Length; i++)
            {
                if (!found[i]) continue;
                if (landable[i] && onNavMesh[i]) return i;
                if (first < 0) first = i;
            }
            return first;
        }
    }

    /// <summary>
    /// RC174b (raid 20261121-214917: the same Walk plan for Vault #133 failed 3 times, 4 s each, the body standing in front of
    /// the sheet): a plan that failed twice on one link without a success between is not offered again for that link this
    /// raid ("failedBefore"); the ladder goes on to its next step. A crossed or partial rescue clears the count.
    /// </summary>
    internal sealed class RescueMemory
    {
        internal const int MaxFailures = 2;
        private readonly Dictionary<string, int> failures = new Dictionary<string, int>(StringComparer.Ordinal);

        private static string Key(int edge, string strategy) => edge + "/" + (strategy ?? "?");

        internal void Note(int edge, string strategy, string outcome)
        {
            string k = Key(edge, strategy);
            if (outcome == "crossed" || outcome == "partial") { failures.Remove(k); return; }
            failures[k] = failures.TryGetValue(k, out int n) ? n + 1 : 1;
        }

        internal bool Refuses(int edge, string strategy) => failures.TryGetValue(Key(edge, strategy), out int n) && n >= MaxFailures;
        internal int Count => failures.Count;
        internal void Clear() => failures.Clear();
    }

    /// <summary>
    /// RC174 (architecture 8.3): zero-shot generalization. An obstacle measured in front of a stuck body (ObstacleProbe) is
    /// matched against the template library: the action its shape calls for, whether the body can do it there
    /// (feasibility), how alike the best template of that action is (similarity) and how often that template crossed
    /// natively (estimate). Score = estimate x similarity x feasibility; the ladder runs ZeroShotRescue only at 0.6 or more
    /// (FailureLadder.RescueMinSuccessEstimate). Nothing here is fixed to one place, link or map.
    /// </summary>
    internal static class Generalizer
    {
        internal const float WalkMaxHeight = 0.35f;          // a step a walking body takes
        internal const float ClimbLandingTolerance = 0.35f;  // landing this close to the top: the body ends on the top (Climb)
        internal const float WalkMaxLandingDy = 0.6f;
        internal const float VaultHeadroom = 0.9f, ClimbHeadroom = 1.5f;
        internal const float MinRoomBehind = 0.6f;
        internal const float MaxFaceDistance = RescueProbePolicy.MaxReach;   // RC174a: was 1.5 m from the body; now the probe's own reach from the entry
        internal const float PriorOnlySimilarity = 0.6f;     // no template of the action: the prior alone (0.6 x estimate < 0.6)
        internal const float MinScore = 0.6f;                // = FailureLadder.RescueMinSuccessEstimate (pinned by QA)

        /// <summary>The action an obstacle's shape calls for, or null with the refusal.</summary>
        internal static string StrategyFor(in ObstacleMeasure m, out string refused)
        {
            refused = null;
            // RC174a: no face along the edge - nothing to rescue over (the plain way is the ladder's route-around step). A Walk
            // rescue comes only from a measured step (raid 20261121-201741: 13 "walk on level ground" plans for Vault links).
            if (!m.Hit) { refused = "noObstacle"; return null; }
            if (!Finite(m.Height)) { refused = "heightUnknown"; return null; }
            if (m.Height <= WalkMaxHeight) return "Walk";
            if (NativeMovePolicy.TooHigh(m.Height, NativeMovePolicy.Current)) { refused = "tooHigh"; return null; }   // RC175f: the game's own climb height (was 1.5 m)
            if (Finite(m.LandingDy) && m.LandingDy >= m.Height - ClimbLandingTolerance) return "Climb";
            if (!Finite(m.LandingDy) && m.TopOnNavMesh) return "Climb";
            // RC175e: what the game itself climbs (too high or too long along the way for its vault) is a Climb (NativeMovePolicy)
            if (!NativeMovePolicy.VaultFits(m.Height, m.Thickness, NativeMovePolicy.Current)) return "Climb";
            return "Vault";
        }

        /// <summary>
        /// RC175e: a Climb that goes over and down - its landing is below the top (not on it) and on the NavMesh, its top is
        /// not. The game climbs onto the top and the body goes on down the far side (the player's own learned Climbs over such
        /// an obstacle end on the ground beyond it), so the way ends at the landing.
        /// </summary>
        internal static bool ClimbsOver(in ObstacleMeasure m)
            => !m.TopOnNavMesh && m.LandingOnNavMesh && Finite(m.LandingDy) && Finite(m.Height) && m.LandingDy < m.Height - ClimbLandingTolerance;

        /// <summary>0 or 1: the body can do the action here (a landing on the NavMesh, the headroom, a run-in, the face in reach).</summary>
        internal static float Feasibility(in ObstacleMeasure m, string strategy, out string why)
        {
            why = null;
            if (strategy == null) { why = "noStrategy"; return 0f; }
            if (m.Hit && !(m.FaceDistance <= MaxFaceDistance)) { why = "faceOutOfReach"; return 0f; }
            if (Finite(m.RoomBehind) && m.RoomBehind < MinRoomBehind) { why = "noRoomBehind"; return 0f; }
            switch (strategy)
            {
                case "Walk":
                    if (!m.LandingOnNavMesh) { why = "landingOffNavMesh"; return 0f; }
                    return 1f;
                case "Vault":
                    if (!m.LandingOnNavMesh) { why = "landingOffNavMesh"; return 0f; }
                    if (!(m.Headroom >= VaultHeadroom)) { why = "headroomLow"; return 0f; }
                    return 1f;
                case "Climb":
                    if (!m.TopOnNavMesh && !m.LandingOnNavMesh) { why = "topOffNavMesh"; return 0f; }
                    if (!(m.Headroom >= ClimbHeadroom)) { why = "headroomLow"; return 0f; }
                    return 1f;
                default:
                    why = "unknownStrategy";
                    return 0f;
            }
        }

        /// <summary>The signature compared against the templates (a Walk's thickness is its span, not an obstacle: left out).</summary>
        internal static ObstacleSignature SignatureFor(in ObstacleMeasure m, string strategy)
        {
            ObstacleSignature s = ObstacleSignature.Of(in m);
            if (strategy == "Walk") s.Thickness = float.NaN;
            // RC175f: a top's length only for an action the game limits by it (NativeMovePolicy.LengthMatters)
            if (strategy == "Climb" && !NativeMovePolicy.LengthMatters(strategy, NativeMovePolicy.Current)) s.Thickness = float.NaN;
            // RC175e: a Climb ends on the top; a landing below it is the way down after the move, not part of it (the
            // templates' Climbs land on the top, the learned Climbs over an obstacle on the ground beyond): left out
            if (strategy == "Climb" && Finite(m.LandingDy) && Finite(m.Height) && m.LandingDy < m.Height - ClimbLandingTolerance)
                s = ObstacleSignature.Of(m.Height, s.Thickness, float.NaN, m.Headroom);
            return s;
        }

        /// <summary>
        /// RC193c (raid 20261125-150550, 2108 - 2110 s: a 0.36 m step out of a small pit, top and landing on the NavMesh,
        /// headroom 2.5 m - the bots' Walk could not take it; the rescue's Climb was feasible with an estimate of 0.99 but
        /// refused "scoreLow" (0.45), the lowest Climb template being 0.69 m high; the player's own native Climb of the same
        /// step later took every follower out): a Climb lower than every Climb template is no harder than the lowest one - the
        /// game climbs anything above a walking step (StrategyFor: WalkMaxHeight) up to its own limit. Such a step is compared
        /// as tall as the lowest template (a landing on its top raised by the same amount). Within the library's heights,
        /// and for any other action, nothing changes.
        /// </summary>
        internal static ObstacleSignature LiftToLibrary(in ObstacleSignature sig, string strategy, IList<TemplateGroup> library)
        {
            if (strategy != "Climb" || library == null || !Finite(sig.Height)) return sig;
            float lowest = float.PositiveInfinity;
            foreach (TemplateGroup g in library)
                if (g != null && g.Strategy == strategy && Finite(g.Signature.Height) && g.Signature.Height < lowest) lowest = g.Signature.Height;
            if (!Finite(lowest) || !(sig.Height < lowest)) return sig;
            ObstacleSignature lifted = sig;
            float rise = lowest - sig.Height;
            lifted.Height = lowest;
            if (Finite(lifted.LandingDy)) lifted.LandingDy += rise;
            return lifted;
        }

        internal static RescuePlan Plan(in ObstacleMeasure m, IList<TemplateGroup> library, IDictionary<string, LegacyPrior> priors)
        {
            var plan = new RescuePlan();
            string strategy = StrategyFor(in m, out string refused);
            if (strategy == null) { plan.Refused = refused; return plan; }
            plan.Strategy = strategy;
            plan.Class = TemplateLibrary.ClassOfStrategy(strategy);
            plan.Feasibility = Feasibility(in m, strategy, out string why);
            LegacyPrior prior = default(LegacyPrior);
            if (priors != null) priors.TryGetValue(strategy, out prior);
            ObstacleSignature sig = LiftToLibrary(SignatureFor(in m, strategy), strategy, library);   // RC193c
            float bestScore = -1f;
            if (library != null)
                foreach (TemplateGroup g in library)
                {
                    if (g == null || g.Strategy != strategy) continue;
                    ObstacleSignature t = g.Signature;
                    if (strategy == "Walk") t.Thickness = float.NaN;
                    float similarity = ObstacleSignature.Similarity(in sig, in t);
                    float estimate = TemplateLibrary.Estimate(g.Attempts, g.Successes, prior);
                    float score = estimate * similarity;
                    if (score > bestScore) { bestScore = score; plan.Template = g; plan.Similarity = similarity; plan.Estimate = estimate; }
                }
            if (plan.Template == null)
            {
                plan.Similarity = PriorOnlySimilarity;
                plan.Estimate = TemplateLibrary.Estimate(0, 0, prior);
            }
            plan.Score = plan.Estimate * plan.Similarity * plan.Feasibility;
            if (plan.Feasibility <= 0f) { plan.Refused = why; return plan; }
            if (plan.Score < MinScore) { plan.Refused = plan.Template == null ? "noTemplate" : "scoreLow"; return plan; }
            plan.Ok = true;
            return plan;
        }

        /// <summary>
        /// RC175f (raid 20261122-192804: a wall 1.2 m high refused "weakTemplate" with the closest template's estimate at
        /// 0.896 - 12 of 13 crossings - while a template of 273 of 284 crossings was 0.86 alike): the plan takes the template
        /// of the highest score, and discovery then asked that one template to be strong on both counts. Discovery now keeps a
        /// plan when any template of its action is strong (similarity and estimate at least the minimums): the strongest of
        /// those by score is taken. The rescue's own choice (Plan) does not change.
        /// </summary>
        internal static bool PreferStrong(ref RescuePlan plan, in ObstacleMeasure m, IList<TemplateGroup> library, IDictionary<string, LegacyPrior> priors,
                                          float minSimilarity, float minEstimate)
        {
            if (!plan.Ok || library == null || plan.Strategy == null) return false;
            if (plan.Similarity >= minSimilarity && plan.Estimate >= minEstimate) return false;
            LegacyPrior prior = default(LegacyPrior);
            if (priors != null) priors.TryGetValue(plan.Strategy, out prior);
            ObstacleSignature sig = LiftToLibrary(SignatureFor(in m, plan.Strategy), plan.Strategy, library);   // RC193c
            TemplateGroup best = null;
            float bestScore = -1f, bestSimilarity = 0f, bestEstimate = 0f;
            foreach (TemplateGroup g in library)
            {
                if (g == null || g.Strategy != plan.Strategy) continue;
                ObstacleSignature t = g.Signature;
                if (plan.Strategy == "Walk") t.Thickness = float.NaN;
                float similarity = ObstacleSignature.Similarity(in sig, in t);
                float estimate = TemplateLibrary.Estimate(g.Attempts, g.Successes, prior);
                if (similarity < minSimilarity || estimate < minEstimate) continue;
                if (similarity * estimate > bestScore) { bestScore = similarity * estimate; best = g; bestSimilarity = similarity; bestEstimate = estimate; }
            }
            if (best == null) return false;
            plan.Template = best; plan.Similarity = bestSimilarity; plan.Estimate = bestEstimate;
            plan.Score = bestEstimate * bestSimilarity * plan.Feasibility;
            return true;
        }

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }

    /// <summary>
    /// RC174: the temporary edge of a zero-shot rescue. Built from the measured obstacle and the chosen template's native
    /// parameters (medians), held by the agent alone (never published, on no path). One native success makes it a
    /// candidate in Core v2's learning store (CandidateBook, "CoreV2Rescue"): published only after
    /// <see cref="EdgeConfidencePolicy.RescueMinProofs"/> crossings, like any learned edge.
    /// </summary>
    internal static class RescueEdges
    {
        internal const int IdBase = 1500000;   // TrailEdges.IsTrail (temporary), not IsLane
        internal const float EntryBackMetres = 0.5f;
        internal const float ClimbOnTopMetres = 0.3f;
        internal const float VaultLengthDefault = 0.1f, ClimbLengthMax = 0.8f;
        internal const float VaultSpeedDefault = 1.25f, ClimbSpeedDefault = 1.1f;
        internal const float VaultDurationDefault = 0.7f, ClimbDurationDefault = 1.2f;

        internal static bool IsRescue(int id) => id >= IdBase && id < Follow.TrailEdges.LaneIdBase;

        /// <summary>The edge for a plan (null with the reason when the measure cannot make one).</summary>
        internal static TraversalEdge Build(in ObstacleMeasure m, in RescuePlan plan, int id, out string reason)
        {
            reason = null;
            if (!plan.Ok) { reason = plan.Refused ?? "notPlanned"; return null; }
            V3 axis = m.Axis.PlanarUnit;
            if (axis.PlanarLength < 0.5f) { reason = "noAxis"; return null; }
            V3 entry = m.Hit ? Flat(m.FacePoint - axis * EntryBackMetres, m.Body.Y) : m.Body;
            V3 exit;
            if (plan.Strategy == "Climb" && !Generalizer.ClimbsOver(in m)) exit = m.TopPoint + axis * Math.Min(ClimbOnTopMetres, Finite(m.Thickness) ? m.Thickness * 0.5f : ClimbOnTopMetres);
            else exit = m.Landing;
            if (!Finite(exit.X) || !Finite(entry.X)) { reason = "noEnds"; return null; }
            TemplateGroup t = plan.Template;
            var e = new TraversalEdge
            {
                Id = id, Key = "rescue:" + (id - IdBase), Class = plan.Class,
                Kind = plan.Strategy == "Climb" ? EdgeKind.Climb : plan.Strategy == "Vault" ? EdgeKind.Vault : EdgeKind.WalkThrough,
                Entry = entry, Exit = exit, Axis = axis, Approach = axis,
                Chain = "rescue", RawEndpoints = true, RawStart = entry, RawEnd = exit,
                PlayerValidated = false, ObstacleName = m.Collider, FromRescue = true
            };
            if (plan.Class == EdgeClass.VaultClimb)
            {
                bool climb = plan.Strategy == "Climb";
                e.Vault = new VaultData
                {
                    RawStart = entry, RawEnd = exit, VaultingPoint = m.TopPoint, Strategy = plan.Strategy,
                    Height = m.Height,
                    Length = Or(t?.Length, climb ? Math.Min(ClimbLengthMax, Math.Max(0.1f, Finite(m.Thickness) ? m.Thickness : 0.3f)) : VaultLengthDefault),
                    BehindRatio = Or(t?.BehindRatio, -1f), ForwardVelocity = Or(t?.ForwardVelocity, 0f),
                    DemonstratedSpeed = Or(t?.DemonstratedSpeed, climb ? ClimbSpeedDefault : VaultSpeedDefault),
                    ObstacleSize = new V3(float.NaN, float.NaN, float.NaN), ObstacleName = m.Collider
                };
                e.LearnedDuration = Or(t?.Duration, climb ? ClimbDurationDefault : VaultDurationDefault);
            }
            else
            {
                e.Lane = WalkLane.Build(entry, exit, entry, exit, null);
                e.LearnedDuration = Math.Max(0.5f, (exit - entry).PlanarLength / 1.5f);
            }
            reason = Follow.TrailEdges.Eligibility(e);
            return reason == null ? e : null;
        }

        /// <summary>
        /// The record a rescue crossing leaves in Core v2's learning store: the legacy nativeproven.json form the importer
        /// reads back (CandidateBook.Merge), marked "CoreV2Rescue". No ExperienceKey: the store keys it by place.
        /// </summary>
        internal static Dictionary<string, object> Record(TraversalEdge e)
        {
            if (e == null) return null;
            var r = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["Kind"] = e.Kind.ToString(),
                ["HasSettledStart"] = true, ["HasSettledEnd"] = true,
                ["SettledStart"] = Vec(e.Entry), ["SettledEnd"] = Vec(e.Exit),
                ["RawStart"] = Vec(e.Entry), ["RawEnd"] = Vec(e.Exit),
                ["ApproachDirection"] = Vec(e.Axis),
                ["TraversalDuration"] = (double)e.LearnedDuration,
                ["NativeSuccessCount"] = 0.0, ["FailedExecutions"] = 0.0,
                ["PlayerValidated"] = false,
                ["CoreV2Rescue"] = true
            };
            if (!string.IsNullOrEmpty(e.ObstacleName))
                r["ObstacleFingerprint"] = new Dictionary<string, object>(StringComparer.Ordinal) { ["Name"] = e.ObstacleName };
            if (e.Vault != null)
                r["NativeVaultParameters"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["Strategy"] = e.Vault.Strategy, ["VaultingPoint"] = Vec(e.Vault.VaultingPoint),
                    ["VaultingHeight"] = (double)e.Vault.Height, ["VaultingLength"] = (double)e.Vault.Length,
                    ["BehindObstacleRatio"] = (double)e.Vault.BehindRatio, ["AbsoluteForwardVelocity"] = (double)e.Vault.ForwardVelocity,
                    ["DemonstratedVaultingSpeed"] = (double)e.Vault.DemonstratedSpeed
                };
            return r;
        }

        private static Dictionary<string, object> Vec(V3 v) => new Dictionary<string, object>(StringComparer.Ordinal) { ["x"] = (double)v.X, ["y"] = (double)v.Y, ["z"] = (double)v.Z };

        private static V3 Flat(V3 v, float y) => new V3(v.X, y, v.Z);

        private static float Or(float? v, float fallback) => v.HasValue && Finite(v.Value) ? v.Value : fallback;

        private static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
