using System.Text.Json;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Topology;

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
Check(r.Imported + r.SkippedNoSettledPoints + r.SkippedDisabled + r.SkippedUnknownKind == r.Read, "every record is accounted for");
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
Check(PublishPolicy.Eligibility(E(EdgeKind.DropDown, 0, -3, 2, 1, 0)) == "tooFewNativeSuccesses", "DropDown needs 2 native successes");
Check(PublishPolicy.Eligibility(E(EdgeKind.Jump, 0, 0, 3, 2, 0)) == "tooFewNativeSuccesses", "Jump needs 3 native successes");
Check(PublishPolicy.Eligibility(E(EdgeKind.Vault, 0, 0, 1.5f, 4, 2)) == "failureRateTooHigh", "Vault with 2 of 6 failed (33%) is not published");
Check(PublishPolicy.Eligibility(E(EdgeKind.WalkThrough, 0, 0, 350, 5, 0)) == "spanImplausible", "a 350 m WalkThrough record is rejected");
Check(PublishPolicy.Eligibility(E(EdgeKind.DropDown, 0, 1.5f, 2, 5, 0)) == "spanImplausible", "a DropDown that goes up is rejected");
Check(PublishPolicy.Eligibility(E(EdgeKind.Climb, 0, 1.2f, 1.2f, 3, 0)) == null, "a 1.2 m climb with 3 successes is eligible");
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

Console.WriteLine("legacy import: read " + r.Read + ", imported " + r.Imported + ", by kind " + string.Join(", ", byKind.Select(kv => kv.Key + " " + kv.Value)));
Console.WriteLine("learning eligibility: " + string.Join(", ", eligible.Select(kv => kv.Key + " " + kv.Value)));
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    passed = true, checks = checks.Count, cases = checks, physicsSimulated = false,
    scope = "RC166 importer, publishing rules, gate, visibility, matching, physical leak rule",
    import = new { r.Read, r.Imported, r.SkippedNoSettledPoints, r.SkippedDisabled, byKind, eligibility = eligible }
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC166 Core v2 skeleton checks");
