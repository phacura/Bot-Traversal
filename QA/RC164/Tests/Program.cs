using System.Text.Json;
using BotTraversal.CoreV2.Arbitration;
using P = BotTraversal.CoreV2.Arbitration.LivenessPolicy;

// RC164: eight-second guarantee (LivenessPolicy). Unit checks, a bounded-latency sweep, and a replay of
// the RC163 raid (1 Hz followerSnapshot) where Leon stood still for 10 s and Chris ran the wrong way.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

// ---------- HasGoal ----------
Check(!P.HasGoal(6f, 2f, 1f, 5f), "leader moving, bot 6 m away (inside moving-follow 5+2): no goal");
Check(P.HasGoal(7.5f, 2f, 1f, 5f), "leader moving, bot 7.5 m away: goal");
Check(!P.HasGoal(11f, 0f, 1f, 5f), "leader idle, bot 11 m away (PIT settle radius): no goal");
Check(P.HasGoal(13f, 0f, 1f, 5f), "leader idle, bot 13 m away: goal");
Check(!P.HasGoal(11f, 2f, 1f, 0f), "moving-follow disabled: PIT radius applies while the leader moves");
Check(P.HasGoal(5.5f, 2f, 1f, 1f), "moving-follow 1 m: minimum engage distance 5 m");
Check(!P.HasGoal(float.NaN, 2f, 1f, 5f), "NaN distance: no goal");
Check(!P.HasGoal(500f, 0f, 1f, 5f), "leader 500 m away (extract / transit / PIT teleport): not a follow situation");

// ---------- Evaluate ----------
P.Sample[] Line(float speed, float dirX, float dirZ, float moveX, float moveZ, int n = 9, float dt = 0.5f)
{
    var s = new P.Sample[n];
    for (int i = 0; i < n; i++) s[i] = new P.Sample(i * dt, moveX * speed * i * dt, moveZ * speed * i * dt, dirX, dirZ, true);
    return s;
}
var still = Line(0f, 1f, 0f, 1f, 0f);
Check(P.Evaluate(still, still.Length, 4f, out _, out _) == P.Verdict.Stalled, "standing still with a direction: stalled");
var follow = Line(3f, 1f, 0f, 1f, 0f);
Check(P.Evaluate(follow, follow.Length, 4f, out float fp, out _) == P.Verdict.Healthy && fp > 11f, "running along the path direction: healthy");
var away = Line(3f, 1f, 0f, -1f, 0f);
Check(P.Evaluate(away, away.Length, 4f, out _, out _) == P.Verdict.WrongDirection, "running against the path direction: wrong direction");
var slow = Line(0.2f, 1f, 0f, 1f, 0f);
Check(P.Evaluate(slow, slow.Length, 4f, out _, out _) == P.Verdict.Stalled, "creeping at 0.2 m/s (0.8 m in 4 s): stalled");
var crawl = Line(0.3f, 1f, 0f, 1f, 0f);
Check(P.Evaluate(crawl, crawl.Length, 4f, out _, out _) == P.Verdict.Healthy, "walking at 0.3 m/s (1.2 m in 4 s): healthy");
// Route replay: the bot walks toward its mission entry (+z) while the NavMesh path to the leader points
// the other way (-z). Moving along the mission direction is progress; moving away from both is not.
{
    var a = new P.Sample[9]; var w = new P.Sample[9];
    for (int i = 0; i < 9; i++)
    {
        a[i] = new P.Sample(i * 0.5f, 0f, 3f * i * 0.5f, 0f, -1f, true).WithSecond(0f, 1f, true);
        w[i] = new P.Sample(i * 0.5f, -2.1f * i * 0.5f, -2.1f * i * 0.5f, 1f, 0f, true).WithSecond(0f, 1f, true);
    }
    Check(P.Evaluate(a, 9, 4f, out _, out _) == P.Verdict.Healthy, "replaying the leader's route toward the mission entry (away from the NavMesh path): healthy");
    Check(P.Evaluate(w, 9, 4f, out _, out _) == P.Verdict.WrongDirection, "moving away from both the leader path and the mission entry: wrong direction");
}
// Detour: the path first leads away from the leader (dir points -x) and the bot follows it.
var detour = Line(3f, -1f, 0f, -1f, 0f);
Check(P.Evaluate(detour, detour.Length, 4f, out _, out _) == P.Verdict.Healthy, "following a detour that leads away from the leader: healthy");
var shortWin = Line(3f, 1f, 0f, 1f, 0f, n: 6);
Check(P.Evaluate(shortWin, shortWin.Length, 2.5f, out _, out _) == P.Verdict.Insufficient, "under 3.5 s of history: insufficient");
var noDir = Line(3f, 1f, 0f, 1f, 0f);
for (int i = 0; i < noDir.Length; i++) noDir[i].HasDir = false;
Check(P.Evaluate(noDir, noDir.Length, 4f, out _, out _) == P.Verdict.Stalled, "no direction at all: no credited progress (stalled)");

