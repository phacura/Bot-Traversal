#nullable disable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace BotTraversal.CoreV2.Diagnostics
{
    /// <summary>
    /// RC259 door leaf log, observation only (pure rules). The user walked in from outside through a door that opens inward,
    /// shown open; as they reached it the leaf stood shut in the way, and the game offered "close" (the state was still Open).
    /// RC258's state log saw no state change there: the leaf moved without one. The leaf's angle is now watched: a single
    /// angle write near the player that jumps more than <see cref="JumpDegrees"/>, or that leaves an Open door's leaf within
    /// <see cref="NearClosedDegrees"/> of its closed angle, is logged with the call chain that wrote it; and every
    /// <see cref="CheckSeconds"/> the doors within <see cref="DesyncMetres"/> of the player are checked for a leaf turned
    /// away from where its angle says (more than <see cref="DesyncDegrees"/>: something turned the transform itself).
    /// Nothing here writes a door.
    /// </summary>
    internal static class DoorLeafPolicy
    {
        internal const float NearMetres = 10f;
        internal const float JumpDegrees = 20f;
        internal const float NearClosedDegrees = 10f;
        internal const float DesyncMetres = 5f;
        internal const float DesyncDegrees = 15f;
        internal const float CheckSeconds = 0.25f;
        internal const float DesyncRepeatSeconds = 5f;
        internal const int MaxEventsPerRaid = 600;
        internal const int MaxDoors = 6000;

        /// <summary>One angle write worth a line: a jump, or an Open door's leaf left by its closed angle.</summary>
        internal static string Notable(float before, float after, bool open, float closeAngle, float openAngle)
        {
            if (float.IsNaN(before) || float.IsNaN(after)) return null;
            float jump = Math.Abs(Mathf.DeltaAngle(before, after));
            bool openDoor = open && Math.Abs(Mathf.DeltaAngle(openAngle, closeAngle)) > NearClosedDegrees;
            if (openDoor && Math.Abs(Mathf.DeltaAngle(after, closeAngle)) <= NearClosedDegrees && Math.Abs(Mathf.DeltaAngle(before, closeAngle)) > NearClosedDegrees)
                return "openLeafClosed";
            if (jump > JumpDegrees) return "jump";
            return null;
        }

        internal static bool Desynced(float degrees) => !float.IsNaN(degrees) && degrees > DesyncDegrees;
    }

    internal static class DoorLeafWatch
    {
        private static bool armed;
        private static Player leader;
        private static readonly HashSet<WorldInteractiveObject> Seen = new HashSet<WorldInteractiveObject>();
        private static readonly Dictionary<int, float> DesyncLoggedAt = new Dictionary<int, float>();
        private static readonly List<Door> Scratch = new List<Door>();
        private static float nextCheckAt;
        internal static int Patches, Writes, Jumps, OpenLeafClosed, Desyncs, Logged, Faults;
        private static readonly Dictionary<string, int> By = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>The angle setter of EFT's interactive object, found by its property name (no version in it).</summary>
        internal static void Install(Harmony harmony)
        {
            try
            {
                MethodInfo setter = AccessTools.PropertySetter(typeof(WorldInteractiveObject), "CurrentAngle");
                if (setter == null) { V2Log.Warning("[BT][RC259] door leaf watch: angle setter missing"); return; }
                harmony.Patch(setter, prefix: new HarmonyMethod(typeof(DoorLeafWatch), nameof(Prefix)) { priority = Priority.First },
                              postfix: new HarmonyMethod(typeof(DoorLeafWatch), nameof(Postfix)) { priority = Priority.Last });
                Patches = 1;
            }
            catch (Exception e) { V2Log.Warning("[BT][RC259] door leaf watch not installed: " + e.Message); }
        }

        /// <summary>The raid start: linked doors are known; every door whose angle is written joins them.</summary>
        internal static void Attach()
        {
            Detach();
            try
            {
                Scratch.Clear();
                global::BotTraversal.CoreV2.Agent.DoorLinkIndex.Doors(Scratch);
                foreach (Door d in Scratch) if (d != null) Seen.Add(d);
            }
            catch { Faults++; }
            armed = true;
        }

        internal static void Detach()
        {
            armed = false;
            leader = null;
            Seen.Clear(); DesyncLoggedAt.Clear();
            nextCheckAt = 0f;
            Writes = Jumps = OpenLeafClosed = Desyncs = Logged = Faults = 0;
            By.Clear();
        }

        private static void Prefix(WorldInteractiveObject __instance, out float __state)
        {
            __state = float.NaN;
            if (!armed || __instance == null) return;
            try { __state = __instance.CurrentAngle; } catch { }
        }

        private static void Postfix(WorldInteractiveObject __instance, float __state)
        {
            if (!armed || __instance == null || float.IsNaN(__state)) return;
            try
            {
                if (Seen.Count < DoorLeafPolicy.MaxDoors) Seen.Add(__instance);
                Player p = leader;
                if (p == null) return;
                Vector3 at = __instance.transform.position;
                float pd = Vector3.Distance(at, p.Position);
                if (pd > DoorLeafPolicy.NearMetres) return;
                Writes++;
                float after = __instance.CurrentAngle;
                string kind = DoorLeafPolicy.Notable(__state, after, __instance.DoorState == EDoorState.Open, __instance.CloseAngle, __instance.OpenAngle);
                if (kind == null || Logged >= DoorLeafPolicy.MaxEventsPerRaid) return;
                if (kind == "jump") Jumps++; else OpenLeafClosed++;
                Logged++;
                string chain = Chain();
                string head = Head(chain);
                By.TryGetValue(head, out int n); By[head] = n + 1;
                V2Log.Event("v2.door.leaf", null, new
                {
                    door = __instance.Id, at = V(at), kind, state = __instance.DoorState.ToString(),
                    from = Math.Round(__state, 1), to = Math.Round(after, 1),
                    openAngle = Math.Round(__instance.OpenAngle, 1), closeAngle = Math.Round(__instance.CloseAngle, 1),
                    user = UserOf(__instance), chain, player = Math.Round(pd, 1)
                });
            }
            catch { Faults++; }
        }

        /// <summary>Every Core v2 tick: the doors by the player, leaf against angle.</summary>
        internal static void Tick(Player player, float now)
        {
            leader = player;
            if (!armed || player == null || now < nextCheckAt) return;
            nextCheckAt = now + DoorLeafPolicy.CheckSeconds;
            try
            {
                Vector3 pp = player.Position;
                foreach (WorldInteractiveObject d in Seen)
                {
                    if (d == null) continue;
                    Transform t = d.transform;
                    if (t.parent == null) continue;
                    float pd = Vector3.Distance(t.position, pp);
                    if (pd > DoorLeafPolicy.DesyncMetres) continue;
                    float angle = d.CurrentAngle;
                    float off = Quaternion.Angle(t.rotation, d.GetDoorRotation(angle) * t.parent.rotation);
                    if (!DoorLeafPolicy.Desynced(off)) continue;
                    int key = d.GetInstanceID();
                    if (DesyncLoggedAt.TryGetValue(key, out float last) && now - last < DoorLeafPolicy.DesyncRepeatSeconds) continue;
                    DesyncLoggedAt[key] = now;
                    if (Logged >= DoorLeafPolicy.MaxEventsPerRaid) return;
                    Desyncs++; Logged++;
                    V2Log.Event("v2.door.leafDesync", null, new
                    {
                        door = d.Id, at = V(t.position), state = d.DoorState.ToString(), angle = Math.Round(angle, 1),
                        offDegrees = Math.Round(off, 1), openAngle = Math.Round(d.OpenAngle, 1), closeAngle = Math.Round(d.CloseAngle, 1),
                        user = UserOf(d), player = Math.Round(pd, 1)
                    });
                }
            }
            catch { Faults++; }
        }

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

        /// <summary>The call chain that wrote the angle (DoorWatch's format: assembly:type.method, carriers left out).</summary>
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
                    if (t == typeof(DoorLeafWatch)) continue;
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

        /// <summary>The first frame outside the game's own door code: who started the write.</summary>
        internal static string Head(string chain)
        {
            if (string.IsNullOrEmpty(chain)) return "unknown";
            foreach (string part in chain.Split(new[] { " < " }, StringSplitOptions.None))
                if (!part.StartsWith("Assembly-CSharp:", StringComparison.Ordinal)) return part;
            int cut = chain.IndexOf(" < ", StringComparison.Ordinal);
            return cut > 0 ? chain.Substring(0, cut) : chain;
        }

        internal static object Summary() => new
        {
            patched = Patches == 1, doors = Seen.Count, writesNearPlayer = Writes, jumps = Jumps, openLeafClosed = OpenLeafClosed,
            desyncs = Desyncs, logged = Logged, by = new Dictionary<string, int>(By), faults = Faults
        };

        private static object V(Vector3 v) => new { x = Math.Round(v.x, 2), y = Math.Round(v.y, 2), z = Math.Round(v.z, 2) };
    }
}
