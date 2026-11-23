using System.Text.Json;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;
using BotTraversal.CoreV2.Crowd;

// RC166: Core v2 skeleton (observation mode). Importer, publishing rules, gate mask, visibility, link
// matching and the physical leak rule.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

// ---------- MiniJson ----------
var j = MiniJson.Parse("{\"a\":[1,2.5,-3e2],\"b\":{\"c\":\"x\\\"y\\u0041\"},\"t\":true,\"n\":null}") as Dictionary<string, object>;
Check(j != null && ((List<object>)j!["a"]).Count == 3 && (double)((List<object>)j["a"])[2] == -300, "MiniJson numbers and arrays");
Check(MiniJson.Str(j["b"], "c") == "x\"yA" && (bool)j["t"] && j["n"] == null, "MiniJson strings, escapes, bool, null");
bool threw = false; try { MiniJson.Parse("{\"a\":1,}"); } catch (FormatException) { threw = true; }
Check(threw, "MiniJson rejects malformed input");

// ---------- importer on a real legacy file ----------
string text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bigmap.nativeproven.json"));
ImportResult r = LegacyLearningImporter.Import(text);
Check(r.Read > 100 && r.Imported > 50, $"imports a real bigmap learning file (read {r.Read}, imported {r.Imported})");
// RC169e migration: Walk -> Drop chain edges are built from two records already counted, so they are counted apart
Check(r.Imported - r.ImportedChains + r.SkippedNoSettledPoints + r.SkippedDisabled + r.SkippedUnknownKind == r.Read, "every record is accounted for");
Check(r.SkippedNoSettledPoints > 0, "records without settled start and end are skipped");
Check(r.Edges.All(e => !float.IsNaN(e.Entry.X) && !float.IsNaN(e.Exit.X)), "imported edges all have settled entry and exit");
Check(r.Edges.All(e => e.Axis.PlanarLength > 0.99f || e.Axis.PlanarLength < 1e-3f), "axis is a planar unit vector (or empty)");
Check(r.Edges.Select(e => e.Id).Distinct().Count() == r.Edges.Count, "edge ids are unique");
Check(text == File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "bigmap.nativeproven.json")), "import is read only");
var byKind = r.Edges.GroupBy(e => e.Kind).ToDictionary(g => g.Key.ToString(), g => g.Count());
var eligible = r.Edges.GroupBy(e => PublishPolicy.Eligibility(e) ?? "ok").ToDictionary(g => g.Key, g => g.Count());

