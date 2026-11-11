using System.Text.Json;
using BotTraversal.CoreV2.TestTools;

// RC167: F12 test tools, pure rules. Hostility, spawn point, crosshair selection, role names and run tracking.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

// ---------- hostility (friendly-neutral) ----------
// ForceFriendly(aIsTest, bIsTest, aIsInfected, bIsInfected, infectedFriendly)
Check(!TestToolsPolicy.ForceFriendly(false, false, false, false, true), "two ordinary bots: untouched (RC167 never changes vanilla hostility)");
Check(!TestToolsPolicy.ForceFriendly(false, false, true, false, true), "infected against an ordinary bot: untouched");
Check(TestToolsPolicy.ForceFriendly(true, false, false, false, true) && TestToolsPolicy.ForceFriendly(false, true, false, false, true), "test bot vs player / PIT follower / ordinary bot: friendly in both directions");
Check(TestToolsPolicy.ForceFriendly(true, true, false, false, false), "two test bots: always friendly");
Check(TestToolsPolicy.ForceFriendly(true, true, true, true, false), "two infected test bots stay friendly even with infected friendliness off");
Check(TestToolsPolicy.ForceFriendly(true, false, false, true, true) && TestToolsPolicy.ForceFriendly(false, true, true, false, true), "test bot vs infected: friendly by default (both directions)");
Check(!TestToolsPolicy.ForceFriendly(true, false, false, true, false) && !TestToolsPolicy.ForceFriendly(false, true, true, false, false), "test bot vs infected: left to the game when infected friendliness is off");
Check(TestToolsPolicy.IsInfectedRole("infectedAssault") && TestToolsPolicy.IsInfectedRole("InfectedTagilla") && !TestToolsPolicy.IsInfectedRole("assault") && !TestToolsPolicy.IsInfectedRole(null) && !TestToolsPolicy.IsInfectedRole(""), "infected roles are recognised by prefix");

// ---------- spawn point ----------
Check(TestToolsPolicy.AcceptSpawnPoint(1.0f, 1.2f, 0.5f), "NavMesh point next to the hit is accepted");
Check(!TestToolsPolicy.AcceptSpawnPoint(10.0f, 1.0f, 0.5f), "a hit on a roof, 9 m above the NavMesh, is refused");
Check(!TestToolsPolicy.AcceptSpawnPoint(1.0f, 1.0f, 2.5f), "a NavMesh point 2.5 m away across a fence is refused");
Check(TestToolsPolicy.AcceptSpawnPoint(1.0f, 3.0f, 2.0f) && !TestToolsPolicy.AcceptSpawnPoint(1.0f, 3.1f, 1.0f), "limits are 2 m planar and 2 m vertical");

// ---------- crosshair selection ----------
Check(Math.Abs(TestToolsPolicy.RayDistance(0, 0, 0, 0, 0, 1, 3, 0, 10, out float along1) - 3f) < 1e-4f && Math.Abs(along1 - 10f) < 1e-4f, "ray distance: a point 3 m beside a ray at 10 m");
Check(TestToolsPolicy.RayDistance(0, 0, 0, 0, 0, 5, 0, 0, 4, out float along2) < 1e-4f && Math.Abs(along2 - 4f) < 1e-4f, "ray direction is normalised");
Check(TestToolsPolicy.RayDistance(0, 0, 0, 0, 0, 0, 1, 1, 1, out _) == float.MaxValue, "a zero ray matches nothing");
var xs = new[] { 5f, 0.5f, -0.2f, 0.1f };
var ys = new[] { 1f, 1f, 1f, 1f };
var zs = new[] { 20f, 30f, -5f, 300f };
Check(TestToolsPolicy.PickNearestToRay(xs, ys, zs, 4, 0, 1, 0, 0, 0, 1) == 1, "pick: nearest to the ray wins; behind the camera and beyond 200 m are ignored");
Check(TestToolsPolicy.PickNearestToRay(new[] { 20f }, new[] { 1f }, new[] { 20f }, 1, 0, 1, 0, 0, 0, 1) == -1, "pick: a bot 20 m to the side is not selected");
Check(TestToolsPolicy.PickNearestToRay(new[] { 1f, -1f }, new[] { 1f, 1f }, new[] { 40f, 10f }, 2, 0, 1, 0, 0, 0, 1) == 1, "pick: equal distance to the ray goes to the nearer bot");
Check(TestToolsPolicy.PickNearestToRay(xs, ys, zs, 0, 0, 1, 0, 0, 0, 1) == -1, "pick: nobody, nothing");

