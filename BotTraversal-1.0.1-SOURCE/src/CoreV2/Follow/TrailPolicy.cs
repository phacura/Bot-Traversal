#nullable disable
using System;
using System.Collections.Generic;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Follow
{
    /// <summary>RC172a: one breadcrumb of the leader (the legacy recorder's PlayerBreadcrumbNode, copied).</summary>
    internal struct TrailPoint
    {
        public int Seq;
        public V3 Pos;
        public bool OnNavMesh, Grounded;
        public float Pose, At;
    }

    /// <summary>RC172a: one demonstration of the leader (the legacy recorder's TraversalEpisodeMetadata, copied).</summary>
    internal sealed class TrailEpisode
    {
        public int EpisodeId, EdgeId, ChainId, StartSeq, EndSeq;
        public string Kind;
        public V3 RawStart, RawEnd, Entry, Exit;
        public bool HasSettledStart, HasSettledEnd;
        public float At;
        public bool Captured;   // RC188: Core v2's own recorder registered it (its span is the recorder's, CapturePolicy)
    }

    internal enum TrailAction { None, StopNearLeader, FollowLeader, Skip, Cross, Chase }

    /// <summary>What the follower does at a decision (RC172a TrailFollowPolicy).</summary>
    internal struct TrailInput
    {
        public bool AgentBusy, Suspended;
        public bool HasOwed, OwedUsable;
        public bool PlainComplete;
        public bool PlainKnown;   // RC172b2: the plain path to the leader was measured (also with nothing owed)
        public float PlainLength, TrailLength;
        public float LeaderPlanar, LeaderDy;
        public bool TeammateCrosses;   // RC173h: another follower crosses (or crossed) this demonstration
    }

    internal struct TrailDecision
    {
        public TrailAction Action;
        public string Reason;
    }

    internal enum ChainStep { Rejoin, Next, LaneBack }

    /// <summary>
    /// RC172a trail-first following (docs/CoreV2-RC172-DesignReview_zh-TW.md 3.1, 3.2). Pure rules, offline-tested:
    ///  - a cursor per follower: the newest breadcrumb its body has reached (1.5 m, 1 m height), never past the start
    ///    of a demonstration it still owes;
    ///  - owed demonstrations: the leader's demonstrations that end after the cursor;
    ///  - an owed demonstration is skipped when the plain NavMesh to the leader walks it without a long detour
    ///    (length &lt;= trail x 1.2 + 2 m, RC173i - was 1.3 x + 5 m: the legacy "ordinary NavMesh proves no action is needed");
    ///  - otherwise BT sends the follower to the demonstration's entry and the agent crosses it (Cross); one that cannot
    ///    be used (no edge, failed twice, held by the learning audit) gives the trail up and follows the leader with the
    ///    links (Chase);
    ///  - with nothing owed the follower follows the leader and stops within 5 m (the F12 "follow the player" test mode;
    ///    PIT 1.1.2's own rhythm: a decision every 1 - 2 s);
    ///  - after a crossing the next owed step within 2 m starts without handing the bot back (ChainStep.Next); a body
    ///    left off the NavMesh walks the trail on (LaneBack) to the NavMesh or to the next owed entry, whichever is first.
    /// </summary>
    internal static class TrailPolicy
    {
        internal const float CursorReachMetres = 1.5f, CursorReachVertical = 1.0f;
        // RC173i (raid 20261119-200217, ep 12): Chris took the plain NavMesh round of 21.8 m past a 15.6 m trail (40 % longer,
        // inside 1.3 x + 5 m = 25.3 m) and arrived long after the player - the user's "a teammate still takes the long way".
        // The plain way is taken only where it is at most 20 % + 2 m longer than the trail (still every skip of that raid
        // where the plain way was about as long or shorter: ep 12 Ghost 21.7 / 26.1, ep 25, 26, 28, 33).
        internal const float SkipRatio = 1.2f, SkipExtraMetres = 2f;
        internal const float ChainNextMetres = 2f, ChainNextVertical = 1.5f;
        internal const float StopNearLeaderMetres = 5f, StopNearLeaderVertical = 1.75f;
        internal const float DecisionMinSeconds = 1f, DecisionMaxSeconds = 2f;
        internal const int MaxFailuresPerEpisode = 2;

        // RC196 (raid 20261125-212139, the pipe and the window sill): after the Climb onto the pipe (episode 24, cursor 1623) a
        // 0.2 m DropDown on the pipe (episode 25, "inPlace") was retired as futile, which moves the cursor to its end (1633).
        // The lane back that followed started from that cursor, so the player's walk across the pipe (breadcrumbs 1624 -
        // 1632, the dip in it included) was gone: Ghost's lane ran straight from the body to breadcrumb 1634 and stopped in
        // the dip. A futile step is retired, the way to it is not: the lane back starts where the body walked to (the end
        // of the step it just crossed), not past a retired step it never walked.
        /// <summary>
        /// RC196: the trail point a chain step's lane back starts from: where the body walked to (the end of the step it just
        /// crossed) when futile retirements moved the cursor past it; the cursor otherwise (no walk noted, or not behind it).
        /// </summary>
        internal static int WalkedFrom(int cursor, int walkedTo) => walkedTo > 0 && walkedTo < cursor ? walkedTo : cursor;

        // RC196 (same raid, 516.1 s): Chris's DropDown #1000031 failed and was teleported (failure 1). In the same second the
        // trail gave him the step again, and the teleport's PIT hold cleared it before he moved: a second failure (abandoned),
        // the step was given up ("failedTwice") and Chris stood on the pipe for 21 s until the watchdog teleported him. One
        // failure counts once: a step taken again and given up without an attempt within a second of its failure is the
        // same failure.
        internal const float RepeatFailureSeconds = 1f;

        /// <summary>RC196: an abandoned re-take of the step that failed within <see cref="RepeatFailureSeconds"/> - not another failure.</summary>
        internal static bool RepeatOfFailure(bool attempted, bool sameEpisode, float sinceLastFailure)
            => !attempted && sameEpisode && !float.IsNaN(sinceLastFailure) && sinceLastFailure >= 0f && sinceLastFailure <= RepeatFailureSeconds;
        internal const float LaneBackMaxMetres = 15f;     // PublishPolicy.SpanPlausible(Walk)
        internal const int LaneBackMaxPoints = 24;        // WalkLane.MaxPoints
        internal const float LaneMinSpacingMetres = 0.3f;
        internal const float EpisodeKeepSeconds = 120f;   // demonstrations older than this are not read (the trail keeps 60 s)
        internal const int ChainOverlapBreadcrumbs = 2;

        internal static float Planar(V3 a, V3 b) => (a - b).PlanarLength;

        /// <summary>
        /// The newest breadcrumb (sequence above <paramref name="cursor"/>, at most <paramref name="cap"/>) within reach of
        /// the body, or the cursor when none is. Never goes back.
        /// </summary>
        internal static int AdvanceCursor(IList<TrailPoint> points, int cursor, V3 body, int cap)
        {
            int best = cursor;
            if (points == null) return best;
            for (int i = 0; i < points.Count; i++)
            {
                TrailPoint p = points[i];
                if (p.Seq <= best || p.Seq > cap) continue;
                if (Planar(p.Pos, body) <= CursorReachMetres && Math.Abs(p.Pos.Y - body.Y) <= CursorReachVertical) best = p.Seq;
            }
            return best;
        }

        /// <summary>An episode is owed when it ends after the cursor, has ended by the leader's newest breadcrumb and is not done.</summary>
        internal static bool Owed(TrailEpisode e, int cursor, int leaderSeq)
            => e != null && e.EndSeq > cursor && e.StartSeq <= leaderSeq && e.EndSeq <= leaderSeq && e.StartSeq > 0 && e.EndSeq >= e.StartSeq;

        /// <summary>Index of the first owed episode (smallest start), or -1.</summary>
        internal static int FirstOwed(IList<TrailEpisode> episodes, int cursor, int leaderSeq)
        {
            int best = -1;
            if (episodes == null) return best;
            for (int i = 0; i < episodes.Count; i++)
            {
                TrailEpisode e = episodes[i];
                if (!Owed(e, cursor, leaderSeq)) continue;
                if (best < 0 || e.StartSeq < episodes[best].StartSeq || (e.StartSeq == episodes[best].StartSeq && e.EpisodeId < episodes[best].EpisodeId)) best = i;
            }
            return best;
        }

        /// <summary>The next owed episode after <paramref name="afterSeq"/> (its start at or past it), or -1.</summary>
        internal static int NextOwedAfter(IList<TrailEpisode> episodes, int afterSeq, int leaderSeq, int excludeEpisode)
        {
            int best = -1;
            if (episodes == null) return best;
            for (int i = 0; i < episodes.Count; i++)
            {
                TrailEpisode e = episodes[i];
                // the recorder may start the next episode up to 2 breadcrumbs before the last one ended (TraversalChainImmediateMaxBreadcrumbGap)
                if (e.EpisodeId == excludeEpisode || !Owed(e, afterSeq, leaderSeq) || e.StartSeq < afterSeq - ChainOverlapBreadcrumbs) continue;
                if (best < 0 || e.StartSeq < episodes[best].StartSeq) best = i;
            }
            return best;
        }

        /// <summary>The cursor may not pass the start of the first owed episode (a breadcrumb on the far side of a wall is near).</summary>
        /// <summary>
        /// RC206 (raid 20261129-170302, 1084.1 s): where a Skip / Chase retires the trail - the newest breadcrumb, or just before
        /// the first breadcrumb of a demonstration the player is still in (openFrom; int.MaxValue: none), so that stretch is owed
        /// once it is registered. A chase retired the cursor 0.1 s before the walk through the small door and the drop behind
        /// it were registered; neither was owed and the follower walked the plain NavMesh's 220 m way round.
        /// </summary>
        internal static int RetireTo(int leaderSeq, int openFrom) => openFrom > 0 && openFrom <= leaderSeq ? Math.Max(0, openFrom - 1) : leaderSeq;

        internal static int CursorCap(IList<TrailEpisode> episodes, int cursor, int leaderSeq)
        {
            int i = FirstOwed(episodes, cursor, leaderSeq);
            return i < 0 ? leaderSeq : Math.Max(cursor, episodes[i].StartSeq);
        }

        /// <summary>Length of the trail from <paramref name="fromSeq"/> to <paramref name="toSeq"/> (straight segments between breadcrumbs).</summary>
        internal static float TrailLength(IList<TrailPoint> points, int fromSeq, int toSeq)
        {
            if (points == null) return 0f;
            float length = 0f;
            bool have = false;
            V3 last = default(V3);
            for (int i = 0; i < points.Count; i++)
            {
                TrailPoint p = points[i];
                if (p.Seq < fromSeq || p.Seq > toSeq) continue;
                if (have)
                {
                    V3 d = p.Pos - last;
                    length += (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                }
                last = p.Pos;
                have = true;
            }
            return length;
        }

        /// <summary>
        /// RC180 (raid 20261123-214610, 129.6 s): the player went up a box (a walk, a Climb, a drop). Chris, last in line, had
        /// cut a corner of the player's earlier wandering, so its trail cursor still sat 50 breadcrumbs back and the trail
        /// measured from it was 54.6 m; the plain NavMesh round to the player (44.2 m) fell inside that and Chris was handed back
        /// to PIT's plain follow: 44 m round the yard while the two others climbed (8.6 m from its body to the step). The trail
        /// way is the shorter of the trail from the cursor and the way over the owed step from where the body stands: the
        /// NavMesh walk to the step's start plus the trail from there to the player.
        /// </summary>
        internal static float TrailWay(float fromCursor, float viaStep)
            => Finite(viaStep) && viaStep >= 0f && (!Finite(fromCursor) || viaStep < fromCursor) ? viaStep : fromCursor;

        /// <summary>
        /// RC248: past the owed step the way to the player is the shorter of the breadcrumbs the player left and the NavMesh
        /// walk from where the step ends. While a follower is held (a fight, healing) the player walks on and turns about, so
        /// the breadcrumbs past the step grow long; measured along them the plain way round soon looks no longer than the way
        /// over the step and the step is skipped although the step is far shorter.
        /// </summary>
        internal static float RestPastStep(float alongTrail, float toStepEnd, float exitWalk)
            => Finite(toStepEnd) && Finite(exitWalk) && toStepEnd >= 0f && exitWalk >= 0f &&
               (!Finite(alongTrail) || toStepEnd + exitWalk < alongTrail) ? toStepEnd + exitWalk : alongTrail;

        /// <summary>RC248: the breadcrumbs after the step's end tried as the point the NavMesh walk to the player starts from.</summary>
        internal const int StepExitTries = 4;

        /// <summary>The plain NavMesh to the leader walks the owed stretch without a long detour.</summary>
        internal static bool ShouldSkip(bool plainComplete, float plainLength, float trailLength)
            => plainComplete && Finite(plainLength) && Finite(trailLength) && plainLength <= Math.Max(0f, trailLength) * SkipRatio + SkipExtraMetres;

        // ---------------- RC173h: teammates take the same way ----------------
        // Raid 20261119-172209 (Customs): in four of the owed demonstrations one follower crossed and the other took the plain
        // NavMesh round - 24 - 34 % longer than the trail, inside the solo rule (1.3 x + 5 m): Chris skipped #298 at 450.9 s
        // (45.0 m vs 33.5 m) while Ghost crossed it, Ghost skipped #300 at 711.4 s (39.0 / 31.4) and #303 at 739.5 s (19.6 /
        // 14.9) while Chris crossed them, Chris skipped Climb #321 at 1054.5 s (15.5 / 11.8) while Ghost climbed. Once a teammate
        // crosses a demonstration, the plain way is taken only where it is no longer than the trail + 1 m: the team stays
        // on one way, and a plain way that really is shorter (#228: 19.3 / 20.9) is still taken.
        internal const float TeammateSkipExtraMetres = 1f;

        /// <summary>A teammate crosses (or crossed) this demonstration and the plain way is longer than the trail + 1 m: cross too.</summary>
        internal static bool TeammateRefusesSkip(bool teammateCrosses, float plainLength, float trailLength)
            => teammateCrosses && Finite(plainLength) && Finite(trailLength) && plainLength > Math.Max(0f, trailLength) + TeammateSkipExtraMetres;

        /// <summary>
        /// RC173y rule 2 (raid 20261121-141132, WalkThrough #1000016 -> owed WalkThrough #217, 454 - 466 s): Ghost, Knight and
        /// Leon each found #217's staging point unreachable and chased the player over the links (#160, #190: up the stairs,
        /// about 13 m). Chris, last in line, came out of #1000016 1.4 - 3.2 s later with a longer trail behind it (21.8 m), so
        /// its plain NavMesh round (27.6 m) fell just inside trail x 1.2 + 2 m (28.2 m; Leon's 28.0 m had been just outside
        /// 27.6 m) and it was handed back to PIT's plain follow: 25 m round the lower yard, 4 s behind the others - the user's
        /// "the last teammate in line goes straight round the long way". A teammate that gave the plain way up for this
        /// demonstration - crossing it, holding it, or chasing over the links because it could not be used - is the team's
        /// way as much as a crossing is: the teammate rule (plain way only when it is no longer than the trail + 1 m) counts it.
        /// </summary>
        internal static bool TeammateTookLinks(bool holdsStep, bool crossed, bool chasedOverLinks) => holdsStep || crossed || chasedOverLinks;

        /// <summary>The skip rule with the teammate rule on top (TrailHost and Decide use it).</summary>
        internal static bool ShouldSkip(bool plainComplete, float plainLength, float trailLength, bool teammateCrosses)
            => ShouldSkip(plainComplete, plainLength, trailLength) && !TeammateRefusesSkip(teammateCrosses, plainLength, trailLength);

        /// <summary>
        /// RC173f: a held legacy record (the learning audit's stair DropDown or set-aside WalkThrough, or a record the legacy
        /// recorder disabled) is not crossed only where the plain NavMesh walks the stretch - that is what a hold means.
        /// Where the plain path is incomplete or a long detour, the player has just crossed it physically and the hold is
        /// contradicted: the trail crosses it (the step's own validation and the two-failure limit still apply).
        /// Raid 20261119-143334: the bridge DropDown #94 (25 native successes; the legacy recorder disabled its record when
        /// the player landed off the NavMesh) was held and both followers ran a 57.5 / 58.1 m detour instead of the 9.2 / 9.7 m
        /// trail; #303 / #302 the same (plain incomplete, 54 m, 57.4 m); raids 20261119-111236 and 20261118-230254 likewise.
        /// </summary>
        internal static bool HoldRefuses(bool held, bool plainComplete, float plainLength, float trailLength)
            => held && plainComplete && Finite(plainLength) && Finite(trailLength) &&
               plainLength <= Math.Max(0f, trailLength) * HoldSkipRatio + HoldSkipExtraMetres;

        /// <summary>
        /// RC173i: a held record keeps the RC173f bound (trail x 1.3 + 5 m) - the tighter skip rule for owed demonstrations
        /// must not make the followers cross a record the learning audit holds (stair DropDowns, set-aside WalkThroughs).
        /// </summary>
        internal const float HoldSkipRatio = 1.3f, HoldSkipExtraMetres = 5f;

        internal static TrailDecision Decide(in TrailInput i)
        {
            if (i.AgentBusy) return D(TrailAction.None, "agentBusy");
            if (i.Suspended) return D(TrailAction.None, "suspended");
            if (i.HasOwed)
            {
                if (ShouldSkip(i.PlainComplete, i.PlainLength, i.TrailLength, i.TeammateCrosses)) return D(TrailAction.Skip, "plainNavMeshWalks");
                if (!i.OwedUsable) return D(TrailAction.Chase, "owedUnusable");
                return D(TrailAction.Cross, "owed");
            }
            if (Finite(i.LeaderPlanar) && i.LeaderPlanar <= StopNearLeaderMetres && Math.Abs(i.LeaderDy) <= StopNearLeaderVertical)
                return D(TrailAction.StopNearLeader, "nearLeader");
            // RC172b2 (raid 20261117-150620: 10 of 15 teleports had nothing owed and only a partial plain path to the player):
            // the plain NavMesh does not reach the player, so PIT's own follow cannot either - the links take the bot on
            if (i.PlainKnown && !i.PlainComplete) return D(TrailAction.Chase, "plainPartial");
            return D(TrailAction.FollowLeader, "leaderAway");
        }

        /// <summary>
        /// RC172b2: the point <paramref name="metres"/> before the end of a corner path (the hand-back route stops short of
        /// the player, as PIT's formation does). The start corner when the path is shorter; null without corners.
        /// </summary>
        internal static V3? PointBeforeEnd(IList<V3> corners, float metres)
        {
            if (corners == null || corners.Count == 0) return null;
            if (corners.Count == 1 || !Finite(metres) || metres <= 0f) return corners[corners.Count - 1];
            float left = metres;
            for (int i = corners.Count - 1; i > 0; i--)
            {
                V3 b = corners[i], a = corners[i - 1];
                V3 d = a - b;
                float len = (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                if (len >= left && len > 1e-4f) return b + d * (left / len);
                left -= len;
            }
            return corners[0];
        }

        /// <summary>
        /// After a crossing held by the trail: go on to the next owed step without handing back (it starts within 2 m), walk
        /// the trail on while the body stands off the NavMesh (to the NavMesh or the next entry), or rejoin.
        /// </summary>
        internal static ChainStep AfterCrossing(bool bodyOnNavMesh, bool hasNext, float nextPlanar, float nextDy)
        {
            // a next entry further away is reached along the trail first (LaneBack stops at it), never in a straight line
            if (hasNext && Finite(nextPlanar) && nextPlanar <= ChainNextMetres && Math.Abs(nextDy) <= ChainNextVertical) return ChainStep.Next;
            if (!bodyOnNavMesh) return ChainStep.LaneBack;
            return ChainStep.Rejoin;
        }

        /// <summary>
        /// The breadcrumbs after <paramref name="fromSeq"/> up to the first one that is on the NavMesh and grounded (included),
        /// or up to <paramref name="stopSeq"/> (the next owed entry). Points nearer than 0.3 m to the last are the same point.
        /// False when no such end is found within 15 m of trail (a Walk link's plausible span).
        /// </summary>
        internal static bool LaneBack(IList<TrailPoint> points, V3 body, int fromSeq, int stopSeq, List<V3> into, out int endSeq)
            => LaneBack(points, body, fromSeq, stopSeq, into, out endSeq, out _);

        /// <summary>
        /// RC172c3: as above, then the breadcrumbs the body already stands past are dropped (<see cref="DropPassed"/>);
        /// <paramref name="dropped"/> counts them.
        /// </summary>
        internal static bool LaneBack(IList<TrailPoint> points, V3 body, int fromSeq, int stopSeq, List<V3> into, out int endSeq, out int dropped)
        {
            dropped = 0;
            if (!LaneBackRaw(points, body, fromSeq, stopSeq, into, out endSeq)) return false;
            dropped = DropPassed(into);
            return true;
        }

        /// <summary>
        /// RC200 (raid 20261126-231248, Interchange, 2581 - 2596 s): the player ran down a rubble slope the plain NavMesh does
        /// not join (two short hops in the air, neither a drop nor a walk the recorder keeps) and dropped off its end (episode
        /// 20). The DropDown's staging point was unreachable from Ghost's side of the gap, so the trail chased the player, the
        /// chase ran a partial path to the gap's edge and stopped, and the watchdog teleported Ghost 8 s later. A step whose
        /// staging point the body cannot walk to is approached along the player's own breadcrumbs instead: back from the
        /// step's start (at most 15 m of trail, no gap over 3 m between breadcrumbs, never back past the end of another
        /// demonstration) to the first breadcrumb the plain NavMesh reaches from the body (one check per 0.75 m, at most 10),
        /// then that stretch forward to the step's staging point, walked as a lane. False when no breadcrumb qualifies.
        /// </summary>
        internal const float ApproachLaneMaxMetres = 15f, ApproachLaneMaxGapMetres = 3f, ApproachLaneCheckSpacingMetres = 0.75f;
        internal const int ApproachLaneMaxChecks = 10, ApproachLaneMaxPoints = 48;

        internal static bool ApproachLane(IList<TrailPoint> points, IList<TrailEpisode> episodes, TrailEpisode step, V3 staging,
                                          Func<V3, bool> reaches, List<V3> into, out int fromSeq, out int checks)
        {
            fromSeq = -1; checks = 0;
            into?.Clear();
            if (points == null || step == null || reaches == null || into == null) return false;
            int k = -1;
            for (int i = points.Count - 1; i >= 0; i--) if (points[i].Seq <= step.StartSeq) { k = i; break; }
            if (k < 1) return false;
            int floor = ApproachFloor(episodes, step);
            float walked = 0f, sinceCheck = float.PositiveInfinity;
            int start = -1;
            for (int i = k - 1; i >= 0; i--)
            {
                TrailPoint p = points[i];
                if (p.Seq < floor) break;
                float seg = Planar(p.Pos, points[i + 1].Pos);
                if (!Finite(seg) || seg > ApproachLaneMaxGapMetres) break;
                walked += seg; sinceCheck += seg;
                if (walked > ApproachLaneMaxMetres) break;
                if (sinceCheck < ApproachLaneCheckSpacingMetres) continue;
                if (checks >= ApproachLaneMaxChecks) break;
                checks++; sinceCheck = 0f;
                if (reaches(p.Pos)) { start = i; break; }
            }
            if (start < 0) return false;
            V3 last = points[start].Pos;
            into.Add(last);
            for (int i = start + 1; i <= k; i++)
            {
                V3 pos = points[i].Pos;
                float d = Planar(pos, last);
                if (d < LaneMinSpacingMetres && i < k) continue;
                if (d < 1e-3f) continue;
                into.Add(pos); last = pos;
            }
            // the lane ends at the staging point itself (a breadcrumb nearer than 0.3 m to it gives way)
            float toStaging = Planar(staging, last);
            if (toStaging >= LaneMinSpacingMetres || into.Count < 2) { if (toStaging >= 1e-3f) into.Add(staging); }
            else into[into.Count - 1] = staging;
            fromSeq = points[start].Seq;
            return into.Count >= 2 && into.Count <= ApproachLaneMaxPoints;
        }

        /// <summary>RC200: the approach lane never starts before the end of another demonstration ending at or before the step's start.</summary>
        internal static int ApproachFloor(IList<TrailEpisode> episodes, TrailEpisode step)
        {
            int floor = 0;
            if (episodes == null || step == null) return floor;
            foreach (TrailEpisode e in episodes)
                if (e != null && e.EpisodeId != step.EpisodeId && e.EndSeq <= step.StartSeq && e.EndSeq > floor) floor = e.EndSeq;
            return floor;
        }

        /// <summary>
        /// RC172c3 (raid 20261118-100447, the second box): {body, p1, p2, ...}: while the body is no farther from p2 than p1
        /// is, it already stands past p1 and p1 goes. The Climb onto the box top landed 0.3 m beyond the player's next
        /// breadcrumb, so the lane back ran body -> 0.32 m back -> on, and both followers turned around on the box top.
        /// At least the body and one point stay. Returns how many points went.
        /// </summary>
        internal static int DropPassed(List<V3> into)
        {
            int n = 0;
            while (into != null && into.Count >= 3 && Planar(into[0], into[2]) <= Planar(into[1], into[2]))
            {
                into.RemoveAt(1);
                n++;
            }
            return n;
        }

        private static bool LaneBackRaw(IList<TrailPoint> points, V3 body, int fromSeq, int stopSeq, List<V3> into, out int endSeq)
        {
            into.Clear();
            endSeq = fromSeq;
            if (points == null) return false;
            into.Add(body);
            float walked = 0f;
            V3 last = body;
            for (int i = 0; i < points.Count; i++)
            {
                TrailPoint p = points[i];
                if (p.Seq <= fromSeq) continue;
                float step = Planar(p.Pos, last);
                bool end = (p.OnNavMesh && p.Grounded) || (stopSeq > 0 && p.Seq >= stopSeq);
                if (step >= LaneMinSpacingMetres || end)
                {
                    walked += step;
                    if (walked > LaneBackMaxMetres) return false;
                    if (step >= 1e-3f) into.Add(p.Pos);
                    last = p.Pos;
                }
                endSeq = p.Seq;
                if (end) return into.Count >= 2 && into.Count <= LaneBackMaxPoints + 1;
            }
            return false;
        }

        /// <summary>RC193b: a span rule ("inPlace" / "noRise") that the plain NavMesh decides (PlainJoins is asked only for these).</summary>
        internal static bool SpanRule(string why) => why == "inPlace" || why == "noRise";

        /// <summary>RC193b: the plain NavMesh join of two ends: both sampled near the ends, then a complete path that is no gap (OnMeshGap).</summary>
        internal static int PlainJoins(bool endsOnNavMesh, bool complete, float plainLength, float straight)
        {
            if (!endsOnNavMesh || !Finite(straight)) return PlainJoinUnknown;
            return OnMeshGap(complete, plainLength, straight) ? PlainJoinNo : PlainJoinYes;
        }

        internal const float RunInMaxMetres = 5f;   // RC193a

        /// <summary>
        /// RC193a: the pose a demonstration is crossed at - the lowest of its breadcrumbs; a Drop's off-NavMesh run-in counts
        /// too (RunInStartSeq: the bot walks the player's way to the ledge).
        /// </summary>
        internal static float DemoPose(IList<TrailPoint> points, TrailEpisode ep)
        {
            if (ep == null) return Agent.PosturePolicy.Standing;
            bool drop = PublishPolicy.ClassOf(LegacyLearningImporter.ParseKind(ep.Kind)) == EdgeClass.Drop;
            return LowestPose(points, drop ? RunInStartSeq(points, ep.StartSeq) : ep.StartSeq, ep.EndSeq);
        }

        /// <summary>
        /// RC193a: the first breadcrumb of the off-NavMesh walk that led into a demonstration (the player's way to its start
        /// the bot walks too): back from <paramref name="startSeq"/> while the breadcrumbs stand off the NavMesh (or in the
        /// air), at most 5 m; the last breadcrumb on the NavMesh before them is included. <paramref name="startSeq"/> itself
        /// when the breadcrumb before it stands on the NavMesh.
        /// </summary>
        internal static int RunInStartSeq(IList<TrailPoint> points, int startSeq)
        {
            if (points == null) return startSeq;
            int at = -1;
            for (int i = points.Count - 1; i >= 0; i--) if (points[i].Seq <= startSeq) { at = i; break; }
            if (at < 0) return startSeq;
            int first = points[at].Seq;
            float walked = 0f;
            for (int i = at - 1; i >= 0; i--)
            {
                walked += Planar(points[i].Pos, points[i + 1].Pos);
                if (!Finite(walked) || walked > RunInMaxMetres) break;
                first = points[i].Seq;
                if (points[i].OnNavMesh && points[i].Grounded) break;
            }
            return first;
        }

        // ---------------- RC195: a temporary Drop's run-in walks the player's breadcrumbs ----------------
        // Raid 20261125-164829 (the player climbed onto a pipe, walked along it and dropped onto a window ledge, four times):
        // between the climb's top and the ledge the pipe has a gap 0.15 - 0.3 m deep. The player stepped over it standing,
        // on one line along the pipe, and crouched just after it (breadcrumbs 549 - 553, 430 - 431, 792 - 793). The Drop
        // executor ran the straight line from the staging point to the settle point, crouched from the staging point on:
        // bodies that started 0.4 - 0.6 m to the side cut across the gap diagonally, and crouched bodies fell into it
        // (seven failures at the same spot, fellShort / executeTimeout; the player fell in once crouched as well). Now the
        // run-in is the player's own way (the breadcrumbs from where the staging point joins them to the entry), walked
        // with the Walk lane's rules (LaneFollower: the body reaches the start first when it stands off the line), and a
        // crouched Drop goes down where the player's last crouched stretch began.
        internal const float RunInJoinMetres = 0.6f;

        /// <summary>
        /// RC195: the breadcrumbs a temporary Drop's run-in walks - back from <paramref name="startSeq"/> (at most RunInMaxMetres
        /// walked) to the breadcrumb nearest the staging point within 0.6 m and ReachVertical (the join, left out; the later one
        /// of equals), then forward to the entry. Null when no breadcrumb joins the staging point or the staging point stands
        /// at the entry.
        /// </summary>
        internal static List<TrailPoint> DropRunIn(IList<TrailPoint> points, int startSeq, V3 staging)
        {
            if (points == null || !Finite(staging.X) || !Finite(staging.Y) || !Finite(staging.Z)) return null;
            int at = -1;
            for (int i = points.Count - 1; i >= 0; i--) if (points[i].Seq <= startSeq) { at = i; break; }
            if (at < 0) return null;
            float walked = 0f, best = float.PositiveInfinity;
            int join = -1;
            for (int i = at; i >= 0; i--)
            {
                if (i < at)
                {
                    walked += Planar(points[i].Pos, points[i + 1].Pos);
                    if (!Finite(walked) || walked > RunInMaxMetres) break;
                }
                float d = Planar(points[i].Pos, staging);
                if (d <= RunInJoinMetres && d < best && Math.Abs(points[i].Pos.Y - staging.Y) <= ReachVertical) { join = i; best = d; }
            }
            if (join < 0 || join >= at) return null;
            var run = new List<TrailPoint>(at - join);
            for (int i = join + 1; i <= at; i++) run.Add(points[i]);
            return run;
        }

        // RC195: a chain step starts at the body (the climb's top) and joins the breadcrumbs early; between there and the entry
        // the player once went into the gap, back out and on again (breadcrumbs 412 - 429). A stretch that leaves a point and
        // comes back within 0.4 m of it on the same level, after walking at least 0.6 m more than the gap between them, is the
        // player's detour: the run-in goes straight from the point to where the player came back.
        internal const float LoopJoinMetres = 0.4f, LoopRise = 0.3f, LoopMinDetour = 0.6f;

        /// <summary>
        /// RC195: the points without the detours (each point goes on to the latest later point within LoopJoinMetres and
        /// LoopRise of it whose way round was LoopMinDetour longer than the gap). The first and last points are kept.
        /// </summary>
        internal static List<V3> CutLoops(IList<V3> pts, out int cut)
        {
            cut = 0;
            if (pts == null) return null;
            if (pts.Count < 3) return new List<V3>(pts);
            int n = pts.Count;
            var arc = new float[n];
            for (int k = 1; k < n; k++) arc[k] = arc[k - 1] + Planar(pts[k - 1], pts[k]);
            var kept = new List<V3>(n);
            int i = 0;
            for (int guard = 0; guard < n; guard++)
            {
                kept.Add(pts[i]);
                if (i >= n - 1) break;
                int next = i + 1;
                for (int j = n - 1; j > i + 1; j--)
                {
                    float d = Planar(pts[i], pts[j]);
                    if (Finite(d) && d <= LoopJoinMetres && Math.Abs(pts[j].Y - pts[i].Y) <= LoopRise && arc[j] - arc[i] >= d + LoopMinDetour)
                    {
                        next = j; cut += j - i - 1;
                        break;
                    }
                }
                i = next;
            }
            return kept;
        }

        /// <summary>
        /// RC195: the run-in's lane points after the staging point: the breadcrumbs, then the entry (when it is not the last
        /// breadcrumb), without the player's detours (CutLoops) and step-back vertices (LanePolicy.DropBacktracks), both on
        /// staging, points, entry. Null when none are left.
        /// </summary>
        internal static List<V3> RunInLane(V3 staging, IList<TrailPoint> runIn, V3 entry)
        {
            if (runIn == null || runIn.Count == 0) return null;
            var way = new List<V3>(runIn.Count + 2) { staging };
            foreach (TrailPoint p in runIn) way.Add(p.Pos);
            V3 last = runIn[runIn.Count - 1].Pos;
            if (Finite(entry.X) && Finite(entry.Z) && Planar(last, entry) > Agent.LanePolicy.MinSpacingMetres) way.Add(entry);
            way = CutLoops(way, out _);
            var pts = new List<float[]>(way.Count);
            foreach (V3 p in way) pts.Add(new[] { p.X, p.Y, p.Z });
            pts = Agent.LanePolicy.DropBacktracks(pts, out _);
            if (pts == null || pts.Count < 2) return null;
            var lane = new List<V3>(pts.Count - 1);
            for (int i = 1; i < pts.Count; i++) lane.Add(new V3(pts[i][0], pts[i][1], pts[i][2]));
            return lane;
        }

        /// <summary>
        /// RC195: where a crouched Drop goes down on its run-in: the first breadcrumb of the player's last crouched stretch
        /// (0: crouched all the way - from the staging point, as before; the last index when the player was still standing at
        /// the entry - the crouch came on the drop itself). -1 without a run-in.
        /// </summary>
        internal static int CrouchFrom(IList<TrailPoint> runIn)
        {
            if (runIn == null || runIn.Count == 0) return -1;
            int k = runIn.Count;
            while (k > 0 && Agent.PosturePolicy.Crouched(Agent.PosturePolicy.Normalize(runIn[k - 1].Pose))) k--;
            return k >= runIn.Count ? runIn.Count - 1 : k;
        }

        /// <summary>The lowest pose along a demonstration's breadcrumbs (a crouch passage is walked at its lowest pose).</summary>
        internal static float LowestPose(IList<TrailPoint> points, int fromSeq, int toSeq)
        {
            float pose = 1f;
            if (points == null) return pose;
            for (int i = 0; i < points.Count; i++)
            {
                TrailPoint p = points[i];
                if (p.Seq < fromSeq || p.Seq > toSeq || !Finite(p.Pose) || p.Pose < 0f || p.Pose > 1f) continue;
                if (p.Pose < pose) pose = p.Pose;
            }
            return pose;
        }

        /// <summary>A decision interval in [1, 2] s from a 0..1 value (PIT 1.1.2 FollowAction decides every 1 - 2 s).</summary>
        internal static float DecisionInterval(float unit)
        {
            float u = Finite(unit) ? Math.Max(0f, Math.Min(1f, unit)) : 0.5f;
            return DecisionMinSeconds + (DecisionMaxSeconds - DecisionMinSeconds) * u;
        }

        // ---------------- RC172a2 (raid 20261117-104951) ----------------

        internal const float ReachMetres = 1.0f, ReachVertical = 0.6f;
        internal const float LeaderOnNavMeshVertical = 0.5f;
        internal const int StandInMaxPoints = 40;
        internal const int ChainHeadMaxSteps = 4;
        internal const float ArrivedMetres = 1.5f, ArrivedVertical = 1.0f;

        /// <summary>
        /// The plain NavMesh reaches the target only where the point the query snapped the target to is the target itself
        /// (within 1 m, 0.6 m height). With the player on top of the box the target snapped 1.1 m down to the ground, the
        /// path counted as complete and the box's first Climb was skipped (793 s).
        /// </summary>
        internal static bool Reaches(float snappedPlanar, float snappedDy)
            => Finite(snappedPlanar) && Finite(snappedDy) && snappedPlanar <= ReachMetres && Math.Abs(snappedDy) <= ReachVertical;

        /// <summary>
        /// Where a follower walks to while the player stands off the NavMesh (on a box, inside the van): the newest
        /// breadcrumb on the NavMesh and grounded, among the last 40; -1 when none. The player inside the van snapped to
        /// the van's roof and the followers climbed it (601 s, 610 s).
        /// </summary>
        internal static int LeaderStandIn(IList<TrailPoint> points)
        {
            if (points == null) return -1;
            int stop = Math.Max(0, points.Count - StandInMaxPoints);
            for (int i = points.Count - 1; i >= stop; i--)
                if (points[i].OnNavMesh && points[i].Grounded) return i;
            return -1;
        }

        /// <summary>
        /// The first step of the chain an owed demonstration belongs to: while its entry is off the NavMesh, the earlier
        /// demonstration that ends at that entry (within 2 m, 1.5 m height; ending at most 2 breadcrumbs after this one
        /// starts) - at most 4 steps back. The box's second Climb was staged on the ground below its entry (795 s).
        /// </summary>
        internal static int ChainHead(IList<TrailEpisode> episodes, int index, Func<TrailEpisode, bool> entryOffNavMesh)
            => ChainHead(episodes, index, entryOffNavMesh, null);

        /// <summary>
        /// RC186 (raid 20261124-163528, the double plank): the same, but an earlier step leads into this one only while the
        /// player stayed there in between (<see cref="LeftBetween"/>). The player walked down the plank, around on the ground
        /// and up again 90 breadcrumbs later: the walk down ended where the walk up began, so it was taken for the chain head
        /// and the followers walked 60 m round to the top to come down the plank (354 s). With the footprint (null: as before).
        /// </summary>
        internal static int ChainHead(IList<TrailEpisode> episodes, int index, Func<TrailEpisode, bool> entryOffNavMesh, IList<TrailPoint> points)
        {
            if (episodes == null || index < 0 || index >= episodes.Count || entryOffNavMesh == null) return index;
            int head = index;
            for (int step = 0; step < ChainHeadMaxSteps; step++)
            {
                TrailEpisode e = episodes[head];
                if (!entryOffNavMesh(e)) break;
                int best = -1;
                for (int j = 0; j < episodes.Count; j++)
                {
                    TrailEpisode p = episodes[j];
                    if (j == head || p.StartSeq >= e.StartSeq || p.EndSeq > e.StartSeq + ChainOverlapBreadcrumbs) continue;
                    if (Planar(p.Exit, e.Entry) > ChainNextMetres || Math.Abs(p.Exit.Y - e.Entry.Y) > ChainNextVertical) continue;
                    if (LeftBetween(points, p, e)) continue;   // RC186
                    if (best < 0 || p.EndSeq > episodes[best].EndSeq) best = j;
                }
                if (best < 0) break;
                head = best;
            }
            return head;
        }

        /// <summary>
        /// RC204 (Interchange raid 20261129-134933, 810 s): a chase moved the cursor to the player's newest breadcrumb 60 ms
        /// before the step there (a short walk onto a ledge) was captured, so that step lay behind the cursor and the next one
        /// (a drop staged on the ledge) was owed; its staging point was out of reach from the ground and the follower ran the
        /// 188 m plain way round. The step that leads into an owed one - ending at its entry (2 m, 1.5 m height), at most 2
        /// breadcrumbs after it starts, with the player staying between them (LeftBetween) - is that step's way in; -1 for none.
        /// </summary>
        internal static int StepBefore(IList<TrailEpisode> episodes, int index, IList<TrailPoint> points)
        {
            if (episodes == null || index < 0 || index >= episodes.Count) return -1;
            TrailEpisode e = episodes[index];
            int best = -1;
            for (int j = 0; j < episodes.Count; j++)
            {
                TrailEpisode p = episodes[j];
                if (j == index || p == null || p.StartSeq >= e.StartSeq || p.EndSeq > e.StartSeq + ChainOverlapBreadcrumbs) continue;
                if (Planar(p.Exit, e.Entry) > ChainNextMetres || Math.Abs(p.Exit.Y - e.Entry.Y) > ChainNextVertical) continue;
                if (LeftBetween(points, p, e)) continue;
                if (best < 0 || p.EndSeq > episodes[best].EndSeq) best = j;
            }
            return best;
        }

        /// <summary>
        /// RC186: the player left between an earlier step and this one - a breadcrumb between them (more than 2 apart) is on
        /// the plain NavMesh, grounded, and over 2 m from both the earlier step's exit and this one's entry; or the stretch
        /// between them is no longer kept (older than the footprint). On a box top between two Climbs the player stays off
        /// the NavMesh, so the box keeps its chain head. False without the footprint.
        /// </summary>
        internal static bool LeftBetween(IList<TrailPoint> points, TrailEpisode before, TrailEpisode next)
        {
            if (points == null || before == null || next == null) return false;
            if (next.StartSeq - before.EndSeq <= ChainOverlapBreadcrumbs) return false;
            if (points.Count == 0 || points[0].Seq > before.EndSeq + 1) return true;
            foreach (TrailPoint q in points)
            {
                if (q.Seq <= before.EndSeq || q.Seq >= next.StartSeq) continue;
                if (q.OnNavMesh && q.Grounded && Planar(q.Pos, before.Exit) > ChainNextMetres && Planar(q.Pos, next.Entry) > ChainNextMetres) return true;
            }
            return false;
        }

        // ---------------- RC173k: Walk steps the body already stands past ----------------
        // Raid 20261119-230430 (183.6 s, Ghost, the wagon): after WalkThrough #197 the body stood on the wagon floor 0.5 m
        // from Vault #126's start (same height). The trail still owed the 0.64 m PhysicalCorridor the player had walked up
        // onto that floor just before the Vault: the body walked down off the floor to that step's entry, round and up again
        // (turned 321 degrees), then started the Vault from the side (lead-in, a 1.73 m back-step, 683 degrees in all). A Walk
        // step only joins its start to the next step's start; a body already standing at that later start (0.6 m, 0.35 m
        // height, the NavMesh open between) has done it. Vault / Climb / Jump / Drop steps are never passed over this way.
        // RC173l (raid 20261120-104816, 452 - 462 s): the player extracted; the game moved the player 500 m straight up (y 499.6)
        // over the spot where the player stood. Both followers chased the stand-in (the newest breadcrumb on the NavMesh) and
        // yielded to each other there for 10 s (two circling windows). A leader this far from the ground it last stood on
        // is off the map: nothing is chased, the followers stop.
        internal const float LeaderOffMapMetres = 50f;

        /// <summary>RC173l: the leader is more than 50 m above or below the ground it last stood on (the newest breadcrumb on the NavMesh).</summary>
        internal static bool LeaderOffMap(float leaderY, float groundY)
            => Finite(leaderY) && Finite(groundY) && Math.Abs(leaderY - groundY) > LeaderOffMapMetres;

        internal const float LaterStartMetres = 0.6f, LaterStartVertical = 0.35f;

        internal static V3 StartOf(TrailEpisode e) => e.HasSettledStart ? e.Entry : e.RawStart;
        internal static V3 EndOf(TrailEpisode e) => e.HasSettledEnd ? e.Exit : e.RawEnd;

        /// <summary>
        /// RC173k: the index of a later step whose start the body already stands at, when every step from
        /// <paramref name="index"/> up to it is a Walk step (<paramref name="walkStep"/>) and each starts where the one before
        /// ended (2 m, 1.5 m height) - at most 4 steps on, started by the leader. <paramref name="cursorTo"/>: the end of the
        /// last Walk step passed over. -1 when the body is not at such a start. <paramref name="clear"/> (null: open) says the
        /// way from the body to that start is open.
        /// </summary>
        internal static int StandsAtLaterStart(IList<TrailEpisode> episodes, int index, V3 body, int leaderSeq,
                                               Func<TrailEpisode, bool> walkStep, Func<V3, V3, bool> clear, out int cursorTo)
        {
            cursorTo = -1;
            if (episodes == null || index < 0 || index >= episodes.Count || walkStep == null || !Finite(body.X) || !Finite(body.Y) || !Finite(body.Z)) return -1;
            int cur = index;
            for (int step = 0; step < ChainHeadMaxSteps; step++)
            {
                TrailEpisode c = episodes[cur];
                if (c == null || !walkStep(c)) return -1;
                int nx = -1;
                for (int j = 0; j < episodes.Count; j++)
                {
                    TrailEpisode e = episodes[j];
                    if (j == cur || e == null || e.StartSeq <= c.StartSeq || e.StartSeq < c.EndSeq - ChainOverlapBreadcrumbs || e.StartSeq > leaderSeq) continue;
                    if (nx < 0 || e.StartSeq < episodes[nx].StartSeq) nx = j;
                }
                if (nx < 0) return -1;
                TrailEpisode n = episodes[nx];
                V3 end = EndOf(c), start = StartOf(n);
                if (Planar(end, start) > ChainNextMetres || Math.Abs(end.Y - start.Y) > ChainNextVertical) return -1;
                if (Planar(start, body) <= LaterStartMetres && Math.Abs(start.Y - body.Y) <= LaterStartVertical && (clear == null || clear(body, start)))
                {
                    cursorTo = c.EndSeq;
                    return nx;
                }
                cur = nx;
            }
            return -1;
        }

        internal const float ChainLandMetres = 1.5f, ChainLandVertical = 1.0f;   // RC173g: ChainLandVertical no longer used by AtEnd (ChainLandAbove / ChainLandBelow)
        // RC173g (raid 20261119-155349, 246.7 / 248.6 s): after the corridor up to the pipe both followers stood 0.72 m BELOW
        // the end of the next step, Climb #4, and were taken as landed there: the Climb was skipped and the DropDown from the
        // pipe top was issued from the ground (noProgress, teleport). A step whose end lies above the body is not done.
        // The other way round (260.8 s): Ghost stood on the pipe top 0.96 m above the DropDown's landing and that DropDown
        // was taken as done. A body this far above a step's end has not landed there either. The RC173e landings sat within
        // 0.02 - 0.21 m of the end.
        internal const float ChainLandBelow = 0.4f, ChainLandAbove = 0.5f;

        /// <summary>
        /// RC173e: the latest later step of the same demonstrated chain (same chain id, ending after the crossed one, at most 4
        /// steps on) whose end the body already stands at (within 1.5 m, 1 m height), or -1. Raid 20261119-111236 (the bridge):
        /// the followers fell past DropDown #94's ledge to where the player's second DropDown ended; the trail then sent them
        /// back up to the WalkThrough's entry in between (3334 - 3341 s, walls head-on, one teleport).
        /// </summary>
        internal static int ChainLandedAt(IList<TrailEpisode> episodes, int crossedIndex, V3 body)
        {
            if (episodes == null || crossedIndex < 0 || crossedIndex >= episodes.Count || !Finite(body.X) || !Finite(body.Y) || !Finite(body.Z)) return -1;
            TrailEpisode c = episodes[crossedIndex];
            if (c == null || c.ChainId <= 0) return -1;
            int best = -1;
            for (int j = 0; j < episodes.Count; j++)
            {
                TrailEpisode e = episodes[j];
                if (j == crossedIndex || e == null || e.ChainId != c.ChainId || e.EndSeq <= c.EndSeq) continue;
                if (StepsBetween(episodes, c, e) > ChainHeadMaxSteps) continue;
                bool atEnd = AtEnd(e.RawEnd, body) || (e.HasSettledEnd && AtEnd(e.Exit, body));
                if (!atEnd) continue;
                if (best < 0 || e.EndSeq > episodes[best].EndSeq) best = j;
            }
            return best;
        }

        private static bool AtEnd(V3 end, V3 body)
            => Finite(end.X) && Finite(end.Y) && Finite(end.Z) && Planar(end, body) <= ChainLandMetres &&
               body.Y - end.Y <= ChainLandAbove && end.Y - body.Y <= ChainLandBelow;   // RC173g: at the step's end's height

        /// <summary>How many steps of the chain end after <paramref name="from"/> and no later than <paramref name="to"/>.</summary>
        private static int StepsBetween(IList<TrailEpisode> episodes, TrailEpisode from, TrailEpisode to)
        {
            int n = 0;
            foreach (TrailEpisode e in episodes)
                if (e != null && e.ChainId == from.ChainId && e.EndSeq > from.EndSeq && e.EndSeq <= to.EndSeq) n++;
            return n;
        }

        /// <summary>A follower at its walk target (within 1.5 m, 1 m height) waits there; it is not stuck.</summary>
        /// <summary>RC172b2: within the stop distance of the leader (no plain-path check needed there).</summary>
        internal static bool NearLeader(float planar, float dy) => Finite(planar) && Finite(dy) && planar <= StopNearLeaderMetres && Math.Abs(dy) <= StopNearLeaderVertical;

        internal static bool Arrived(float planar, float dy) => Finite(planar) && Finite(dy) && planar <= ArrivedMetres && Math.Abs(dy) <= ArrivedVertical;

        // ---------------- RC172a3: demonstrations that went nowhere, crossings the route made (raid 20261117-125731) ----------------

        internal const float FutileSpanMetres = 0.5f, FutileSpanVertical = 0.5f, ClimbMinRise = 0.4f;
        internal const float RoundTripMetres = 1.0f, RoundTripVertical = 0.6f;
        // RC176a: the second demonstration must point back against the first (planar cosine of the two spans at most -0.5).
        // The recorder may register one short crossing twice in the same direction (two records of the same passage, the
        // second starting a few breadcrumbs earlier); start and end then lie within the round-trip reach of each other, and
        // without the direction both were retired as a round trip: every follower took the plain way round instead, and one
        // that met the plain way's dead end stalled until the watchdog moved it. Spans shorter than 0.1 m have no direction.
        internal const float RoundTripMaxCos = -0.5f, RoundTripMinSpan = 0.1f;

        // ---------------- RC176a: the leader walked the NavMesh, the plain way is far longer (diagnostics) ----------------
        // Raid 20261122-213046: the player walked up a narrow ramp, over a raised top and down again, every breadcrumb sampled
        // on the NavMesh, so no demonstration was registered; the plain path to the player was 120 - 133 m for a 6 - 15 m walk and
        // every follower went round, both ways. Either the NavMesh does not join there (two pieces that do not connect) or an
        // area cost steers the path round. The trail now says where and which.
        internal const float OnMeshDetourRatio = 3f, OnMeshDetourExtraMetres = 10f;
        internal const float OnMeshGapRatio = 3f, OnMeshGapExtraMetres = 5f;
        internal const float OnMeshDetourLogSeconds = 15f;
        internal const int OnMeshGapMaxPairs = 48;

        /// <summary>RC176a: nothing owed, the plain way to the leader is complete but over 3 x the trail + 10 m.</summary>
        internal static bool OnMeshDetour(bool plainComplete, float plainLength, float trailLength)
            => plainComplete && Finite(plainLength) && Finite(trailLength) && trailLength > 0f && plainLength > trailLength * OnMeshDetourRatio + OnMeshDetourExtraMetres;

        /// <summary>RC176a: two neighbouring breadcrumbs the plain NavMesh does not join directly (no complete path, or over 3 x + 5 m).</summary>
        internal static bool OnMeshGap(bool complete, float plainLength, float straight)
            => Finite(straight) && (!complete || !Finite(plainLength) || plainLength > straight * OnMeshGapRatio + OnMeshGapExtraMetres);

        /// <summary>
        /// Why an owed demonstration is not worth following, or null. "inPlace": it ends within 0.5 m (0.5 m height) of where
        /// it started (the Jump at 587.8 s: 0.16 m, a failed jump that the legacy follower then failed too); "noRise": a Climb
        /// that did not get 0.4 m up; "roundTrip": it and the demonstration chained to it (before or after) come back to where
        /// the first one started (into the van's side and out the same side, 585 - 586 s).
        /// </summary>
        internal static string Futile(IList<TrailEpisode> episodes, int index) => Futile(episodes, index, PlainJoinUnknown);

        // RC193b: whether the plain NavMesh joins a demonstration's two ends (PlainJoins)
        internal const int PlainJoinUnknown = -1, PlainJoinNo = 0, PlainJoinYes = 1;

        /// <summary>
        /// RC193b (raid 20261125-150550, 2101 - 2129 s: the player dropped 0.36 m into a small pit, then walked 0.34 m back up
        /// out of it - and later climbed the same step natively): both ways out were retired "inPlace" (0.3 / 0.4 m along,
        /// 0.34 m up), so the followers stayed in the pit chasing a plain path that does not leave it (PathPartial) until
        /// the player came back. A short span is not worth following only where the plain NavMesh joins its two ends - a
        /// step the NavMesh does not join is the only way on, however short. <paramref name="plainJoins"/>: PlainJoinYes /
        /// PlainJoinNo / PlainJoinUnknown (an end not on the NavMesh: the span rules hold as before). "roundTrip" is unchanged.
        /// </summary>
        internal static string Futile(IList<TrailEpisode> episodes, int index, int plainJoins)
        {
            if (episodes == null || index < 0 || index >= episodes.Count) return null;
            TrailEpisode e = episodes[index];
            V3 span = e.RawEnd - e.RawStart;
            if (!Finite(span.X) || !Finite(span.Y) || !Finite(span.Z)) return null;
            bool spanRules = plainJoins != PlainJoinNo;
            if (spanRules && span.PlanarLength < FutileSpanMetres && Math.Abs(span.Y) < FutileSpanVertical) return "inPlace";
            if (spanRules && string.Equals(e.Kind, "Climb", StringComparison.Ordinal) && span.Y < ClimbMinRise) return "noRise";
            for (int j = 0; j < episodes.Count; j++)
            {
                if (j == index) continue;
                TrailEpisode o = episodes[j];
                if (RoundTrip(e, o) || RoundTrip(o, e)) return "roundTrip";
            }
            return null;
        }

        /// <summary>RC172a3: b continues a (starts within 2 breadcrumbs of a's end, at a's exit) and ends back at a's start.</summary>
        internal static bool RoundTrip(TrailEpisode a, TrailEpisode b)
        {
            if (a == null || b == null || ReferenceEquals(a, b)) return false;
            if (b.StartSeq < a.EndSeq - ChainOverlapBreadcrumbs || b.StartSeq > a.EndSeq + ChainOverlapBreadcrumbs) return false;
            if (Planar(a.RawEnd, b.RawStart) > ChainNextMetres || Math.Abs(a.RawEnd.Y - b.RawStart.Y) > ChainNextVertical) return false;
            if (!(Planar(b.RawEnd, a.RawStart) <= RoundTripMetres && Math.Abs(b.RawEnd.Y - a.RawStart.Y) <= RoundTripVertical)) return false;
            return PointsBack(a.RawEnd - a.RawStart, b.RawEnd - b.RawStart);   // RC176a
        }

        /// <summary>RC176a: b's planar span points back against a's (cosine at most -0.5), or either span is too short to tell.</summary>
        internal static bool PointsBack(V3 a, V3 b)
        {
            float la = a.PlanarLength, lb = b.PlanarLength;
            if (!Finite(la) || !Finite(lb)) return false;
            if (la < RoundTripMinSpan || lb < RoundTripMinSpan) return true;
            return (a.X * b.X + a.Z * b.Z) / (la * lb) <= RoundTripMaxCos;
        }

        /// <summary>
        /// RC172a3: the owed demonstration a crossing on the bot's own route stands for (the same crossing), or -1. The route
        /// took a follower over the van's roof link while the trail still owed it; the trail then sent the bot back to the
        /// ground to do it again and it timed out twice on the roof (633 s, 645 s).
        /// </summary>
        internal static int RouteCredit(IList<TrailEpisode> episodes, int cursor, int leaderSeq, Func<TrailEpisode, bool> sameCrossing)
        {
            int best = -1;
            if (episodes == null || sameCrossing == null) return best;
            for (int i = 0; i < episodes.Count; i++)
            {
                TrailEpisode e = episodes[i];
                if (!Owed(e, cursor, leaderSeq) || !sameCrossing(e)) continue;
                if (best < 0 || e.StartSeq < episodes[best].StartSeq) best = i;
            }
            return best;
        }

        /// <summary>
        /// RC172a3: a failure on this edge hides its class from the bot for the cooldown. Not a trail step's temporary edge or
        /// lane: the trail counts those per demonstration (two failures: given up). A lane's failure (405.9 s) hid every Walk
        /// link for 120 s and the next van passage was chased over the roof.
        /// </summary>
        internal static bool FailureCoolsClass(int edgeId) => !TrailEdges.IsTrail(edgeId);

        /// <summary>RC172b3: both ends sampled on the plain NavMesh and no complete path between them (unknown is not unreachable).</summary>
        internal static bool StagingUnreachable(bool bodySampled, bool stagingSampled, bool pathComplete) => bodySampled && stagingSampled && !pathComplete;

        internal const float StagingDetourRatio = 3f, StagingDetourExtra = 10f;

        /// <summary>
        /// RC206 (raid 20261129-170302, 1100 s - 1134 s): the rugged walk's staging was 7.6 m away in a straight line and on the
        /// trail, 100 m round by the plain NavMesh; the follower ran the loop and the step timed out. A staging point whose plain
        /// path is longer than three times the longer of the straight line and the trail's own way, plus 10 m, is out of reach.
        /// </summary>
        internal static bool StagingDetour(bool pathComplete, float pathLength, float straight, float trail)
            => pathComplete && !float.IsInfinity(pathLength) && pathLength > Math.Max(straight, trail) * StagingDetourRatio + StagingDetourExtra;

        // ---------------- RC207: a landing on the player's own way on ----------------
        // Raid 20261129-192123 (bigmap, 310 - 332 s, the double plank going down): the player ran off the upper floor onto the
        // plank 1.4 m down (0.5 s in the air, a DropDown of its own, temporary #1000006, its settle point on the slope) and ran
        // on down the plank. Every follower walked the drop down the slope - never in the air - past the settle point to the
        // plank's foot, where the player had run 0.6 s later (0.25 m from his breadcrumbs). That was 2 m under the settle
        // window and 0.55 m from the NavMesh: "landingInvalid", the guarantee walked each one 2.5 m back up the plank to the
        // settle point (UnstickToNearestEnd) and the lane back took it down again. A body standing on the player's own
        // breadcrumbs after the step's end - the way he went on, at most 12 m of it and before his next demonstration - is
        // where the player went: the landing counts there and the trail goes on from that breadcrumb.
        internal const float WalkedOnMetres = 0.6f, WalkedOnAbove = 0.5f, WalkedOnBelow = 0.4f, WalkedOnMaxTrailMetres = 12f;

        /// <summary>
        /// RC207: the newest breadcrumb after <paramref name="fromSeq"/> (and before <paramref name="stopSeq"/> when it is above
        /// 0; at most 12 m of trail on) that the body stands at: within 0.6 m planar, at most 0.5 m above and 0.4 m below it.
        /// -1 when none.
        /// </summary>
        internal static int WalkedOnAt(IList<TrailPoint> points, int fromSeq, int stopSeq, V3 body)
        {
            if (points == null || !Finite(body.X) || !Finite(body.Y) || !Finite(body.Z)) return -1;
            int best = -1;
            float walked = 0f;
            bool have = false;
            V3 last = default(V3);
            for (int i = 0; i < points.Count; i++)
            {
                TrailPoint p = points[i];
                if (p.Seq <= fromSeq) continue;
                if (stopSeq > 0 && p.Seq >= stopSeq) break;
                if (have)
                {
                    V3 d = p.Pos - last;
                    walked += (float)Math.Sqrt(d.X * d.X + d.Y * d.Y + d.Z * d.Z);
                    if (walked > WalkedOnMaxTrailMetres) break;
                }
                last = p.Pos; have = true;
                if (Planar(p.Pos, body) <= WalkedOnMetres && body.Y - p.Pos.Y <= WalkedOnAbove && p.Pos.Y - body.Y <= WalkedOnBelow) best = p.Seq;
            }
            return best;
        }

        /// <summary>RC207: the first demonstration starting after <paramref name="seq"/> (its start sequence; 0 when none).</summary>
        internal static int NextStartAfter(IList<TrailEpisode> episodes, int seq)
        {
            int next = 0;
            if (episodes == null) return 0;
            foreach (TrailEpisode e in episodes)
                if (e != null && e.StartSeq > seq && (next == 0 || e.StartSeq < next)) next = e.StartSeq;
            return next;
        }

        /// <summary>
        /// RC194 (raid 20261125-161451, 772.9 s): an owed step whose entry is off the NavMesh starts from the head of its chain
        /// (RC172a2), but a head the bot cannot use - no edge, or its staging point unreachable from where the body stands -
        /// gives way to the owed step itself. A follower already up on the pipes (its lane into the crouched DropDown stalled
        /// and the guarantee put it back on the pipe top) was given the chain's first Climb, staged on the ground below; that
        /// was unreachable, so the trail chased the player and the DropDown was never tried again (watchdog teleport 23 s on).
        /// Before, only a head without an edge gave way.
        /// </summary>
        internal static bool HeadGivesWay(bool fromHead, bool headUsable) => fromHead && !headUsable;

        /// <summary>
        /// RC172b3: a Core v2 PIT follower never cools a class (the user: no cooldown may make the mod stop working; a failure is
        /// logged and the follower goes on). Raid 20261117-202849: #3 Climb failed (vaultNoState) at 321 s, the class cooled for
        /// 120 s, the box's next Climb was refused (classCooling) at 356 s, the DropDown after it was staged on the box top and
        /// the watchdog teleported the follower near the player. Test bots keep the cooldown (their runs measure the links).
        /// </summary>
        internal static bool FailureCoolsClass(int edgeId, bool pitFollower) => !pitFollower && FailureCoolsClass(edgeId);

        internal static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);

        private static TrailDecision D(TrailAction a, string why) => new TrailDecision { Action = a, Reason = why };
    }

    /// <summary>
    /// RC172a temporary edges: a demonstration of this raid that is not a published link (new, or an end off the NavMesh)
    /// becomes an edge for this trail only. It goes through the legacy importer's own readers (VaultOf / JumpOf / ReadMotion)
    /// and is never published. Ids are kept apart from the published links.
    /// </summary>
    internal static class TrailEdges
    {
        internal const int EpisodeIdBase = 1000000;
        internal const int LaneIdBase = 2000000;
        internal const float SettledNearRawMetres = 1.5f;
        internal const float PublishedMatchMetres = 1.5f, PublishedMatchVertical = 0.6f;

        internal static int IdOf(int episodeId) => EpisodeIdBase + Math.Max(0, episodeId);
        internal static bool IsTrail(int id) => id >= EpisodeIdBase;
        internal static bool IsLane(int id) => id >= LaneIdBase;

        /// <summary>The settled point when it is near the raw one (the same crossing), else the raw point.</summary>
        internal static V3 End(bool hasSettled, V3 settled, V3 raw)
        {
            if (float.IsNaN(raw.X)) return settled;
            if (!hasSettled || float.IsNaN(settled.X)) return raw;
            return (settled - raw).PlanarLength <= SettledNearRawMetres && Math.Abs(settled.Y - raw.Y) <= 1f ? settled : raw;
        }

        /// <summary>
        /// Does a published edge cross the same place in the same direction (entry and exit within 1.5 m / 0.6 m)?
        /// RC201: and not the other way: a link shorter than the match radius also matches with its ends swapped. Raid
        /// 20261127-094913, 1665 s: the player went back down WalkThrough #33 (0.69 m, 0.31 m up; episode 17, the recorder's
        /// knownWay reverse); #33 one way up matched, its staging point lay on the player's new side, the approach lane carried
        /// Ghost down and the chain walked #33 up again; Ghost stood above the next DropDown (episode 18), out of reach, and was
        /// teleported. Raid 20261126-231248 (RC200's), episode 19: the same link the same way, chased as stagingUnreachable.
        /// Links are one way (PrivateLinkPublisher: not bidirectional): the way back is a demonstration of its own.
        /// </summary>
        internal static bool SameCrossing(EdgeClass publishedClass, V3 publishedEntry, V3 publishedExit, EdgeClass cls, V3 entry, V3 exit)
            => SamePlace(publishedClass, publishedEntry, publishedExit, cls, entry, exit) && !Reversed(publishedEntry, publishedExit, entry, exit);

        /// <summary>RC201: the ends match within 1.5 m / 0.6 m (RC172a's SameCrossing, either direction for a short link).</summary>
        internal static bool SamePlace(EdgeClass publishedClass, V3 publishedEntry, V3 publishedExit, EdgeClass cls, V3 entry, V3 exit)
            => publishedClass == cls &&
               (publishedEntry - entry).PlanarLength <= PublishedMatchMetres && Math.Abs(publishedEntry.Y - entry.Y) <= PublishedMatchVertical &&
               (publishedExit - exit).PlanarLength <= PublishedMatchMetres && Math.Abs(publishedExit.Y - exit.Y) <= PublishedMatchVertical;

        /// <summary>RC201: the same place, the other way (a published link the demonstration crossed backwards).</summary>
        internal static bool SamePlaceReversed(EdgeClass publishedClass, V3 publishedEntry, V3 publishedExit, EdgeClass cls, V3 entry, V3 exit)
            => SamePlace(publishedClass, publishedEntry, publishedExit, cls, entry, exit) && Reversed(publishedEntry, publishedExit, entry, exit);

        internal const float ReversedMarginMetres = 0.3f;

        /// <summary>
        /// RC201: the ends fit better swapped (entry to exit, exit to entry) than as given, by over 0.3 m (planar plus vertical
        /// gaps). A link whose ends lie together fits both ways alike and is not reversed; a NaN end is not reversed.
        /// </summary>
        internal static bool Reversed(V3 publishedEntry, V3 publishedExit, V3 entry, V3 exit)
        {
            float same = EndGap(publishedEntry, entry) + EndGap(publishedExit, exit);
            float swapped = EndGap(publishedEntry, exit) + EndGap(publishedExit, entry);
            return swapped + ReversedMarginMetres < same;
        }

        private static float EndGap(V3 a, V3 b) => (a - b).PlanarLength + Math.Abs(a.Y - b.Y);

        /// <summary>
        /// RC173h: a published link of another physical class (Drop / Vault-Climb / Jump, never Walk) across the same way: entry
        /// and exit within 1.5 m / 0.6 m. Raid 20261119-172209, 777 - 782 s: the player's DropDown #305 out of the wagon door
        /// (entry 465.91 / 6.22 / -142.26, exit 463.1 / 4.3 / -141.91) became a temporary Drop; Ghost bumped the door for 5.3 s
        /// (executeTimeout). Vault #126 (161 native successes) crosses the same door: entry 0.1 m, exit 0.9 m away.
        /// </summary>
        internal static bool SameWay(EdgeClass publishedClass, V3 publishedEntry, V3 publishedExit, EdgeClass cls, V3 entry, V3 exit)
            => publishedClass != cls && publishedClass != EdgeClass.Walk && cls != EdgeClass.Walk &&
               SameCrossing(publishedClass, publishedEntry, publishedExit, publishedClass, entry, exit);

        /// <summary>
        /// RC188: a same-way link stands in for one demonstration only when it is a single link (not a leg chain, which starts
        /// at its first leg) and does not start behind the demonstration's entry (0.5 m back along its way). Raid
        /// 20261124-211634, 139 - 162 s: the player climbed onto the pipe (episode 4) and dropped off its far side (episode 5);
        /// the leg chain Climb + DropDown #700001 (38 native successes) stood in for the drop, so Knight, Leon and Ghost, on
        /// top of the pipe after the climb, went back to its entry 0.9 m behind on the ground, dropped back off the near side
        /// and climbed again (Ghost stalled there and was teleported).
        /// </summary>
        internal const float StandInBehindMetres = 0.5f;

        internal static bool StandIn(EdgeClass publishedClass, V3 publishedEntry, V3 publishedExit, bool legChain, EdgeClass cls, V3 entry, V3 exit)
            => !legChain && SameWay(publishedClass, publishedEntry, publishedExit, cls, entry, exit) && !StartsBehind(publishedEntry, entry, exit);

        /// <summary>RC188: the link's entry lies more than 0.5 m back from the demonstration's entry, along its way.</summary>
        internal static bool StartsBehind(V3 linkEntry, V3 entry, V3 exit)
        {
            V3 way = exit - entry;
            float len = way.PlanarLength;
            if (float.IsNaN(len) || len < 0.3f) return false;
            float along = ((linkEntry.X - entry.X) * way.X + (linkEntry.Z - entry.Z) * way.Z) / len;
            return along < -StandInBehindMetres;
        }

        /// <summary>RC173h: the better of two same-way published links: more native successes, then the nearer entry.</summary>
        internal static bool BetterSameWay(int successes, float entryGap, int bestSuccesses, float bestEntryGap)
            => successes > bestSuccesses || successes == bestSuccesses && entryGap < bestEntryGap;

        /// <summary>
        /// The edge of one demonstration. <paramref name="record"/> is the legacy record in nativeproven.json form (RawStart /
        /// RawEnd of this demonstration, NativeVaultParameters, ObstacleFingerprint, ApproachMode, ...); null leaves Vault /
        /// Jump data out. <paramref name="lowestPose"/> is the lowest pose along the demonstration's breadcrumbs.
        /// </summary>
        internal static TraversalEdge FromEpisode(TrailEpisode ep, object record, List<V3> crossing, float lowestPose, out string reason)
        {
            reason = null;
            EdgeKind kind = LegacyLearningImporter.ParseKind(ep?.Kind);
            if (ep == null || kind == EdgeKind.Unknown) { reason = "unknownKind"; return null; }
            V3 entry = End(ep.HasSettledStart, ep.Entry, ep.RawStart), exit = End(ep.HasSettledEnd, ep.Exit, ep.RawEnd);
            if (float.IsNaN(entry.X) || float.IsNaN(exit.X)) { reason = "noEnds"; return null; }
            EdgeClass cls = PublishPolicy.ClassOf(kind);
            V3 approach = record != null ? Vec(MiniJson.Obj(record, "ApproachDirection")) : new V3(float.NaN, float.NaN, float.NaN);
            var e = new TraversalEdge
            {
                Id = IdOf(ep.EpisodeId),
                Key = "trail:" + ep.EpisodeId,
                Kind = kind,
                Class = cls,
                Entry = entry,
                Exit = exit,
                Axis = PublishPolicy.AxisFor(kind, entry, exit, approach),
                LearnedDuration = record != null ? (float)MiniJson.Num(record, "TraversalDuration", 1.0) : 1f,
                Chain = "trail",
                RawEndpoints = true
            };
            if (record != null)
            {
                e.Vault = LegacyLearningImporter.VaultOf(record, kind);
                e.Jump = LegacyLearningImporter.JumpOf(record, kind);
                LegacyLearningImporter.ReadMotion(e, record);
            }
            e.RawStart = ep.RawStart; e.RawEnd = ep.RawEnd;
            if (cls == EdgeClass.Walk) e.Lane = WalkLane.Build(entry, exit, ep.RawStart, ep.RawEnd, crossing);
            // RC193a (raid 20261125-150550, 1819 - 1828 s: after a Climb the player crouched under a low ceiling and dropped down
            // from under it, the DropDown's breadcrumbs all at pose 0): a Drop is held down too (PosturePolicy.Required); its
            // run-in walks where the player crouched, standing the follower hit the ceiling (fellShort at 1.04 of 3.66 m)
            if (Agent.PosturePolicy.Holdable(cls))
            {
                float pose = Agent.PosturePolicy.Normalize(Math.Min(lowestPose, e.Pose));
                if (Agent.PosturePolicy.Crouched(pose)) { e.Crouch = true; e.RequiredPose = pose; e.CrouchDetail = "trail: lowest pose " + pose.ToString("0.00"); }
            }
            reason = Eligibility(e, ep.Captured);
            return reason == null ? e : null;
        }

        /// <summary>A Walk edge along the trail (body first), walked back to the NavMesh after a landing off it.</summary>
        internal static TraversalEdge Lane(int id, List<V3> points) => Lane(id, points, Agent.PosturePolicy.Standing);

        /// <summary>
        /// RC193a: as above; <paramref name="lowestPose"/> is the lowest pose of the breadcrumbs the lane walks - a lane back
        /// along breadcrumbs the player crouched is walked crouched (the Walk executor's posture hold).
        /// </summary>
        internal static TraversalEdge Lane(int id, List<V3> points, float lowestPose)
        {
            if (points == null || points.Count < 2) return null;
            V3 entry = points[0], exit = points[points.Count - 1];
            V3 span = exit - entry;
            V3 axis = span.PlanarLength > 0.3f ? span.PlanarUnit : (points[points.Count - 1] - points[points.Count - 2]).PlanarUnit;
            float length = WalkLane.PlanarLength(points);
            var e = new TraversalEdge
            {
                Id = id, Key = "trailLane:" + id, Kind = EdgeKind.PhysicalCorridor, Class = EdgeClass.Walk,
                Entry = entry, Exit = exit, Axis = axis, LearnedDuration = Math.Max(0.5f, length / 1.5f),
                Lane = new List<V3>(points), Chain = "trailLane", RawEndpoints = true,
                RawStart = entry, RawEnd = exit
            };
            float pose = Agent.PosturePolicy.Normalize(lowestPose);
            if (Agent.PosturePolicy.Crouched(pose)) { e.Crouch = true; e.RequiredPose = pose; e.CrouchDetail = "trailLane: lowest pose " + pose.ToString("0.00"); }
            return e;
        }

        // RC195 (raid 20261125-164829, episode 16): the player stepped back off the pipe; the recorder kept it as a small drop,
        // and its settled ends came out level (9.45 m to 9.45 m, 0.14 m apart). A Drop that does not go down can never land
        // (DropPolicy needs a descent or time in the air): Knight walked circles on it (802 degrees, executeTimeout) and was
        // teleported. A temporary Drop whose exit is not at least 0.05 m below its entry is refused ("noDescent"); the follower
        // walks the trail on (the plain NavMesh joined those ends: 2.3 m).
        internal const float DropMinDescentMetres = 0.05f;
        internal const string NoDescent = "noDescent";

        /// <summary>RC195: a Drop's exit lies more than 0.05 m below its entry (other classes: true).</summary>
        internal static bool DropDescends(EdgeClass c, float entryY, float exitY)
            => c != EdgeClass.Drop || entryY - exitY > DropMinDescentMetres;

        /// <summary>
        /// The temporary edge's gate: the publish gate without the proof counts (this raid's demonstration is the proof).
        /// RC188: a demonstration of Core v2's own recorder (<paramref name="captured"/>) has the recorder's span.
        /// </summary>
        internal static string Eligibility(TraversalEdge e, bool captured = false)
        {
            if (e == null) return "noEdge";
            V3 span = e.Exit - e.Entry;
            if (!PublishPolicy.SpanPlausible(e.Class, span.PlanarLength, span.Y, captured)) return "spanImplausible";
            if (e.Axis.PlanarLength < 0.5f) return "noAxis";
            if (!DropDescends(e.Class, e.Entry.Y, e.Exit.Y)) return NoDescent;   // RC195
            if (e.Class == EdgeClass.VaultClimb && (e.Vault == null || !Agent.VaultClimbPolicy.ParametersValid(e.Vault.Height, e.Vault.Length))) return "vaultParametersInvalid";
            if (e.Class == EdgeClass.Jump && e.Jump == null) return "jumpDataMissing";
            return null;
        }

        private static V3 Vec(Dictionary<string, object> o) =>
            o == null ? new V3(float.NaN, float.NaN, float.NaN)
                : new V3((float)MiniJson.Num(o, "x"), (float)MiniJson.Num(o, "y"), (float)MiniJson.Num(o, "z"));
    }
}