// ---------- publishing rules ----------
TraversalEdge E(EdgeKind k, float dx, float dy, float dz, int ok, int fail) => new TraversalEdge
{
    Kind = k, Class = PublishPolicy.ClassOf(k), Entry = new V3(0, 0, 0), Exit = new V3(dx, dy, dz),
    NativeSuccesses = ok, Failures = fail, LearnedDuration = 1f
};
Check(PublishPolicy.Eligibility(E(EdgeKind.WalkThrough, 0, 0, 4, 1, 0)) == null, "WalkThrough: one native success is enough");
// RC181 migration: below the class minimum a link is published as a trial link, not refused; it is a full link only at the
// minimum (was: Eligibility(...) == "tooFewNativeSuccesses" for both); two failures stop the trial
var drop1 = E(EdgeKind.DropDown, 0, -3, 2, 1, 0); var jump2 = E(EdgeKind.Jump, 0, 0, 3, 2, 0); var drop2 = E(EdgeKind.DropDown, 0, -3, 2, 2, 0);
Check(PublishPolicy.Eligibility(drop1) == null && drop1.Trial && PublishPolicy.Eligibility(drop2) == null && !drop2.Trial, "DropDown needs 2 native successes");
// a Jump below its minimum passes on to the later gates (this synthetic one has no learned JumpData) and is never a full link
Check(PublishPolicy.Eligibility(jump2) == "jumpDataMissing" && jump2.Trial && PublishPolicy.MinNativeSuccesses(EdgeClass.Jump) == 3, "Jump needs 3 native successes");
var drop1f = E(EdgeKind.DropDown, 0, -3, 2, 1, 0); drop1f.LedgerFailures = 2;
Check(PublishPolicy.Eligibility(drop1f) == "trialFailedTwice", "RC181: a trial link that failed twice is not published");
Check(PublishPolicy.Eligibility(E(EdgeKind.Vault, 0, 0, 1.5f, 4, 2)) == "failureRateTooHigh", "Vault with 2 of 6 failed (33%) is not published");
Check(PublishPolicy.Eligibility(E(EdgeKind.WalkThrough, 0, 0, 350, 5, 0)) == "spanImplausible", "a 350 m WalkThrough record is rejected");
Check(PublishPolicy.Eligibility(E(EdgeKind.DropDown, 0, 1.5f, 2, 5, 0)) == "spanImplausible", "a DropDown that goes up is rejected");
// RC170 migration: a Vault / Climb link also needs the learned native parameters (VaultData) to be published
var climb12 = E(EdgeKind.Climb, 0, 1.2f, 1.2f, 3, 0);
Check(PublishPolicy.Eligibility(climb12) == "vaultParametersInvalid", "RC170: a climb without learned native parameters is not published");
climb12.Vault = new VaultData { Strategy = "Climb", Height = 1.2f, Length = 0.4f };
Check(PublishPolicy.Eligibility(climb12) == null, "a 1.2 m climb with 3 successes is eligible");
Check(Math.Abs(PublishPolicy.CostMetres(EdgeClass.Walk, 1f, 3, 0) - 5.5f) < 1e-4f && Math.Abs(PublishPolicy.CostMetres(EdgeClass.Jump, 1f, 3, 1) - 15f) < 1e-4f,
      "link cost = duration x 4.5 + class bonus + 10 x failure rate");
Check(Math.Abs(PublishPolicy.CostModifier(10f, 5f) - 2f) < 1e-4f && PublishPolicy.CostModifier(10f, 0f) == 100f, "Unity costModifier = cost / link length (min 0.1 m)");
var ax = PublishPolicy.AxisFor(EdgeKind.Climb, new V3(0, 0, 0), new V3(0.1f, 1f, 0.1f), new V3(0, 0, 1));
Check(Math.Abs(ax.Z - 1f) < 1e-3f, "a short climb uses its learned approach direction as the axis");

// ---------- gate ----------
int bt = LinkRules.AllAreasMask;
Check(NavQueryObserver.GateMask(-1, bt, 0) == ~bt, "gate: an all-areas query loses every BT area");
Check(NavQueryObserver.GateMask(-1, bt, 1 << LinkRules.AreaWalk) == (~bt | (1 << LinkRules.AreaWalk)), "gate: a scoped query keeps exactly its visible BT area");
Check(NavQueryObserver.GateMask(1 << 0, bt, bt) == 1 << 0, "gate never adds an area the caller did not ask for");
Check(NavQueryObserver.GateMask(-1, 0, 0) == -1, "gate with nothing published leaves queries untouched");
Check((bt & (1 << 31)) == 0 && (bt & (1 << 0)) == 0, "BT link areas avoid the probe area (31) and the walkable area (0)");
Check(LinkRules.VisibleAreas(true, true, bt, bt, 0) == 0, "observation mode: no bot sees any BT area");
Check(LinkRules.VisibleAreas(false, true, 1 << LinkRules.AreaWalk, bt, 0) == 1 << LinkRules.AreaWalk, "later RCs: eligible bots see only executor-ready classes");
Check(LinkRules.VisibleAreas(false, false, bt, bt, 0) == 0, "an ineligible bot sees nothing");

// ---------- link matching ----------
float[] xs = { 0, 1, 1.1f, 5 }, ys = { 0, 0, 0, 0 }, zs = { 0, 0, 3, 3 };
Check(LinkRules.PathUsesLink(xs, ys, zs, 4, new V3(1, 0, 0), new V3(1.1f, 0, 3)), "consecutive corners at the link ends: path uses the link");
Check(!LinkRules.PathUsesLink(xs, ys, zs, 4, new V3(1.1f, 0, 3), new V3(1, 0, 0)), "direction matters (links are one-way)");
Check(!LinkRules.PathUsesLink(xs, ys, zs, 4, new V3(1, 0, 0), new V3(5, 0, 3)), "non-consecutive corners do not match");
Check(!LinkRules.PathUsesLink(xs, ys, zs, 4, new V3(1, 2, 0), new V3(1.1f, 2, 3)), "a link on another floor does not match");