// ---------- Advance ----------
{
    var st = P.State.Fresh;
    var a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Hard, 0f, true);
    Check(a.Fire == 0 && st.CountFrom == 0f, "hard exemption: nothing fires, counting restarts");
    a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 1f, true);
    Check(a.Fire == 0 && Math.Abs(a.UnhealthyFor - 1f) < 1e-4, "unhealthy counted from the end of the exemption, not the window start");
    a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 4f, true);
    Check(a.Fire == 1, "4 s unhealthy: stage 1");
    a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 6f, true);
    Check(a.Fire == 0, "between 4 and 8 s: no repeat");
    a = P.Advance(ref st, P.Verdict.WrongDirection, P.Exemption.None, 8f, true);
    Check(a.Fire == 2, "8 s unhealthy: stage 2");
    a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 9f, true);
    Check(a.Fire == 0, "stage 2 does not repeat within 3 s");
    a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 11f, true);
    Check(a.Fire == 2, "stage 2 retries after 3 s if still unhealthy");
    // RC165 migration: an open episode clears only after ClearHoldSeconds (4 s) of continuous progress.
    a = P.Advance(ref st, P.Verdict.Healthy, P.Exemption.None, 12f, true);
    Check(a.Fire == 0 && st.EpisodeOpen, "RC165: one healthy evaluation does not clear an open episode");
    a = P.Advance(ref st, P.Verdict.Healthy, P.Exemption.None, 16f, true);
    Check(a.Fire == 0 && st.Stage == 0 && st.UnhealthySince < 0f, "sustained progress (4 s) clears the episode");
}
{
    var st = P.State.Fresh;
    P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Hard, 0f, true);
    int fired1 = 0;
    for (float t = 0.5f; t <= 16f; t += 0.5f)
    {
        var a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, t, false);
        Check(a.Fire != 2, "leader near (canFinal=false): never stage 2 at t=" + t);
        if (a.Fire == 1) fired1++;
    }
    Check(fired1 == 4, "leader near: stage 1 repeats every 4 s instead of stage 2 (4, 8, 12, 16 s)");
}
{
    var st = P.State.Fresh;
    P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Hard, 0f, true);
    int firstFire = -1; float firstAt = -1f;
    for (float t = 0.5f; t <= 30f; t += 0.5f)
    {
        var a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Soft, t, true);
        if (a.Fire != 0 && firstFire < 0) { firstFire = a.Fire; firstAt = t; }
    }
    Check(firstFire == 2 && firstAt >= 20f && firstAt <= 20.5f, "soft wait with no progress is capped at 20 s, then stage 2 directly (at " + firstAt + ")");
}
{
    var st = P.State.Fresh;
    P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Soft, 0f, true);
    var a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, 0.5f, true);
    Check(a.Fire == 0 && a.UnhealthyFor <= 0.5f + 1e-4, "right after a soft wait (a climb that barely moved the body) the bot is not judged at once");
}
{
    var st = P.State.Fresh;
    var a = P.Advance(ref st, P.Verdict.Insufficient, P.Exemption.None, 1f, true);
    Check(a.Fire == 0 && st.UnhealthySince < 0f, "insufficient history: no state change");
}

