#nullable disable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace BotTraversal.CoreV2.Topology
{
    /// <summary>
    /// RC176a host side of <see cref="LinkAgentTypePolicy"/>: reads the agent types the loaded NavMesh knows (its settings,
    /// the scene's NavMeshAgent components) and tests a type's surface under a point with the filtered SamplePosition.
    /// Only public UnityEngine.AI members are read; nothing of another mod or of the game is named.
    /// </summary>
    internal static class LinkAgentTypes
    {
        private const float RefreshSeconds = 30f;
        internal const float SurfaceMetres = 1.0f, SurfaceVertical = 1.0f;

        private static readonly List<int> SettingsTypes = new List<int>(8);
        private static readonly List<int> AgentTypes = new List<int>(8);
        private static readonly List<int> Scratch = new List<int>(64);
        private static float refreshedAt = float.NegativeInfinity;

        internal static int? Remembered { get; private set; }
        internal static int AgentComponents { get; private set; }
        /// <summary>Links published per agent type this raid.</summary>
        internal static readonly Dictionary<int, int> PublishedByType = new Dictionary<int, int>();
        /// <summary>Publishes that needed more than the first candidate.</summary>
        internal static int Retries;
        /// <summary>Publishes where no agent type had a surface under both ends (type 0 tried alone).</summary>
        internal static int NoSurface;

        internal static void ResetRaid()
        {
            SettingsTypes.Clear(); AgentTypes.Clear();
            refreshedAt = float.NegativeInfinity;
            Remembered = null;
            AgentComponents = 0;
            PublishedByType.Clear();
            Retries = NoSurface = 0;
        }

        internal static IList<int> Settings { get { Refresh(); return SettingsTypes; } }
        internal static IList<int> OfAgents { get { Refresh(); return AgentTypes; } }

        private static void Refresh()
        {
            float now = Time.time;
            if (now - refreshedAt < RefreshSeconds) return;
            refreshedAt = now;
            SettingsTypes.Clear();
            try
            {
                int n = NavMesh.GetSettingsCount();
                for (int i = 0; i < n && i < LinkAgentTypePolicy.MaxCandidates; i++) SettingsTypes.Add(NavMesh.GetSettingsByIndex(i).agentTypeID);
            }
            catch { }
            Scratch.Clear();
            try
            {
                foreach (NavMeshAgent a in UnityEngine.Object.FindObjectsOfType<NavMeshAgent>())
                    if (a != null) Scratch.Add(a.agentTypeID);
            }
            catch { }
            AgentComponents = Scratch.Count;
            AgentTypes.Clear();
            AgentTypes.AddRange(LinkAgentTypePolicy.ByUse(Scratch));
        }

        /// <summary>A NavMesh surface of this agent type within 1 m (1 m height) of the point.</summary>
        internal static bool Surfaced(int agentType, Vector3 p)
        {
            try
            {
                var filter = new NavMeshQueryFilter { agentTypeID = agentType, areaMask = NavMesh.AllAreas };
                return NavMesh.SamplePosition(p, out NavMeshHit hit, SurfaceMetres, filter) && Mathf.Abs(hit.position.y - p.y) <= SurfaceVertical;
            }
            catch { return false; }
        }

        /// <summary>The agent types to try for a link from <paramref name="a"/> to <paramref name="b"/>, in order.</summary>
        internal static List<int> Candidates(Vector3 a, Vector3 b)
        {
            Refresh();
            List<int> list = LinkAgentTypePolicy.Candidates(Remembered, AgentTypes, SettingsTypes, t => Surfaced(t, a) && Surfaced(t, b));
            if (list.Count == 1 && list[0] == LinkAgentTypePolicy.Fallback && !(Surfaced(LinkAgentTypePolicy.Fallback, a) && Surfaced(LinkAgentTypePolicy.Fallback, b))) NoSurface++;
            return list;
        }

        /// <summary>This type made a link work: it is tried first from now on.</summary>
        internal static void NoteWorked(int agentType, int attempt)
        {
            Remembered = agentType;
            PublishedByType.TryGetValue(agentType, out int n);
            PublishedByType[agentType] = n + 1;
            if (attempt > 0) Retries++;
        }

        /// <summary>The one-frame probe's link worked with this type: it is tried first from now on (nothing is counted as published).</summary>
        internal static void NoteProbe(int agentType) => Remembered = agentType;

        /// <summary>Per settings type: a surface under the point (diagnostics).</summary>
        internal static Dictionary<string, bool> SurfacesAt(Vector3 p)
        {
            Refresh();
            var d = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (int t in SettingsTypes) d[t.ToString()] = Surfaced(t, p);
            foreach (int t in AgentTypes) if (!d.ContainsKey(t.ToString())) d[t.ToString()] = Surfaced(t, p);
            return d;
        }

        internal static Dictionary<string, int> PublishedByTypeCopy()
        {
            var d = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var kv in PublishedByType) d[kv.Key.ToString()] = kv.Value;
            return d;
        }
    }
}
