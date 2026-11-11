using System.Text.Json;
using BotTraversal.Core;
using BotTraversal.CoreV2.Crowd;
using Y = BotTraversal.CoreV2.Crowd.YieldPolicy;
using L = BotTraversal.CoreV2.Arbitration.LivenessPolicy;

// RC165: collision yield policy, traversal-lane geometry, portal read-only view, watchdog fixes.
var checks = new List<string>();
void Check(bool ok, string label) { if (!ok) throw new Exception("FAIL " + label); checks.Add(label); }

Y.Body Bot(int id, float x, float z, YieldPriority p = YieldPriority.Stationary, float vx = 0, float vz = 0, bool canYield = true)
    => new Y.Body { Id = id, X = x, Z = z, VX = vx, VZ = vz, Radius = 0.35f, Priority = p, CanYield = canYield, IsPlayer = false };
Y.Body Player(float x, float z, float vx = 0, float vz = 0)
    => new Y.Body { Id = int.MinValue, X = x, Z = z, VX = vx, VZ = vz, Radius = 0.35f, Priority = YieldPriority.Player, CanYield = false, IsPlayer = true };
Y.Decision Decide(Y.Body self, Y.Body other, float now = 10f, float lastYield = -100f, float lastDirX = 0f, float lastDirZ = 0f, float lastDirAt = -100f, bool hold = false, float dist = 1.0f)
    => Y.Decide(new Y.Input { Self = self, Other = other, Now = now, LastYieldAt = lastYield, LastDirX = lastDirX, LastDirZ = lastDirZ, LastDirAt = lastDirAt, HoldCommand = hold, Distance = dist });

// ---------- who yields ----------
Check(Y.MustGiveWay(Bot(1, 0, 0), Player(1, 0)), "a stationary follower gives way to the player");
Check(!Y.MustGiveWay(Player(0, 0), Bot(1, 1, 0)), "the player never gives way");
Check(!Y.MustGiveWay(Bot(1, 0, 0, canYield: false), Player(1, 0)), "a busy follower (traversal, queue, combat, command) does not yield");
Check(Y.MustGiveWay(Bot(1, 0, 0, YieldPriority.Stationary), Bot(2, 1, 0, YieldPriority.Executing)), "stationary gives way to a bot executing a traversal");
Check(Y.MustGiveWay(Bot(1, 0, 0, YieldPriority.Stationary), Bot(2, 1, 0, YieldPriority.PortalHolder)), "stationary gives way to a bot holding a portal");
Check(Y.MustGiveWay(Bot(1, 0, 0, YieldPriority.Stationary), Bot(2, 1, 0, YieldPriority.Moving)), "stationary gives way to a moving bot");
Check(!Y.MustGiveWay(Bot(1, 0, 0, YieldPriority.Moving), Bot(2, 1, 0, YieldPriority.Stationary)), "a moving bot keeps right of way over a stationary one");
int pairs = 0;
var priorities = Enum.GetValues<YieldPriority>().Where(p => p != YieldPriority.Player).ToArray();
foreach (var pa in priorities)
    foreach (var pb in priorities)
        for (int ia = -3; ia <= 3; ia++)
            for (int ib = -3; ib <= 3; ib++)
            {
                if (ia == ib) continue;
                var a = Bot(ia, 0, 0, pa); var b = Bot(ib, 0.5f, 0, pb);
                bool ab = Y.MustGiveWay(a, b), ba = Y.MustGiveWay(b, a);
                if (ab && ba) throw new Exception($"FAIL mutual yield {pa}/{ia} vs {pb}/{ib}");
                if (!ab && !ba) throw new Exception($"FAIL nobody yields {pa}/{ia} vs {pb}/{ib}");
                pairs++;
            }
Check(pairs > 500, $"exactly one of two followers gives way, never both ({pairs} priority/id pairs)");