// ---------- role names ----------
Check(TestToolsPolicy.RoleDisplayName("assault", 1, 999) == "Scav (assault)", "role: Scav");
Check(TestToolsPolicy.RoleDisplayName("pmcBEAR", 49, 999) == "PMC BEAR (pmcBEAR)", "role: PMC BEAR");
Check(TestToolsPolicy.RoleDisplayName("bossKolontay", 80, 999) == "Kolontay (bossKolontay)", "role: a known boss");
Check(TestToolsPolicy.RoleDisplayName("followerBigPipe", 40, 999) == "Follower Big Pipe (followerBigPipe)", "role: an unlisted vanilla role is split into words");
Check(TestToolsPolicy.RoleDisplayName("BlackDivAssault", 848420, 999) == "Black Div Assault (BlackDivAssault, custom)", "role: a BlackDiv custom value is marked custom");
Check(TestToolsPolicy.RoleDisplayName("untarAssault", 1170, 999).EndsWith("custom)") && TestToolsPolicy.RoleDisplayName("ruafBoss", 848400, 999).EndsWith("custom)"), "role: UNTAR and RUAF values are marked custom");
Check(TestToolsPolicy.RoleDisplayName("", 0, 999) == "?" && TestToolsPolicy.RoleDisplayName("x", 0, 999) == "X (x)", "role: empty and one-letter names do not break");

// ---------- run tracker ----------
{
    // 100 m run, walking 1.5 m/s along z
    var t = new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 0, 100);
    Check(Math.Abs(t.InitialDistance - 100f) < 1e-3f && Math.Abs(t.TimeoutSeconds - 400f) < 1e-3f, "run: 100 m gets a 400 s limit (4 s per metre)");
    string end = null; float time = 0, z = 0;
    while (end == null && time < 200) { time += 0.5f; z += 0.75f; end = t.Update(time, 0, 0, z); }
    Check(end == "arrived" && z >= 98f && z < 100f, "run: arrives within 2 m of the target");
    Check(Math.Abs(t.Walked - z) < 0.5f && t.Stalls == 0, "run: walked distance is tracked and a clean walk has no stalls");
}
{
    var near = new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 0, 5);
    Check(Math.Abs(near.TimeoutSeconds - 45f) < 1e-3f, "run: a short run keeps the 45 s minimum limit");
    var far = new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 0, 1000);
    Check(Math.Abs(far.TimeoutSeconds - 600f) < 1e-3f, "run: the limit is capped at 600 s");
    Check(new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 0, 100).Update(1000f, 0, 0, 10) == "timeout", "run: past the limit the run times out");
    var wrongFloor = new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 10, 50);
    Check(wrongFloor.Update(1f, 0, 0, 49.5f) == null, "run: within 2 m planar but 10 m below the target is not arrival");
}
{
    // walk 10 m, stand still 12 s, walk 10 m: one stall of about 12 s
    var t = new TestToolsPolicy.RunTracker(0f, 0, 0, 0, 0, 0, 200);
    float time = 0, z = 0;
    for (; z < 10; z += 1f) { time += 1f; t.Update(time, 0, 0, z); }
    float stillFrom = time;
    for (int i = 0; i < 12; i++) { time += 1f; t.Update(time, 0, 0, z); }
    Check(t.Stalls == 1 && t.Stalled, "run: 12 s without 1 m of progress is one stall, still in progress");
    Check(Math.Abs(t.LongestStallAt(time) - (time - stillFrom + 1)) < 2.5f, "run: the stall in progress is included in the longest stall");
    for (int i = 0; i < 10; i++) { time += 1f; z += 1f; t.Update(time, 0, 0, z); }
    Check(t.Stalls == 1 && !t.Stalled && t.LongestStall > 8f && t.LongestStall < 16f, "run: walking again ends the stall; it is counted once");
    for (int i = 0; i < 7; i++) { time += 1f; t.Update(time, 0, 0, z); }
    Check(t.Stalls == 1, "run: 7 s standing after a restart is below the 8 s stall window");
    time += 1f; t.Update(time, 0, 0, z);
    Check(t.Stalls == 2, "run: a second 8 s halt is a second stall");
}

Console.WriteLine("RC167 test tools: " + checks.Count + " checks");
File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    passed = true, checks = checks.Count, cases = checks, physicsSimulated = false,
    scope = "RC167 F12 test tools: hostility rule, spawn point, crosshair pick, role names, run tracker"
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC167 test tool checks");