// ---------- Bounded latency sweep ----------
// From the moment a bot has a goal and stops progressing, stage 1 must fire by 4 s and stage 2 by 8 s,
// for any sampling phase and any 0.25-1.0 s sample interval.
int sweeps = 0;
foreach (float dt in new[] { 0.25f, 0.5f, 0.75f, 1.0f })
    for (float phase = 0f; phase < dt; phase += 0.05f)
    {
        var st = P.State.Fresh;
        float onset = 10f + phase;
        P.Advance(ref st, P.Verdict.Stalled, P.Exemption.Hard, onset, true);
        float s1 = -1f, s2 = -1f;
        for (float t = onset + dt; t <= onset + 12f; t += dt)
        {
            var a = P.Advance(ref st, P.Verdict.Stalled, P.Exemption.None, t, true);
            if (a.Fire == 1 && s1 < 0f) s1 = t - onset;
            if (a.Fire == 2 && s2 < 0f) s2 = t - onset;
        }
        if (!(s1 >= 4f - 1e-3 && s1 <= 4f + dt + 1e-3)) throw new Exception($"FAIL stage1 latency {s1} dt={dt} phase={phase}");
        if (!(s2 >= 8f - 1e-3 && s2 <= 8f + dt + 1e-3)) throw new Exception($"FAIL stage2 latency {s2} dt={dt} phase={phase}");
        sweeps++;
    }
Check(sweeps > 40, $"bounded latency: stage 1 at 4 s and stage 2 at 8 s (+1 sample) across {sweeps} interval/phase combinations");

// ---------- RC163 raid replay ----------
var fixture = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rc163-snapshots.json")));
var report = new Dictionary<string, object>();
var firesByBot = new Dictionary<string, List<(float t, int stage, string reason)>>();
foreach (var bot in fixture.RootElement.GetProperty("bots").EnumerateObject())
{
    var rows = bot.Value.EnumerateArray().ToList();
    var samples = new P.Sample[24]; int count = 0;
    var st = P.State.Fresh;
    var fires = new List<(float, int, string)>();
    float prevLx = float.NaN, prevLz = float.NaN, prevT = 0f;
    foreach (var r in rows)
    {
        float t = r.GetProperty("t").GetSingle();
        var b = r.GetProperty("bot"); var l = r.GetProperty("leader");
        float bx = b[0].GetSingle(), bz = b[2].GetSingle(), lx = l[0].GetSingle(), lz = l[2].GetSingle();
        float by = b[1].GetSingle(), ly = l[1].GetSingle();
        float leaderSpeed = float.IsNaN(prevLx) ? 0f : MathF.Sqrt((lx - prevLx) * (lx - prevLx) + (lz - prevLz) * (lz - prevLz)) / Math.Max(0.01f, t - prevT);
        prevLx = lx; prevLz = lz; prevT = t;
        bool hasDir = false; float dx = 0f, dz = 0f;
        string status = r.GetProperty("status").ValueKind == JsonValueKind.String ? r.GetProperty("status").GetString()! : "none";
        if (status != "PathInvalid")
            foreach (var c in r.GetProperty("corners").EnumerateArray().Skip(1))
            {
                float cx = c[0].GetSingle(), cz = c[2].GetSingle();
                if (MathF.Sqrt((cx - bx) * (cx - bx) + (cz - bz) * (cz - bz)) >= 0.3f && P.TryDirection(bx, bz, cx, cz, out dx, out dz)) { hasDir = true; break; }
            }
        if (!hasDir) hasDir = P.TryDirection(bx, bz, lx, lz, out dx, out dz);
        if (count == samples.Length) { Array.Copy(samples, 1, samples, 0, samples.Length - 1); count--; }
        var sample = new P.Sample(t, bx, bz, dx, dz, hasDir);
        if (r.TryGetProperty("mission", out var mt) && mt.ValueKind == JsonValueKind.Array &&
            P.TryDirection(bx, bz, mt[0].GetSingle(), mt[2].GetSingle(), out float m2x, out float m2z))
            sample = sample.WithSecond(m2x, m2z, true);
        samples[count++] = sample;
        float dist = MathF.Sqrt((lx - bx) * (lx - bx) + (ly - by) * (ly - by) + (lz - bz) * (lz - bz));
        bool goal = P.HasGoal(dist, leaderSpeed, 1.0f, 5f);
        bool hard = !goal || r.GetProperty("combat").GetBoolean() || (r.GetProperty("cmd").GetString() ?? "None") != "None";
        bool soft = r.GetProperty("queue").GetBoolean() || r.GetProperty("probe").GetBoolean();
        var verdict = P.Evaluate(samples, count, t, out _, out _);
        var step = P.Advance(ref st, verdict, hard ? P.Exemption.Hard : soft ? P.Exemption.Soft : P.Exemption.None, t, dist > P.FinalMinLeaderDistance);
        if (step.Fire != 0) fires.Add((t, step.Fire, step.Reason));
    }
    firesByBot[bot.Name] = fires;
    report[bot.Name] = fires.Select(f => new { t = f.Item1, stage = f.Item2, reason = f.Item3 }).ToList();
}