// ---------- contact ----------
Check(Y.Touching(Bot(1, 0, 0), Player(0.8f, 0), out var r1) && r1 == "contact", "bodies 0.8 m apart (radii 0.35+0.35+0.25): contact");
Check(!Y.Touching(Bot(1, 0, 0), Player(1.2f, 0), out _), "bodies 1.2 m apart, nobody moving: clear");
Check(Y.Touching(Bot(1, 0, 0), Player(0.88f, 0.2f, vx: -1.2f), out var r2) && (r2 == "playerApproach" || r2 == "contact"), "player walking at a follower 0.9 m ahead: yield");
Check(!Y.Touching(Bot(1, 0, 0), Player(0.85f, 0.4f, vx: 1.2f), out var r3) || r3 == "contact", "player walking away: no approach trigger");
Check(Y.Touching(Bot(1, 0, 0), Player(1.6f, 0, vx: -2.5f), out var r4) && r4 == "predicted", "player 1.6 m away running at 2.5 m/s toward the follower: predicted contact within 0.6 s");
// RC165e migration: the player is predicted 1.2 s ahead (was 0.6 s), so 3 m at 2.5 m/s now triggers.
Check(Y.Touching(Bot(1, 0, 0), Player(3.0f, 0, vx: -2.5f), out var r5) && r5 == "predicted", "RC165e: player 3 m away running at 2.5 m/s is predicted within 1.2 s");
Check(!Y.Touching(Bot(1, 0, 0), Player(4.5f, 0, vx: -2.5f), out _), "player 4.5 m away: contact beyond 1.2 s is ignored");
Check(!Y.Touching(Bot(1, 0, 0), Bot(2, 2.5f, 0, YieldPriority.Moving, vx: -2.5f), out _) && Y.Touching(Bot(1, 0, 0), Player(2.5f, 0, vx: -2.5f), out _),
      "a follower 2.5 m away at 2.5 m/s is not predicted (0.6 s horizon) while the player at the same range is (1.2 s)");
Check(Y.Touching(Bot(1, 0, 0), Player(1.5f, 0.3f, vx: -1.0f), out var r7) && r7 == "playerApproach", "RC165e: the player walking at a follower 1.5 m away is noticed (approach range 1.6 m)");
Check(!Y.Touching(Bot(1, 0, 0), Player(1.6f, 1.5f, vx: -2.5f), out _), "player passing 1.5 m to the side: no contact");

// ---------- where to ----------
var d1 = Decide(Bot(1, 0, 0.3f), Player(0.6f, 0, vx: -1.5f));
Check(d1.Yield && d1.First.Side != Y.SideBack && d1.Third.Side == Y.SideBack, "player moving through: step to a side first, back last");
Check(Math.Abs(d1.First.X) < 1e-4f && Math.Abs(Math.Abs(d1.First.Z) - 1f) < 1e-4f, "side step is perpendicular to the player's travel direction");
Check(d1.First.Z > 0f, "keeps the side the follower already stands on (+z)");
var d2 = Decide(Bot(1, 0, -0.3f), Player(0.6f, 0, vx: -1.5f));
Check(d2.First.Z < 0f, "follower on the other side steps the other way (-z)");
// RC165b: memory is the world direction of the last step (+z here), not a relative side label.
var d3 = Decide(Bot(1, 0, -0.3f), Player(0.6f, 0, vx: -1.5f), lastDirX: 0f, lastDirZ: 1f, lastDirAt: 8f);
Check(d3.First.Z > 0f, "side memory: within 6 s the follower steps the same world way again (+z) instead of flipping");
var d4 = Decide(Bot(1, 0, -0.3f), Player(0.6f, 0, vx: -1.5f), lastDirX: 0f, lastDirZ: 1f, lastDirAt: 2f);
Check(d4.First.Z < 0f, "side memory expires after 6 s");
var d3b = Decide(Bot(1, 0, -0.3f), Player(-0.6f, 0, vx: 1.5f), lastDirX: 0f, lastDirZ: 1f, lastDirAt: 8f);
Check(d3b.First.Z > 0f, "RC165b: the remembered world direction holds even when the other body travels the opposite way");
var d5 = Decide(Bot(1, 0, 0), Bot(2, 0.5f, 0, YieldPriority.Moving, 0, 0));
Check(d5.Yield && d5.First.Side == Y.SideBack && d5.First.X < 0f, "other body standing still: step straight away first");
// RC165e migration: yielding to the player repeats after 0.25 s; between followers the 1.5 s cooldown stays.
Check(Decide(Bot(1, 0, 0), Player(0.6f, 0), now: 10f, lastYield: 9.9f).Yield == false, "cooldown to the player: no new yield within 0.25 s");
Check(Decide(Bot(1, 0, 0), Player(0.6f, 0), now: 10f, lastYield: 9.7f).Yield, "RC165e: after 0.25 s the follower yields to the player again");
Check(Decide(Bot(1, 0, 0), Bot(2, 0.6f, 0, YieldPriority.Moving), now: 10f, lastYield: 9f).Yield == false, "cooldown between followers: no new yield within 1.5 s");
Check(Decide(Bot(1, 0, 0), Bot(2, 0.6f, 0, YieldPriority.Moving), now: 10f, lastYield: 8.4f).Yield, "between followers a new yield is allowed after 1.5 s");
Check(Math.Abs(Decide(Bot(1, 0, 0), Player(0.6f, 0), hold: true, dist: 1.5f).Distance - 0.5f) < 1e-4f, "Hold command: at most 0.5 m");
Check(Math.Abs(Decide(Bot(1, 0, 0), Player(0.6f, 0), dist: 3f).Distance - 1.5f) < 1e-4f, "distance clamped to 1.5 m");
Check(Math.Abs(Decide(Bot(1, 0, 0), Player(0.6f, 0), dist: 0.2f).Distance - 0.8f) < 1e-4f, "distance clamped to 0.8 m");
Check(!Decide(Bot(1, 0, 0, canYield: false), Player(0.6f, 0)).Yield, "busy follower: no yield even in contact");
Check(!Decide(Bot(1, 0, 0), Player(2f, 0)).Yield, "no contact: no yield");