// ---------- physical leak rule ----------
Check(LinkRules.IsPhysicalLeak(1.0f, 3f, 40f), "crossing in 1 s where the NavMesh needs 40 m is a leak");
Check(!LinkRules.IsPhysicalLeak(8f, 3f, 40f), "taking 8 s over a 40 m NavMesh path is legitimate");
Check(!LinkRules.IsPhysicalLeak(0.5f, 3f, 5f), "plain NavMesh nearly as short: no evidence of a leak");
Check(LinkRules.IsPhysicalLeak(2.5f, 3f, float.PositiveInfinity), "no NavMesh connection at all and arrived in 2.5 s: leak");
Check(!LinkRules.IsPhysicalLeak(10f, 3f, float.PositiveInfinity), "no NavMesh connection but 10 s later: walked around some other way");

// ---------- RC166b group yield planner ----------
{
    // helper: build options with straight sampled paths from the agent to the spot
    var px = new List<float>(); var pz = new List<float>();
    GroupYieldPlanner.Option Opt(int agent, float ax, float az, float x, float z, float cost)
    {
        int start = px.Count;
        float len = MathF.Sqrt((x - ax) * (x - ax) + (z - az) * (z - az));
        int steps = Math.Max(1, (int)MathF.Ceiling(len / 0.25f));
        for (int k = 1; k <= steps; k++) { float f = (float)k / steps; if (len * f < 0.3f) continue; px.Add(ax + (x - ax) * f); pz.Add(az + (z - az) * f); }
        return new GroupYieldPlanner.Option { Agent = agent, X = x, Z = z, Cost = cost, PathStart = start, PathCount = px.Count - start };
    }
    GroupYieldPlanner.Agent Ag(float x, float z, bool need, bool movable, float pd) => new GroupYieldPlanner.Agent { X = x, Z = z, Need = need, Movable = movable, PlayerDistance = pd };

    // 1. two followers both want the same nice spot: they get different spots >= 0.9 m apart
    px.Clear(); pz.Clear();
    var agents1 = new[] { Ag(0, 0, true, true, 1.0f), Ag(0.8f, 0, true, true, 1.2f) };
    var opts1 = new[] { Opt(0, 0, 0, 2, 2, 2.8f), Opt(0, 0, 0, -2, 2, 3.0f), Opt(1, 0.8f, 0, 2.2f, 2.1f, 2.0f), Opt(1, 0.8f, 0, 3, -1, 3.5f) };
    var plan1 = GroupYieldPlanner.Assign(agents1, 2, opts1, 4, px.ToArray(), pz.ToArray());
    Check(plan1.Chosen[0] >= 0 && plan1.Chosen[1] >= 0, "group: both followers get a spot");
    var s0 = opts1[plan1.Chosen[0]]; var s1 = opts1[plan1.Chosen[1]];
    Check(MathF.Sqrt((s0.X - s1.X) * (s0.X - s1.X) + (s0.Z - s1.Z) * (s0.Z - s1.Z)) >= GroupYieldPlanner.SpotSeparation, "group: their final spots are at least 0.9 m apart");

    // 2. single-file lane: A (next to the player) can only go down the lane, through B who is idle.
    //    B is added to the group and moved further down first; A takes the spot B vacated.
    px.Clear(); pz.Clear();
    var agents2 = new[] { Ag(0, 0, true, true, 0.8f), Ag(0, -1.0f, false, true, 1.8f) };
    var opts2 = new[] { Opt(0, 0, 0, 0, -2.0f, 2.0f), Opt(1, 0, -1.0f, 0, -3.2f, 2.2f) };
    var plan2 = GroupYieldPlanner.Assign(agents2, 2, opts2, 2, px.ToArray(), pz.ToArray());
    Check(plan2.BlockersAdded == 1 && plan2.Moves[1], "lane: the idle teammate in the way is added to the group instead of being pushed");
    Check(plan2.Chosen[0] == 0 && plan2.Chosen[1] == 1, "lane: both move - the one at the end first, then the one next to the player");

    // 3. the only path runs through a busy teammate (cannot move): refused, A takes the side option
    px.Clear(); pz.Clear();
    var agents3 = new[] { Ag(0, 0, true, true, 0.8f), Ag(0, -1.0f, false, false, 1.8f) };
    var opts3 = new[] { Opt(0, 0, 0, 0, -2.0f, 2.0f), Opt(0, 0, 0, 1.6f, 0.2f, 2.6f) };
    var plan3 = GroupYieldPlanner.Assign(agents3, 2, opts3, 2, px.ToArray(), pz.ToArray());
    Check(plan3.Chosen[0] == 1 && !plan3.Moves[1], "a busy teammate is never pushed: the path through it is refused and the side spot is used");

    // 4. crossing paths cost extra: A prefers a slightly longer spot that does not cross B's path
    px.Clear(); pz.Clear();
    var agents4 = new[] { Ag(0, 0, true, true, 1.0f), Ag(2.0f, 0, true, true, 2.0f) };
    var opts4 = new[] { Opt(1, 2.0f, 0, 0.0f, 2.0f, 2.0f), Opt(0, 0, 0, 2.0f, 2.2f, 2.5f), Opt(0, 0, 0, -1.6f, 1.2f, 2.9f) };
    var plan4 = GroupYieldPlanner.Assign(agents4, 2, opts4, 3, px.ToArray(), pz.ToArray());
    Check(plan4.Chosen[1] == 0 && plan4.Chosen[0] == 2, "paths that would cross are avoided when a nearly as cheap option exists");

    // 5. a teammate that found no spot stays where it is: nobody's path or spot may go through it
    px.Clear(); pz.Clear();
    var agents5 = new[] { Ag(0, 0, true, true, 0.8f), Ag(0, -1.0f, true, true, 1.8f) };
    var opts5 = new[] { Opt(0, 0, 0, 0, -2.0f, 2.0f) };
    var plan5 = GroupYieldPlanner.Assign(agents5, 2, opts5, 1, px.ToArray(), pz.ToArray());
    Check(plan5.Chosen[1] < 0 && plan5.Chosen[0] < 0, "a stuck teammate is not run over: the only path through it is refused");

    // 6. no conflict at all: nothing moves
    var plan6 = GroupYieldPlanner.Assign(new[] { Ag(0, 0, false, true, 3f) }, 1, Array.Empty<GroupYieldPlanner.Option>(), 0, Array.Empty<float>(), Array.Empty<float>());
    Check(!plan6.Moves[0] && plan6.Chosen[0] < 0, "no conflict: the group stays put");

    // ---------- RC166c ----------
    // 7. RC166b raid, counter 161-173 s: player at z=0.75, A touching it at 0, B idle 0.74 m behind A.
    //    A's only spots (1.0 / 1.8 m down the lane) sit on B; RC166b refused them all (A stood 11 s).
    //    B must be recruited and moved further down first.
    px.Clear(); pz.Clear();
    var agents7 = new[] { Ag(0, 0, true, true, 0.75f), Ag(0, -0.74f, false, true, 1.49f) };
    var opts7 = new[] { Opt(0, 0, 0, 0, -1.0f, 1.0f), Opt(0, 0, 0, 0, -1.8f, 1.8f), Opt(1, 0, -0.74f, 0, -2.0f, 1.3f), Opt(1, 0, -0.74f, 0, -2.8f, 2.1f) };
    var plan7 = GroupYieldPlanner.Assign(agents7, 2, opts7, 4, px.ToArray(), pz.ToArray());
    Check(plan7.Moves[1] && plan7.BlockersAdded == 1, "RC166c: an idle teammate standing on the only spot is recruited, not a reason to refuse");
    Check(plan7.Chosen[0] >= 0 && plan7.Chosen[1] >= 0, "RC166c: single-file lane - both the follower and the one behind it get spots");
    var a7 = opts7[plan7.Chosen[0]]; var b7 = opts7[plan7.Chosen[1]];
    Check(MathF.Abs(a7.Z - b7.Z) >= GroupYieldPlanner.SpotSeparation && b7.Z < a7.Z, "RC166c: the one behind moves further down the lane, spots stay 0.9 m apart");

    // 8. RC166b raid 250-259 s: A and L overlapping (0.39 m), K 1.4 m away; A must move away from L.
    px.Clear(); pz.Clear();
    var agents8 = new[] { Ag(0, 0, true, true, 1.2f), Ag(0.07f, 0.38f, false, true, 1.0f), Ag(-0.18f, -1.37f, false, true, 2.9f) };
    var opts8 = new[] { Opt(0, 0, 0, -0.1f, -1.0f, 1.0f), Opt(2, -0.18f, -1.37f, -0.4f, -2.8f, 1.5f) };
    var plan8 = GroupYieldPlanner.Assign(agents8, 3, opts8, 2, px.ToArray(), pz.ToArray());
    Check(plan8.Chosen[0] == 0 && plan8.Chosen[2] == 1 && !plan8.Moves[1], "RC166c: overlapping pair - the teammate on the spot behind steps back first, the other stays");

    // 9. the teammate on the spot has nowhere to go: the option is refused and the reason is reported
    px.Clear(); pz.Clear();
    var agents9 = new[] { Ag(0, 0, true, true, 0.75f), Ag(0, -0.74f, false, true, 1.49f) };
    var opts9 = new[] { Opt(0, 0, 0, 0, -1.0f, 1.0f) };
    var plan9 = GroupYieldPlanner.Assign(agents9, 2, opts9, 1, px.ToArray(), pz.ToArray());
    Check(plan9.Chosen[0] < 0 && !plan9.Moves[1] && plan9.Why[0] == "spotNearFixed", "RC166c: a teammate without any option of its own is not recruited (spotNearFixed)");
    Check(plan1.Why[0] == null && plan6.Why[0] == null, "RC166c: no reason is reported for followers that got a spot or did not need one");

    // 10. recruiting stops at the last round: every chosen option stays consistent with the final movers
    px.Clear(); pz.Clear();
    var agents10 = new GroupYieldPlanner.Agent[6];
    var opts10 = new List<GroupYieldPlanner.Option>();
    for (int i = 0; i < 6; i++) agents10[i] = Ag(0, -0.8f * i, i == 0, true, 0.8f + 0.8f * i);
    for (int i = 0; i < 6; i++) opts10.Add(Opt(i, 0, -0.8f * i, 0, -0.8f * i - 1.0f, 1.0f));
    var plan10 = GroupYieldPlanner.Assign(agents10, 6, opts10.ToArray(), opts10.Count, px.ToArray(), pz.ToArray());
    bool consistent = true;
    for (int i = 0; i < 6; i++)
    {
        if (plan10.Chosen[i] < 0) continue;
        var o = opts10[plan10.Chosen[i]];
        for (int q = 0; q < 6; q++)
        {
            if (q == i) continue;
            float fx = plan10.Chosen[q] >= 0 ? opts10[plan10.Chosen[q]].X : agents10[q].X, fz = plan10.Chosen[q] >= 0 ? opts10[plan10.Chosen[q]].Z : agents10[q].Z;
            if (MathF.Sqrt((o.X - fx) * (o.X - fx) + (o.Z - fz) * (o.Z - fz)) < GroupYieldPlanner.SpotSeparation) consistent = false;
        }
    }
    Check(plan10.Rounds <= GroupYieldPlanner.MaxRounds && consistent, "RC166c: a long queue never ends with two final spots closer than 0.9 m");

    // ---------- RC166d ----------
    // 12. B is still walking an earlier yield from (0,-1) to (0,-3). A's spot on that path is refused,
    //     the side spot is used instead.
    px.Clear(); pz.Clear();
    var agents12 = new[] { Ag(0, 0, true, true, 0.8f), Ag(0, -3f, false, false, 2.0f) };
    agents12[1].Active = true; agents12[1].ActiveStart = px.Count;
    for (int k = 0; k <= 8; k++) { px.Add(0); pz.Add(-1f - 0.25f * k); }
    agents12[1].ActiveCount = px.Count - agents12[1].ActiveStart;
    var opts12 = new[] { Opt(0, 0, 0, 0, -1.8f, 1.8f), Opt(0, 0, 0, 1.4f, 0.4f, 2.4f) };
    var plan12 = GroupYieldPlanner.Assign(agents12, 2, opts12, 2, px.ToArray(), pz.ToArray());
    Check(plan12.Chosen[0] == 1, "RC166d: a new yield never parks on the path a teammate is still walking");

    // 13. a path straight through where the yielding teammate stands now is refused (pathThroughActive)
    px.Clear(); pz.Clear();
    var agents13 = new[] { Ag(0, 0, true, true, 0.8f), Ag(2.0f, -1.0f, false, false, 2.0f) };
    agents13[1].Active = true; agents13[1].ActiveStart = px.Count;
    px.Add(0); pz.Add(-1.0f); px.Add(1.0f); pz.Add(-1.0f); px.Add(2.0f); pz.Add(-1.0f);
    agents13[1].ActiveCount = 3;
    var opts13 = new[] { Opt(0, 0, 0, 0, -2.2f, 2.2f) };
    var plan13 = GroupYieldPlanner.Assign(agents13, 2, opts13, 1, px.ToArray(), pz.ToArray());
    Check(plan13.Chosen[0] < 0 && plan13.Why[0] == "pathThroughActive", "RC166d: a new yield path never runs through a teammate that is still yielding");

    // ---------- RC166e ----------
    // 14. RC166d raid 297 s, lane along z, player behind at z=0 walking forward. C (z=1.5, nearer) and
    //     L (z=3.0, farther). L's cheap spot 0.9 m on (3.9) lies on C's only walk-ahead path (to 5.6).
    //     L must be pushed on to its walk-ahead spot (7.0) instead of C walking through L.
    px.Clear(); pz.Clear();
    var agents14 = new[] { Ag(0, 1.5f, true, true, 1.5f), Ag(0, 3.0f, true, true, 3.0f) };
    var opts14 = new[] { Opt(1, 0, 3.0f, 0, 3.9f, 0.9f), Opt(1, 0, 3.0f, 0, 7.0f, 10f), Opt(0, 0, 1.5f, 0, 5.6f, 10.1f) };
    var plan14 = GroupYieldPlanner.Assign(agents14, 2, opts14, 3, px.ToArray(), pz.ToArray());
    Check(plan14.Chosen[0] == 2 && plan14.Chosen[1] == 1, "RC166e: the follower in front is pushed further down the lane instead of being walked through");

    // 15. without a further spot for L, C gets no spot rather than walking through L's spot
    px.Clear(); pz.Clear();
    var opts15 = new[] { Opt(1, 0, 3.0f, 0, 3.9f, 0.9f), Opt(0, 0, 1.5f, 0, 5.6f, 10.1f) };
    var plan15 = GroupYieldPlanner.Assign(agents14, 2, opts15, 2, px.ToArray(), pz.ToArray());
    Check(plan15.Chosen[1] == 0 && plan15.Chosen[0] < 0 && plan15.Why[0] == "pathThroughSpot", "RC166e: a path never runs through the spot another follower will stand on");

    // 16. own side of the player: player at origin, follower 1.5 m north; a path back south past the player is refused
    Check(!YieldPolicy.PathStaysOnOwnSide(new[] { 0f, 0.5f, 0.5f }, new[] { 1.5f, 0f, -1.5f }, 3, 0f, 0f), "RC166e: a yield path may not slide past the player to its other side");
    Check(YieldPolicy.PathStaysOnOwnSide(new[] { 0f, 1.2f }, new[] { 1.5f, 1.6f }, 2, 0f, 0f), "RC166e: stepping sideways on its own side of the player is fine");
    Check(YieldPolicy.PathStaysOnOwnSide(new[] { 0f, 0f }, new[] { 3.0f, -3f }, 2, 0f, 0f), "RC166e: the own-side rule applies only within 2.5 m of the player");

    // 17. body ahead: wait for a standing teammate in front, not for one clearing the way or one to the side
    Check(YieldPolicy.BodyAhead(0, 0, 0, 1, 0.1f, 0.6f, 0, 0, false), "RC166e: a standing teammate 0.6 m in front blocks the step");
    Check(!YieldPolicy.BodyAhead(0, 0, 0, 1, 0.1f, 0.6f, 0, 1.0f, false), "RC166e: a teammate walking away in the same direction does not block");
    Check(!YieldPolicy.BodyAhead(0, 0, 0, 1, 0.7f, 0.3f, 0, 0, false) && !YieldPolicy.BodyAhead(0, 0, 0, 1, 0, -0.5f, 0, 0, false), "RC166e: bodies to the side or behind do not block");
    Check(YieldPolicy.BodyAhead(0, 0, 0, 1, 0, 0.9f, 0, 0, true) && !YieldPolicy.BodyAhead(0, 0, 0, 1, 0, 0.9f, 0, 0, false), "RC166e: the player is kept a little farther away (0.95 m) than a teammate (0.8 m)");

    // ---------- RC166f ----------
    // 18. rest after a yield: destinations that bring the follower back toward the player are refused
    Check(YieldPolicy.RestRefuses(1.5f, 1.2f) && !YieldPolicy.RestRefuses(1.5f, 2.5f), "RC166f: resting 1.5 m from the player, PIT's 1.2 m formation spot is refused, a farther one is not");
    Check(YieldPolicy.RestRefuses(5f, 1.2f) && !YieldPolicy.RestRefuses(5f, 2.9f), "RC166f: resting farther away, it may not come closer than 3 m");
    Check(YieldPolicy.RestRelease(2.5f, 2f, 3f) == "playerMoved" && YieldPolicy.RestRelease(0.5f, 7.5f, 3f) == "far" &&
          YieldPolicy.RestRelease(0.5f, 2f, 61f) == "timeout" && YieldPolicy.RestRelease(0.5f, 2f, 3f) == null, "RC166f: rest ends when the player relocates, the follower is far, or after 60 s");

    // 19. four followers in a lane (0.8 m apart), the player touches A; B and C are still walking earlier
    //     yields (their "keep going" options cost 0). All four must get spots in ONE plan, 0.9 m apart.
    px.Clear(); pz.Clear();
    var agents19 = new[] { Ag(0, 0, true, true, 0.75f), Ag(0, -0.8f, true, true, 1.55f), Ag(0, -1.6f, true, true, 2.35f), Ag(0, -2.4f, false, true, 3.15f) };
    var opts19 = new List<GroupYieldPlanner.Option>();
    float[] rings = { 1.0f, 1.2f, 1.8f, 2.5f, 3.5f };
    for (int i = 0; i < 4; i++)
        foreach (float r19 in rings) opts19.Add(Opt(i, 0, agents19[i].Z, 0, agents19[i].Z - r19, r19));
    opts19.Add(Opt(1, 0, -0.8f, 0, -1.8f, 0f));   // B keeps going
    opts19.Add(Opt(2, 0, -1.6f, 0, -2.6f, 0f));   // C keeps going
    var plan19 = GroupYieldPlanner.Assign(agents19, 4, opts19.ToArray(), opts19.Count, px.ToArray(), pz.ToArray());
    bool all19 = true, apart19 = true;
    for (int i = 0; i < 4; i++) if (plan19.Chosen[i] < 0) all19 = false;
    for (int i = 0; i < 4 && all19; i++)
        for (int q = i + 1; q < 4; q++)
            if (MathF.Abs(opts19[plan19.Chosen[i]].Z - opts19[plan19.Chosen[q]].Z) < GroupYieldPlanner.SpotSeparation) apart19 = false;
    Check(all19 && plan19.Moves[3], "RC166f: four followers in a lane all back off together in one plan, including the idle one at the end");
    Check(apart19, "RC166f: their final spots are all at least 0.9 m apart");

    // 20. two followers swapping places head-on is refused even though both final spots are fine
    px.Clear(); pz.Clear();
    var agents20 = new[] { Ag(0, 0, true, true, 1.0f), Ag(0, -1.2f, true, true, 2.2f) };
    var opts20 = new[] { Opt(0, 0, 0, 0, -2.4f, 1f), Opt(1, 0, -1.2f, 0, 1.2f, 1f) };
    var plan20 = GroupYieldPlanner.Assign(agents20, 2, opts20, 2, px.ToArray(), pz.ToArray());
    Check(!(plan20.Chosen[0] >= 0 && plan20.Chosen[1] >= 0), "RC166f: two followers never walk through each other head-on");

    // 21. worst case: 6 followers with 9 options each stays within the search budget and is fast
    px.Clear(); pz.Clear();
    var agents21 = new GroupYieldPlanner.Agent[6];
    var opts21 = new List<GroupYieldPlanner.Option>();
    for (int i = 0; i < 6; i++) agents21[i] = Ag(0.3f * (i % 2), -0.8f * i, i < 3, true, 0.8f + 0.8f * i);
    for (int i = 0; i < 6; i++) for (int k = 0; k < 9; k++) { float ang = k * 0.7f; opts21.Add(Opt(i, agents21[i].X, agents21[i].Z, agents21[i].X + MathF.Sin(ang) * (1f + 0.3f * k), agents21[i].Z - MathF.Cos(ang) * (1f + 0.3f * k), 1f + 0.3f * k)); }
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var plan21 = GroupYieldPlanner.Assign(agents21, 6, opts21.ToArray(), opts21.Count, px.ToArray(), pz.ToArray());
    sw.Stop();
    Console.WriteLine("worst-case group search: " + plan21.Nodes + " nodes, " + sw.Elapsed.TotalMilliseconds.ToString("0.0") + " ms");
    Check(plan21.Nodes <= GroupYieldPlanner.NodeBudget && sw.Elapsed.TotalMilliseconds < 200, "RC166f: the joint search stays within its node budget");

    // 11. walk-ahead path rule
    float reach = YieldPolicy.LeadAheadReach(1.5f);
    Check(MathF.Abs(reach - (YieldPolicy.SweepAheadFor(1.5f) + 0.8f)) < 1e-4f, "RC166c: walk-ahead must reach just past the player's sweep");
    Check(YieldPolicy.LeadAheadPathOk(new[] { 0f, 0f }, new[] { -1f, -6f }, 2, 0f, 0f, reach, out _), "RC166c: straight down the lane away from the player is accepted");
    Check(!YieldPolicy.LeadAheadPathOk(new[] { 0f, 0.8f, 0.8f }, new[] { -1f, 0.2f, -6f }, 3, 0f, 0f, reach, out string w1) && w1 == "leadTowardPlayer", "RC166c: a walk-ahead path that turns back past the player is refused");
    Check(!YieldPolicy.LeadAheadPathOk(new[] { 0f, 0f }, new[] { -1f, -2f }, 2, 0f, 0f, reach, out string w2) && w2 == "leadNotFarEnough", "RC166c: stopping inside the player's sweep is refused");
}

Console.WriteLine("legacy import: read " + r.Read + ", imported " + r.Imported + ", by kind " + string.Join(", ", byKind.Select(kv => kv.Key + " " + kv.Value)));
Console.WriteLine("learning eligibility: " + string.Join(", ", eligible.Select(kv => kv.Key + " " + kv.Value)));
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    passed = true, checks = checks.Count, cases = checks, physicsSimulated = false,
    scope = "RC166 importer, publishing rules, gate, visibility, matching, physical leak rule",
    import = new { r.Read, r.Imported, r.SkippedNoSettledPoints, r.SkippedDisabled, byKind, eligibility = eligible }
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC166 Core v2 skeleton checks");
