#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using EFT;
using EFT.Interactive;
using UnityEngine;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC258 door log, observation only (pure rules). The user saw doors that looked open shut the moment they walked up
    /// (raid 20261212-143125, a large map): the log had only Bot Traversal's own keep-open count, and three followers stood
    /// 4 - 5 s at a door left "Interacting". Bot Traversal never shuts a door; several loaded mods touch doors. Every state
    /// change of a door with a navigation link (the doors bots walk through) within <see cref="NearMetres"/> of the player or
    /// a follower is logged with who changed it: the interacting player, and the call chain that set the state (assembly and
    /// method names as the runtime reports them - nothing named or versioned here). A door that stays "Interacting" longer
    /// than <see cref="StuckSeconds"/> is logged once more.
    /// </summary>
    internal static class DoorWatchPolicy
    {
        internal const float NearMetres = 10f;
        internal const float StuckSeconds = 2f;
        internal const int ChainFrames = 8;
        internal const int MaxEventsPerRaid = 2000;

        internal static bool Near(float playerMetres, float nearestFollowerMetres)
            => playerMetres <= NearMetres || nearestFollowerMetres <= NearMetres;

        internal static bool Stuck(float interactingSeconds, bool reported)
            => !reported && !float.IsNaN(interactingSeconds) && interactingSeconds >= StuckSeconds;

        /// <summary>Frames of the runtime, the engine and patch carriers say nothing about who changed a door.</summary>
        internal static bool CarrierAssembly(string name)
            => string.IsNullOrEmpty(name) ||
               name.StartsWith("0Harmony", StringComparison.Ordinal) || name.StartsWith("HarmonySharedState", StringComparison.Ordinal) ||
               name.StartsWith("MonoMod", StringComparison.Ordinal) || name.StartsWith("mscorlib", StringComparison.Ordinal) ||
               name.StartsWith("netstandard", StringComparison.Ordinal) || name.StartsWith("System", StringComparison.Ordinal) ||
               name.StartsWith("UnityEngine", StringComparison.Ordinal);
    }

    internal static class DoorWatch
    {
        private sealed class Watched
        {
            internal WorldInteractiveObject Door;
            internal float InteractingSince = -1f;
            internal bool StuckReported;
            internal string StartedBy, StartedChain;
            internal float StartedAt = -1f;
        }

        private static readonly Dictionary<int, Watched> ByDoor = new Dictionary<int, Watched>();
        private static readonly List<Door> Scratch = new List<Door>();
        private static readonly WorldInteractiveObjectInteract Handler = OnChanged;
        private static Player leader;
        private static List<BotOwner> followers;
        internal static int Attached, Changes, Logged, Stuck, Shut, Faults;
        private static readonly Dictionary<string, int> ShutBy = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The raid start (after the door links were collected): every linked door is watched.</summary>
        internal static void Attach()
        {
            Detach();
            try
            {
                Scratch.Clear();
                global::BotTraversal.CoreV2.Agent.DoorLinkIndex.Doors(Scratch);
                foreach (Door d in Scratch)
                {
                    if (d == null) continue;
                    int key = d.GetInstanceID();
                    if (ByDoor.ContainsKey(key)) continue;
                    d.OnDoorStateChanged += Handler;
                    ByDoor[key] = new Watched { Door = d, InteractingSince = d.DoorState == EDoorState.Interacting ? Time.time : -1f };
                }
                Attached = ByDoor.Count;
            }
            catch { Faults++; }
        }

        internal static void Detach()
        {
            foreach (Watched w in ByDoor.Values)
                try { if (w.Door != null) w.Door.OnDoorStateChanged -= Handler; } catch { }
            ByDoor.Clear();
            leader = null; followers = null;
            Attached = Changes = Logged = Stuck = Shut = Faults = 0;
            ShutBy.Clear();
        }

        /// <summary>Every Core v2 tick: who is near, and doors left "Interacting".</summary>
        internal static void Tick(List<BotOwner> team, Player player, float now)
        {
            leader = player; followers = team;
            if (ByDoor.Count == 0 || player == null) return;
            foreach (Watched w in ByDoor.Values)
            {
                if (w.InteractingSince < 0f || w.Door == null) continue;
                if (!DoorWatchPolicy.Stuck(now - w.InteractingSince, w.StuckReported)) continue;
                w.StuckReported = true;
                Vector3 at = w.Door.transform.position;
                float pd = Vector3.Distance(at, player.Position);
                float fd = NearestFollower(at, out string nearest);
                if (!DoorWatchPolicy.Near(pd, fd) || Logged >= DoorWatchPolicy.MaxEventsPerRaid) continue;
                Stuck++; Logged++;
                V2Log.Event("v2.door.stuck", null, new
                {
                    door = w.Door.Id, at = V(at), seconds = Math.Round(now - w.InteractingSince, 2),
                    user = UserOf(w.Door), startedBy = w.StartedBy, startedChain = w.StartedChain,
                    player = Math.Round(pd, 1), nearestFollower = nearest, follower = float.IsInfinity(fd) ? (double?)null : Math.Round(fd, 1)
                });
            }
        }

        private static void OnChanged(WorldInteractiveObject obj, EDoorState prev, EDoorState next)
        {
            try
            {
                if (obj == null) return;
                Changes++;
                float now = Time.time;
                ByDoor.TryGetValue(obj.GetInstanceID(), out Watched w);
                Vector3 at = obj.transform.position;
                float pd = leader != null ? Vector3.Distance(at, leader.Position) : float.PositiveInfinity;
                float fd = NearestFollower(at, out string nearest);
                bool near = DoorWatchPolicy.Near(pd, fd);
                string user = UserOf(obj);
                string chain = near ? Chain() : null;
                if (w != null)
                {
                    if (next == EDoorState.Interacting) { w.InteractingSince = now; w.StuckReported = false; w.StartedBy = user; w.StartedChain = chain; w.StartedAt = now; }
                    else if (prev == EDoorState.Interacting) w.InteractingSince = -1f;
                }
                if (!near || Logged >= DoorWatchPolicy.MaxEventsPerRaid) return;
                Logged++;
                if (next == EDoorState.Shut)
                {
                    Shut++;
                    string by = user ?? w?.StartedBy ?? "unknown";
                    ShutBy.TryGetValue(by, out int n); ShutBy[by] = n + 1;
                }
                V2Log.Event("v2.door.state", null, new
                {
                    door = obj.Id, at = V(at), from = prev.ToString(), to = next.ToString(), user, chain,
                    // the interaction that began the swing (its user and chain), when this change ends one
                    startedBy = w != null && prev == EDoorState.Interacting ? w.StartedBy : null,
                    startedChain = w != null && prev == EDoorState.Interacting ? w.StartedChain : null,
                    swingSeconds = w != null && prev == EDoorState.Interacting && w.StartedAt >= 0f ? Math.Round(now - w.StartedAt, 2) : (double?)null,
                    player = float.IsInfinity(pd) ? (double?)null : Math.Round(pd, 1),
                    nearestFollower = nearest, follower = float.IsInfinity(fd) ? (double?)null : Math.Round(fd, 1)
                });
            }
            catch { Faults++; }
        }

        /// <summary>The player using the door now: "player" for the main player, else the body's nickname.</summary>
        private static string UserOf(WorldInteractiveObject obj)
        {
            try
            {
                IPlayer p = obj.InteractingPlayer;
                if (p == null) return null;
                if (leader != null && string.Equals(p.ProfileId, leader.ProfileId, StringComparison.Ordinal)) return "player";
                return p.Profile?.Nickname ?? p.ProfileId;
            }
            catch { return null; }
        }

        private static float NearestFollower(Vector3 at, out string who)
        {
            who = null;
            float best = float.PositiveInfinity;
            if (followers == null) return best;
            foreach (BotOwner b in followers)
            {
                if (b == null || b.IsDead) continue;
                float d = Vector3.Distance(at, b.Position);
                if (d < best) { best = d; who = b.Profile?.Nickname; }
            }
            return best;
        }

        /// <summary>The call chain that set the state: up to ChainFrames frames outside this class and the carriers.</summary>
        private static string Chain()
        {
            try
            {
                var trace = new StackTrace(1, false);
                var sb = new StringBuilder();
                int n = 0;
                for (int i = 0; i < trace.FrameCount && n < DoorWatchPolicy.ChainFrames; i++)
                {
                    MethodBase m = trace.GetFrame(i)?.GetMethod();
                    if (m == null) continue;
                    Type t = m.DeclaringType;
                    if (t == typeof(DoorWatch)) continue;
                    string asm = t != null ? t.Assembly.GetName().Name : "dynamic";
                    if (t != null && DoorWatchPolicy.CarrierAssembly(asm)) continue;
                    if (n > 0) sb.Append(" < ");
                    sb.Append(asm).Append(':').Append(t != null ? t.Name : "?").Append('.').Append(m.Name);
                    n++;
                }
                return sb.ToString();
            }
            catch { return null; }
        }

        internal static object Summary() => new
        {
            attached = Attached, changes = Changes, logged = Logged, stuck = Stuck, shut = Shut,
            shutBy = new Dictionary<string, int>(ShutBy), faults = Faults
        };

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