// ---------- RC165d NavMesh spot scoring ----------
Y.SpotInput Sp(float sx, float sz, float tx, float tz, float tdx, float tdz, bool moving, float px, float pz, float path = -1f, float nearest = 9f, float ldx = 0, float ldz = 0, bool hasLast = false)
    => new Y.SpotInput { SelfX = sx, SelfZ = sz, ThreatX = tx, ThreatZ = tz, ThreatDirX = tdx, ThreatDirZ = tdz, ThreatMoving = moving,
        SpotX = px, SpotZ = pz, PathLength = path >= 0 ? path : MathF.Sqrt((px - sx) * (px - sx) + (pz - sz) * (pz - sz)), NearestOther = nearest,
        LastDirX = ldx, LastDirZ = ldz, HasLastDir = hasLast };
string Rej(Y.SpotInput i) { Y.ScoreSpot(i, out _, out var r); return r ?? "ok"; }
// RC165c raid, counter lane along z (x = 417.6..418.1): Leon 28.26, Chris 28.99, Ghost 29.70, player 31.0
// pressing toward -z, Knight 31.88. Ghost must not stop 1 m behind itself (still in the player's path).
Check(Rej(Sp(417.76f, 29.70f, 417.97f, 31.0f, 0, -1, true, 417.7f, 28.7f)) == "inThreatPath", "counter case: a spot 1 m down the lane is still in the player's path");
Check(Rej(Sp(417.76f, 29.70f, 417.97f, 31.0f, 0, -1, true, 417.7f, 27.9f, nearest: 0.4f)) == "occupied", "counter case: a spot next to Chris is occupied");
Check(Rej(Sp(417.76f, 29.70f, 417.97f, 31.0f, 0, -1, true, 419.6f, 29.4f, path: 2.6f)) == "ok", "counter case: an opening 1.9 m to the side reached by a 2.6 m NavMesh path is accepted");
Check(Rej(Sp(417.76f, 29.70f, 417.97f, 31.0f, 0, -1, true, 417.7f, 28.6f, path: 1.1f)) == "inThreatPath", "a spot 2.4 m ahead of the player along the lane is inside its 2.5 m sweep");
Check(Rej(Sp(417.76f, 29.70f, 417.97f, 31.0f, 0, -1, true, 417.7f, 27.0f, path: 2.8f, nearest: 1.0f)) == "ok",
      "a spot 4 m down the lane, beyond the player's sweep and clear of the queue, is accepted (the queue is pushed along)");
Check(Rej(Sp(0, 0, 0, 1.5f, 0, 0, false, 0, 0.6f)) == "tooCloseToThreat", "never closer than 1.2 m to the threat");
Check(Rej(Sp(0, 0, 0, 1.0f, 0, 0, false, 1.3f, 0.6f)) == "notAway", "standing threat: a spot that is not at least 0.4 m farther away is refused");
Check(Rej(Sp(0, 0, 0, 1.0f, 0, 0, false, 0, -1.0f)) == "ok", "standing threat: stepping straight away is accepted");
Check(Rej(Sp(0, 0, 0, 1.0f, 0, 0, false, 0, -1.0f, path: 5.5f)) == "pathTooLong", "NavMesh path over 5 m is refused");
Check(Rej(Sp(0, 0, 0, 1.0f, 0, 0, false, 0, -1.0f, path: 4.0f)) == "detour", "a 4 m path to a spot 1 m away (detour over 2.5x + 1 m) is refused");
Check(Rej(Sp(0, 0, 0, 1.0f, 0, 0, false, 0, -1.2f, path: 3.9f)) == "ok", "a 3.9 m path around a counter to a spot 1.2 m away is accepted");
{
    Y.ScoreSpot(Sp(0, 0, 0, 1.0f, 0, 0, false, 0.9f, -0.9f, ldx: -0.7f, ldz: 0.7f, hasLast: true), out float rev, out _);
    Y.ScoreSpot(Sp(0, 0, 0, 1.0f, 0, 0, false, -0.9f, -0.9f, ldx: -0.7f, ldz: 0.7f, hasLast: true), out float same, out _);
    Check(rev > same + 0.9f, "reversing the previous step direction costs 1 m extra (no back-and-forth)");
}
Check(Y.OuterRings.Length == 4 && Y.OuterRings[^1] >= 3.5f && Y.RingDirections == 16, "search rings reach 3.5 m with 16 directions each");