List<(float t, int stage, string reason)> FiresOf(string name) => firesByBot.First(kv => kv.Key.Contains(name)).Value;
var leon = FiresOf("Leon").Where(f => f.t >= 228f && f.t <= 250f).ToList();
Check(leon.Any(f => f.stage == 1), "RC163 Leon 233-243 s (PathPartial, standing still while the leader leaves): stage 1 fires");
Check(leon.Any(f => f.stage == 2 && f.t <= 242f), "RC163 Leon: stage 2 (recovery teleport) by 242 s instead of standing still past 248 s");
var chris = FiresOf("Chris").Where(f => f.t >= 495f && f.t <= 515f).ToList();
Check(chris.Any(f => f.reason.StartsWith("wrongDirection")), "RC163 Chris 501-509 s (running away from the leader on a complete path): wrong direction detected");
Check(chris.Any(f => f.stage == 2 && f.t <= 511f), "RC163 Chris: stage 2 by 511 s instead of ending 27 m away");
var falsePositive347 = firesByBot.Where(kv => kv.Key == "Ghost" || kv.Key == "Knight")
    .SelectMany(kv => kv.Value).Where(f => f.t >= 345f && f.t <= 356f && f.stage == 2).ToList();
Check(falsePositive347.Count == 0, "RC163 Ghost/Knight 345-356 s (replaying the leader's route after F4 while the NavMesh detours): no stage 2");

int totalFinals = firesByBot.Values.Sum(v => v.Count(f => f.stage == 2));
int totalKicks = firesByBot.Values.Sum(v => v.Count(f => f.stage == 1));
// An episode is a run of fires without a 6 s gap. In game a stage-2 teleport ends its episode; the
// replay cannot move the body, so the repeated stage-2 retries inside one episode are an artifact.
int episodes = 0, finalEpisodes = 0;
var episodeList = new List<object>();
foreach (var kv in firesByBot)
{
    float last = -100f; bool hasFinal = false; float start = 0f;
    void Close() { if (last > 0f) { episodes++; if (hasFinal) finalEpisodes++; episodeList.Add(new { bot = kv.Key, start, end = last, final = hasFinal }); } }
    foreach (var f in kv.Value)
    {
        if (f.t - last > 6f) { Close(); start = f.t; hasFinal = false; }
        if (f.stage == 2) hasFinal = true;
        last = f.t;
    }
    Close();
}
Console.WriteLine($"RC163 full-raid replay (queue/probe soft exemptions reconstructed from events): fires stage1={totalKicks} stage2={totalFinals}; episodes={episodes}, reaching stage 2={finalEpisodes}");
foreach (var kv in firesByBot)
    Console.WriteLine("  " + kv.Key + ": " + string.Join(", ", kv.Value.Select(f => $"{f.t:0.0}s/S{f.stage}/{f.reason}")));

File.WriteAllText(args[0], JsonSerializer.Serialize(new
{
    passed = true,
    checks = checks.Count,
    cases = checks,
    physicsSimulated = false,
    scope = "RC164 eight-second guarantee policy, bounded latency, RC163 raid replay",
    rc163Replay = new { stage1Fires = totalKicks, stage2Fires = totalFinals, episodes, finalEpisodes, episodeList, fires = report }
}, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC164 liveness watchdog checks");
