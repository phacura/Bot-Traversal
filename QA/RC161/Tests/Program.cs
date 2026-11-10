using System.Text.Json;
using M = BotTraversal.CoreV2.Follow.MovingLeaderFollowPolicy;
using T = BotTraversal.CoreV2.Traversal.TraversalRecoveryPolicy;

// RC161: moving-leader yield to traversal work, no-attempt staging qualification, wall overlap/slide geometry.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

// 1) Moving-leader follow yields to recorded traversal work / BT approach (RC160 regression).
M.Input In(bool work, float distance = 8f, bool active = false)
    => new M.Input(5f, true, false, distance, 12f, 3f, 0f, false, active, true, false, -1f, 100f, work);
var yielded = M.Decide(In(true));
Check(!yielded.Force && !yielded.Active && yielded.Reason == M.Reason.TraversalWorkAhead, "traversal work ahead: no PIT chase onto the entry");
Check(!M.Decide(In(true, active: true)).Active, "traversal work ahead ends an active chase");
Check(!M.Decide(In(true, distance: 11f)).Force, "traversal work ahead blocks force at any distance inside PIT radius");
Check(M.Decide(In(false)).Force, "no traversal work: RC160 chase unchanged");
Check(M.Decide(new M.Input(5f, true, false, 8f, 12f, 3f, 0f, false, false, true, false, -1f, 100f)).Force, "default argument keeps RC160 behaviour");
Check(M.Decide(new M.Input(0f, true, false, 8f, 12f, 3f, 0f, false, false, true, false, -1f, 100f, true)).Reason == M.Reason.Disabled, "setting 0 still reports disabled first");

// 2) No-attempt staging qualification.
Check(T.QualifiesForNoAttemptStaging(false, false, null, false, float.MaxValue), "queue head without a probe qualifies");
foreach (var stage in new[] { "Aligning", "Approaching", "RollingApproach", "NativeEntryAcquisition" })
    Check(T.QualifiesForNoAttemptStaging(false, true, stage, false, float.MaxValue), "entry stage without actuator qualifies: " + stage);
foreach (var stage in new[] { "WalkThrough", "Traversing", "Landing", "NativeDropDown", "Verify", "ExitCommit", "Egress", "WaitingForState", "ForwardHop" })
    Check(!T.QualifiesForNoAttemptStaging(false, true, stage, false, float.MaxValue), "execution stage keeps the ladder: " + stage);
Check(!T.QualifiesForNoAttemptStaging(false, true, "Aligning", true, float.MaxValue), "actuator fired: real failure keeps the ladder");
Check(!T.QualifiesForNoAttemptStaging(true, false, null, false, float.MaxValue), "existing failure sequence keeps its order");
Check(!T.QualifiesForNoAttemptStaging(false, false, null, false, 29.9f), "once per bot+edge per 30 s");
Check(T.QualifiesForNoAttemptStaging(false, false, null, false, 30f), "cooldown boundary inclusive");
Check(!T.QualifiesForNoAttemptStaging(false, true, null, false, float.MaxValue), "unknown probe stage keeps the ladder");

// 3) Initial-overlap detection (Unity: distance 0, normal opposite the sweep).
Check(T.IsInitialOverlap(0f, -1f), "distance 0 + anti-parallel normal is an overlap");
Check(!T.IsInitialOverlap(0.2f, -1f), "positive distance is a real wall");
Check(!T.IsInitialOverlap(0f, -0.5f), "distance 0 with oblique normal is a real contact");
Check(!T.IsInitialOverlap(float.NaN, -1f), "NaN distance is not an overlap");

// 4) Slide direction / budget.
Check(!T.TrySlideDirection(0, 1, 0, -1, out _, out _, out _), "head-on contact does not slide");
Check(T.TrySlideDirection(1, 1, 0, -1, out var sx, out var sz, out var tf) && Math.Abs(sx - 1f) < 1e-4 && Math.Abs(sz) < 1e-4 && Math.Abs(tf - Math.Sqrt(0.5)) < 1e-4, "45 degree contact slides along the wall");
Check(!T.TrySlideDirection(0, 1, 0, 1, out _, out _, out _), "normal not opposing the move: no slide");
Check(!T.TrySlideDirection(0, 1, 0.05f, 0.05f, out _, out _, out _), "degenerate planar normal: no slide");
Check(!T.TrySlideDirection(0, 0, 0, -1, out _, out _, out _), "zero move: no slide");
int sweep = 0;
for (int a = 0; a < 360; a += 5)
for (int b = 0; b < 360; b += 5)
{
    sweep++;
    double ra = a * Math.PI / 180, rb = b * Math.PI / 180;
    float dx = (float)Math.Cos(ra), dz = (float)Math.Sin(ra), nx = (float)Math.Cos(rb), nz = (float)Math.Sin(rb);
    if (T.TrySlideDirection(dx, dz, nx, nz, out var x, out var z, out var f))
    {
        if (Math.Abs(x * nx + z * nz) > 1e-3) throw new Exception("FAIL slide not tangent");
        if (x * dx + z * dz < -1e-3) throw new Exception("FAIL slide reverses motion");
        if (Math.Abs(Math.Sqrt(x * x + z * z) - 1) > 1e-3) throw new Exception("FAIL slide not unit");
        if (f < T.MinSlideTangent - 1e-4) throw new Exception("FAIL slide below tangent minimum");
    }
}
Check(sweep == 72 * 72, "slide geometry sweep " + sweep + " direction/normal pairs");
Check(T.SlideBudget(2f, 1f) == T.MaxSlideMeters, "slide budget capped");
Check(Math.Abs(T.SlideBudget(0.4f, 0.5f) - 0.2f) < 1e-5, "slide budget scales with tangent");
Check(T.SlideBudget(-1f, 1f) == 0f && T.SlideBudget(float.NaN, 1f) == 0f, "invalid distance gives no slide");

File.WriteAllText(args[0], JsonSerializer.Serialize(new { passed = true, checks = checks.Count, cases = checks, slideSweep = sweep, physicsSimulated = false, scope = "RC161 moving-leader yield, no-attempt staging, wall overlap/slide" }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC161 recovery/yield policy checks ({sweep} slide geometry pairs)");