// ---------- RC165e: speed-scaled sweep, player clearance, path clearance ----------
Check(Math.Abs(Y.SweepAheadFor(0f) - 2.5f) < 1e-4f && Math.Abs(Y.SweepAheadFor(1.2f) - 3.44f) < 1e-3f && Math.Abs(Y.SweepAheadFor(6f) - 7f) < 1e-4f,
      "sweep ahead of the player grows with speed: 2.5 m standing, 3.4 m walking, 7 m sprinting");
{
    var walk = Sp(0, 0, 0, -1.0f, 0, 1, true, 0, 2.0f, path: 2.0f); walk.ThreatSpeed = 1.2f; walk.ThreatIsPlayer = true;
    Check(Rej(walk) == "inThreatPath", "RC165e: a spot 3 m ahead of a walking player is still in its path (sweep 3.4 m)");
    var walk2 = Sp(0, 0, 0, -1.0f, 0, 1, true, 0, 2.6f, path: 2.6f); walk2.ThreatSpeed = 1.2f; walk2.ThreatIsPlayer = true;
    Check(Rej(walk2) == "ok", "a spot 3.6 m ahead of a walking player is beyond its sweep");
    var run = Sp(0, 0, 0, -1.0f, 0, 1, true, 1.2f, 0.2f, path: 1.3f); run.ThreatSpeed = 4f; run.ThreatIsPlayer = true;
    Check(Rej(run) == "ok", "a spot 1.2 m to the side of a running player's line is accepted (outside the 1.0 m half-width)");
    var close = Sp(0, 0, 0, 1.0f, 0, 0, false, 0, -0.3f); close.ThreatIsPlayer = true;
    Check(Rej(close) == "tooCloseToThreat", "RC165e: a yield spot is at least 1.5 m from the player");
}
{
    float[] xs = { 0f, 2f }, zs = { 0f, 0f };
    Check(!Y.PathKeepsClear(xs, zs, 2, 1f, 0.2f, out float m1) && m1 < 0.3f, "RC165e: a straight path through the player is refused");
    float[] ax = { 0f, 0f, 2f }, az = { 0f, 1.2f, 1.2f };
    Check(Y.PathKeepsClear(ax, az, 3, 1f, 0f, out float m2) && m2 >= 0.85f, "a path that bends around the player at 1 m is accepted");
    float[] bx = { 0f, -1.5f }, bz = { 0f, 0f };
    Check(Y.PathKeepsClear(bx, bz, 2, 0.4f, 0f, out _), "already touching the player: a path straight away from it is accepted");
    float[] cx = { 0f, 0.3f, 0.3f }, cz = { 0f, 0f, 2f };
    Check(!Y.PathKeepsClear(cx, cz, 3, 0.4f, 0.5f, out _), "already close: a path that passes even closer is refused");
}

// ---------- RC165f: moving follower about to bump ----------
Check(Y.AboutToBump(Bot(1, 0, 0, YieldPriority.Moving, vx: 2f), Player(1.0f, 0)), "RC165f: a follower 1 m from a standing player still closing at 2 m/s is about to bump");
Check(!Y.AboutToBump(Bot(1, 0, 0, YieldPriority.Moving, vx: 2f), Player(2.5f, 0)), "an ordinary catch-up at 2.5 m is left to PIT's follow distance");
Check(!Y.AboutToBump(Bot(1, 0, 0, YieldPriority.Moving, vx: 0.3f), Player(1.0f, 0)), "a follower drifting at 0.3 m/s is not about to bump");
Check(!Y.AboutToBump(Bot(1, 0, 0, YieldPriority.Moving, vx: 2f), Player(1.0f, 0, vx: 2f)), "following a player who walks away at the same speed is not a bump");
Check(!Y.AboutToBump(Bot(1, 0, 0, YieldPriority.Moving, vz: 2f), Player(1.0f, 0)), "passing alongside (not closing) is not a bump");

// ---------- traversal lane ----------
// Entry (0,0,0) -> exit (0,0,2), axis +z: lane spans z -2.5 .. 3.0, |x| <= 0.9.
Check(Y.InLane(0.5f, 0, -2f, 0, 0, 0, 0, 0, 2, 0, 1), "point 2 m behind the entry, 0.5 m aside: inside the approach lane");
Check(!Y.InLane(1.2f, 0, -1f, 0, 0, 0, 0, 0, 2, 0, 1), "1.2 m to the side: outside");
Check(!Y.InLane(0f, 0, -3.5f, 0, 0, 0, 0, 0, 2, 0, 1), "3.5 m behind the entry (beyond the 0.9 m rounded end): outside");
Check(Y.InLane(0f, 0, 2.8f, 0, 0, 0, 0, 0, 2, 0, 1), "0.8 m past the exit (landing): inside");
Check(!Y.InLane(0f, 0, 4.0f, 0, 0, 0, 0, 0, 2, 0, 1), "2 m past the exit (beyond the 0.9 m rounded end): outside");
Check(!Y.InLane(0f, 2.0f, 0f, 0, 0, 0, 0, 0, 2, 0, 1), "2 m above the lane (another floor): outside");
Check(Y.InLane(1.0f, 0, 0.5f, 0, 0, 0, 0, 0, 0, 0, 0) && !Y.InLane(1.6f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0), "no axis: 1.5 m circle around the entry");

// ---------- portal read-only view ----------
var q = new FollowerPortalAdmission();
var view = new List<FollowerPortalAdmission.Ticket>();
q.CopyActive(view);
Check(view.Count == 0, "empty queue: no active lanes");
Check(q.Admit("a", 1, 0, 10, 0, 10, 0, 1, 1.0, true, (b, m, s) => true), "admit a head");
view.Clear(); q.CopyActive(view);
Check(view.Count == 1 && view[0].Bot == "a", "held portal is reported");
q.Complete("a", 1, 0, 2.0);
view.Clear(); q.CopyActive(view);
Check(view.Count == 0, "completed portal is no longer a lane");
Check(q.Admit("b", 2, 0, 10, 0, 10, 0, 1, 3.0, true, (b, m, s) => true), "admit another head");
Check(q.ReleaseClearedHead(10, 0, 10, 0, 1, 3.5), "head cleared early");
view.Clear(); q.CopyActive(view);
Check(view.Count == 1 && view[0].ReleasedBot == "b", "an early-released head still marks its lane");
Check(q.Owns("b", 2, 0), "reading the view does not change ownership");

// ---------- watchdog fixes ----------
// A burst of progress inside an open episode must not reset the clock (RC164 raid: Leon 365-375 s).
{
    var st = L.State.Fresh;
    L.Advance(ref st, L.Verdict.Stalled, L.Exemption.Hard, 0f, true);
    int fired2At = -1;
    float t = 0.5f;
    for (; t <= 5f; t += 0.5f) L.Advance(ref st, L.Verdict.Stalled, L.Exemption.None, t, true);
    for (; t <= 7f; t += 0.5f) L.Advance(ref st, L.Verdict.Healthy, L.Exemption.None, t, true);
    Check(st.EpisodeOpen, "2 s of progress inside an episode keeps it open");
    for (; t <= 12f; t += 0.5f)
    {
        var a = L.Advance(ref st, L.Verdict.WrongDirection, L.Exemption.None, t, true);
        if (a.Fire == 2 && fired2At < 0) fired2At = (int)(t * 10);
    }
    Check(fired2At > 0 && fired2At <= 80, $"stage 2 still fires 8 s after the stall began despite the burst (at {fired2At / 10.0} s)");
}
{
    var st = L.State.Fresh;
    L.Advance(ref st, L.Verdict.Stalled, L.Exemption.Hard, 0f, true);
    float t = 0.5f;
    for (; t <= 5f; t += 0.5f) L.Advance(ref st, L.Verdict.Stalled, L.Exemption.None, t, true);
    for (; t <= 9.5f; t += 0.5f)
    {
        var a = L.Advance(ref st, L.Verdict.Healthy, L.Exemption.None, t, true);
        Check(a.Fire == 0, "no action fires while the bot is progressing (t=" + t + ")");
    }
    Check(!st.EpisodeOpen && st.Stage == 0, "4 s of sustained progress closes the episode");
}

File.WriteAllText(args[0], JsonSerializer.Serialize(new { passed = true, checks = checks.Count, cases = checks, physicsSimulated = false, scope = "RC165 collision yield policy, lanes, portal view, watchdog hysteresis" }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"PASS {checks.Count} RC165 collision yield checks");
