#nullable disable
using System;
using System.Collections.Generic;
using System.Text;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;
using BotTraversal.CoreV2.Follow;
using BotTraversal.CoreV2.Knowledge;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC215 pure rules of multiplayer learning (<see cref="FikaRolePolicy"/>): what a client sends and when, what the host takes.
    /// A client sends a demonstration once its recorder's record exists and its own holds allow it (the live demonstrations'
    /// own rule, <see cref="LiveDemoPolicy.Ready"/>); the host checks it again with its own learning audit and its own bot-body
    /// tests (EdgeValidator), as for the local player's. Each player's demonstrations are counted and capped apart.
    /// </summary>
    internal static class RemoteLearningPolicy
    {
        internal const int PayloadVersion = 1;
        internal const int MaxPayloadBytes = global::BotTraversal.Api.LearningNetworkBridge.MaxPayloadBytes;
        /// <summary>Demonstrations received and not yet read by the host (its links may not run yet).</summary>
        internal const int MaxQueued = 32;
        /// <summary>A player's demonstrations a raid, as the local player's (LiveDemoPolicy.MaxPerRaid).</summary>
        internal const int MaxPerPlayer = LiveDemoPolicy.MaxPerRaid;
        /// <summary>A demonstration's crossing breadcrumbs sent at most (evenly thinned, both ends kept).</summary>
        internal const int MaxCrossingPoints = 240;
        internal const float SendSeconds = 1f;
        internal const float CensusSeconds = 5f;

        internal const string Sent = "sent", NoTransport = "noTransport", TooLarge = "tooLarge";
        internal const string NotHost = "notHost", Empty = "empty", QueueFull = "queueFull";
        internal const string Unreadable = "unreadable", OtherVersion = "otherVersion", OtherMap = "otherMap", PlayerCap = "playerCap", Repeat = "repeat";

        /// <summary>Why the host does not queue a demonstration it was handed (null: queued).</summary>
        internal static string Intake(bool takesRemote, int bytes, int queued)
        {
            if (!takesRemote) return NotHost;
            if (bytes <= 0) return Empty;
            if (bytes > MaxPayloadBytes) return TooLarge;
            if (queued >= MaxQueued) return QueueFull;
            return null;
        }

        /// <summary>Why the host does not read a queued demonstration (null: it is read like the local player's).</summary>
        internal static string Accept(bool readable, int version, bool sameMap, int fromPlayer, bool repeat)
        {
            if (!readable) return Unreadable;
            if (version != PayloadVersion) return OtherVersion;
            if (!sameMap) return OtherMap;
            if (repeat) return Repeat;
            if (fromPlayer >= MaxPerPlayer) return PlayerCap;
            return null;
        }

        /// <summary>The breadcrumb indices kept when a crossing has more than <paramref name="max"/> (evenly spaced, both ends kept).</summary>
        internal static List<int> Thin(int count, int max)
        {
            var keep = new List<int>();
            if (count <= 0) return keep;
            if (max < 2 || count <= max) { for (int i = 0; i < count; i++) keep.Add(i); return keep; }
            for (int k = 0; k < max; k++)
            {
                int i = (int)Math.Round(k * (count - 1) / (double)(max - 1));
                if (keep.Count == 0 || keep[keep.Count - 1] != i) keep.Add(i);
            }
            return keep;
        }

        /// <summary>A sender's label in the logs: the order the host first heard from it ("p1", "p2", ...), never its id.</summary>
        internal static string Label(int order) => "p" + Math.Max(1, order);

        internal const string LocalSource = "local";
    }

    /// <summary>RC215: one demonstration a client sent, as the host reads it.</summary>
    internal sealed class RemoteDemo
    {
        public int Version;
        public string Player, Map, Hold, Sender;
        public TrailEpisode Episode;
        public Dictionary<string, object> Record;
        public List<V3> Crossing;
        public float LowestPose;
    }

    /// <summary>RC215: a demonstration as JSON (MiniJson both ways). Pure.</summary>
    internal static class RemoteDemoCodec
    {
        internal static string Encode(string player, string map, TrailEpisode ep, string hold, Dictionary<string, object> record, List<V3> crossing, float lowestPose)
        {
            var points = new List<object>();
            if (crossing != null)
                foreach (int i in RemoteLearningPolicy.Thin(crossing.Count, RemoteLearningPolicy.MaxCrossingPoints)) points.Add(A(crossing[i]));
            var root = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["v"] = RemoteLearningPolicy.PayloadVersion,
                ["player"] = player ?? string.Empty,
                ["map"] = map ?? string.Empty,
                ["episode"] = new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["id"] = ep.EpisodeId, ["edge"] = ep.EdgeId, ["chain"] = ep.ChainId, ["startSeq"] = ep.StartSeq, ["endSeq"] = ep.EndSeq,
                    ["kind"] = ep.Kind ?? string.Empty,
                    ["rawStart"] = A(ep.RawStart), ["rawEnd"] = A(ep.RawEnd), ["entry"] = A(ep.Entry), ["exit"] = A(ep.Exit),
                    ["settledStart"] = ep.HasSettledStart, ["settledEnd"] = ep.HasSettledEnd, ["captured"] = ep.Captured
                },
                ["hold"] = hold,
                ["record"] = record,
                ["crossing"] = points,
                ["lowestPose"] = (double)lowestPose
            };
            return MiniJson.Write(root);
        }

        internal static RemoteDemo Decode(string payload, out string why)
        {
            why = null;
            object root;
            try { root = MiniJson.Parse(payload); }
            catch { why = RemoteLearningPolicy.Unreadable; return null; }
            Dictionary<string, object> e = MiniJson.Obj(root, "episode");
            string kind = MiniJson.Str(e, "kind");
            if (!(root is Dictionary<string, object>) || e == null || string.IsNullOrEmpty(kind)) { why = RemoteLearningPolicy.Unreadable; return null; }
            var ep = new TrailEpisode
            {
                EpisodeId = (int)MiniJson.Num(e, "id", 0), EdgeId = (int)MiniJson.Num(e, "edge", -1), ChainId = (int)MiniJson.Num(e, "chain", 0),
                StartSeq = (int)MiniJson.Num(e, "startSeq", 0), EndSeq = (int)MiniJson.Num(e, "endSeq", 0), Kind = kind,
                RawStart = V(MiniJson.Arr(e, "rawStart")), RawEnd = V(MiniJson.Arr(e, "rawEnd")), Entry = V(MiniJson.Arr(e, "entry")), Exit = V(MiniJson.Arr(e, "exit")),
                HasSettledStart = MiniJson.Bool(e, "settledStart"), HasSettledEnd = MiniJson.Bool(e, "settledEnd"), Captured = MiniJson.Bool(e, "captured")
            };
            var crossing = new List<V3>();
            List<object> pts = MiniJson.Arr(root, "crossing");
            if (pts != null) foreach (object p in pts) { V3 v = V(p as List<object>); if (!float.IsNaN(v.X)) crossing.Add(v); }
            double pose = MiniJson.Num(root, "lowestPose", 1.0);
            return new RemoteDemo
            {
                Version = (int)MiniJson.Num(root, "v", 0), Player = MiniJson.Str(root, "player"), Map = MiniJson.Str(root, "map"),
                Hold = MiniJson.Str(root, "hold"), Episode = ep, Record = MiniJson.Obj(root, "record"), Crossing = crossing,
                LowestPose = double.IsNaN(pose) ? 1f : (float)pose
            };
        }

        private static List<object> A(V3 v) => new List<object> { (double)v.X, (double)v.Y, (double)v.Z };

        private static V3 V(List<object> a)
        {
            if (a == null || a.Count < 3 || !(a[0] is double x) || !(a[1] is double y) || !(a[2] is double z)) return new V3(float.NaN, float.NaN, float.NaN);
            return new V3((float)x, (float)y, (float)z);
        }
    }

    /// <summary>
    /// RC215: multiplayer learning. On a Fika client (a transport attached) the client's own player is recorded by the same
    /// recorder as the host's and each finished demonstration is raised to the transport (<see cref="global::BotTraversal.Api.LearningNetworkBridge"/>);
    /// nothing else of Bot Traversal runs there - the links, the agents and the bots are the host's. On the host the demonstrations
    /// handed in are queued and read once a second with the live demonstrations, each player's apart (<see cref="LiveDemonstrations"/>).
    /// The census counts the followers of the players by their leader (FikaRolePolicy.FollowerLeader).
    /// </summary>
    internal static class RemoteLearning
    {
        // ---- the client ----
        private static bool clientActive, clientWasUp;
        private static string clientMap;
        private static float nextSendAt;
        private static readonly List<TrailEpisode> Episodes = new List<TrailEpisode>();
        private static readonly List<TrailPoint> Points = new List<TrailPoint>();
        private static readonly HashSet<int> SentDone = new HashSet<int>();
        private static readonly Dictionary<string, int> NotSentBy = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> SentKinds = new Dictionary<string, int>(StringComparer.Ordinal);   // RC235: handled, by kind
        private static readonly HashSet<int> KindSkipped = new HashSet<int>();   // RC235: over their kind's share
        internal static int ClientSent, ClientRaids, MaxBytes;

        internal static bool ClientActive => clientActive;

        /// <summary>A Fika client's frame (the plugin, instead of the host's raid): records its player and sends what it finished.</summary>
        internal static void ClientTick(GameWorld world, Player local, bool traversalOn, float now)
        {
            bool runs = local != null && world != null && FikaRolePolicy.ClientRecords(FikaRole.Current, global::BotTraversal.Api.LearningNetworkBridge.HasTransport,
                                                                                         traversalOn, RaidLifecycle.GameStarted());
            string map = world?.LocationId;
            if (clientActive && (!runs || !string.Equals(map, clientMap, StringComparison.Ordinal)))
                EndClient(!runs ? (traversalOn ? "clientStopped" : "traversalDisabled") : "newMap");
            if (!runs) return;
            if (!clientActive) StartClient(map);
            RaidLog.Tick();
            bool up = LeaderPresence.Alive(local);
            if (clientWasUp && !up) LeaderRecorder.LeaderDown(now);   // as RC214: a demonstration open when the player goes down is dropped
            clientWasUp = up;
            LeaderCapture.Tick(up ? local : null, now);
            if (now < nextSendAt) return;
            nextSendAt = now + RemoteLearningPolicy.SendSeconds;
            try { SendFinished(local.ProfileId, map, now); }
            catch (Exception ex) { V2Log.Warning("[BT] learning send: " + ex.Message); }
        }

        private static void StartClient(string map)
        {
            clientActive = true; clientMap = map; clientWasUp = true; nextSendAt = 0f;
            Episodes.Clear(); Points.Clear(); SentDone.Clear(); SentKinds.Clear(); KindSkipped.Clear();   // RC235: and the kinds
            ClientRaids++;
            RaidLog.StartRaid(map);
            LeaderCapture.ResetRaid();
            V2Log.Event("v2.fika.role", null, new { fika = FikaRole.Summary(), transport = global::BotTraversal.Api.LearningNetworkBridge.Transport, mode = "clientRecords" });
        }

        /// <summary>The client's recording ends (the world is gone, traversal off, the transport detached).</summary>
        internal static void EndClient(string reason)
        {
            if (!clientActive) return;
            V2Log.Event("v2.fika.summary", null, new { rc215 = Summary() });
            clientActive = false; clientMap = null;
            RaidLog.EndRaid(reason);
            LeaderCapture.ResetRaid();
            Episodes.Clear(); Points.Clear(); SentDone.Clear(); SentKinds.Clear(); KindSkipped.Clear();   // RC235: and the kinds
        }

        private static void SendFinished(string player, string map, float now)
        {
            LeaderCapture.SnapshotEpisodes(Episodes, LiveDemoPolicy.KeepSeconds);
            bool pointsTaken = false;
            foreach (TrailEpisode ep in Episodes)
            {
                if (ep == null || SentDone.Contains(ep.EpisodeId) || KindSkipped.Contains(ep.EpisodeId)) continue;   // RC235: or skipped
                if (!LiveDemoPolicy.Room(SentDone.Count)) return;
                if (!LiveDemoPolicy.KindRoom(LiveDemoPolicy.Of(SentKinds, ep.Kind)))   // RC235: its kind's share is used
                { KindSkipped.Add(ep.EpisodeId); NoteNotSent(ep, LiveDemoPolicy.KindCap, null, 0); continue; }
                string hold = LeaderCapture.HoldReason(ep);
                bool held = LiveDemoPolicy.Blocks(hold);
                Dictionary<string, object> record = held ? null : LeaderCapture.Record(ep);
                string ready = LiveDemoPolicy.Ready(now - ep.At, held, record != null);
                if (ready == LiveDemoPolicy.Wait) continue;
                SentDone.Add(ep.EpisodeId);
                LiveDemoPolicy.Note(SentKinds, ep.Kind);   // RC235
                if (ready != null) { NoteNotSent(ep, ready, hold, 0); continue; }
                if (!pointsTaken) { LeaderCapture.SnapshotTrail(Points); pointsTaken = true; }
                var crossing = new List<V3>();
                foreach (TrailPoint p in Points) if (p.Seq >= ep.StartSeq && p.Seq <= ep.EndSeq) crossing.Add(p.Pos);
                float pose = TrailPolicy.LowestPose(Points, ep.StartSeq, ep.EndSeq);
                string payload = RemoteDemoCodec.Encode(player, map, ep, hold, record, crossing, pose);
                int bytes = Encoding.UTF8.GetByteCount(payload);
                if (bytes > MaxBytes) MaxBytes = bytes;
                if (bytes > RemoteLearningPolicy.MaxPayloadBytes) { NoteNotSent(ep, RemoteLearningPolicy.TooLarge, hold, bytes); continue; }
                int delivered = global::BotTraversal.Api.LearningNetworkBridge.Raise(payload);
                if (delivered <= 0) { NoteNotSent(ep, RemoteLearningPolicy.NoTransport, hold, bytes); continue; }
                ClientSent++;
                V2Log.Event("v2.demo.sent", null, new { episode = ep.EpisodeId, kind = ep.Kind, outcome = RemoteLearningPolicy.Sent, hold, bytes, points = crossing.Count, sent = ClientSent });
            }
        }

        private static void NoteNotSent(TrailEpisode ep, string why, string hold, int bytes)
        {
            NotSentBy.TryGetValue(why, out int n);
            NotSentBy[why] = n + 1;
            V2Log.Event("v2.demo.sent", null, new { episode = ep.EpisodeId, kind = ep.Kind, outcome = why, hold, bytes, sent = ClientSent });
        }

        // ---- the host ----
        private struct Pending { public string Sender, Payload; }
        private static readonly Queue<Pending> Queued = new Queue<Pending>();
        private static readonly Dictionary<string, int> Order = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> ReadFrom = new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> ReadFromKind = new Dictionary<string, int>(StringComparer.Ordinal);   // RC235: "p1:Vault" -> read
        private static readonly HashSet<string> SeenEpisodes = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> RefusedBy = new Dictionary<string, int>(StringComparer.Ordinal);
        internal static int Received, Read;

        /// <summary>The bridge's Submit: a demonstration a client sent is queued for the host's next read.</summary>
        internal static bool Receive(string sender, string payload)
        {
            int bytes = payload == null ? 0 : Encoding.UTF8.GetByteCount(payload);
            string why = RemoteLearningPolicy.Intake(FikaRolePolicy.TakesRemote(FikaRole.Current), bytes, Queued.Count);
            string label = LabelOf(sender);
            if (why != null) { Refuse(why, label, null); return false; }
            Queued.Enqueue(new Pending { Sender = sender ?? string.Empty, Payload = payload });
            Received++;
            return true;
        }

        /// <summary>The queued demonstrations the host reads now (the live demonstrations' tick); the refused ones are logged here.</summary>
        internal static void TakeQueued(List<RemoteDemo> into, string map)
        {
            into.Clear();
            while (Queued.Count > 0)
            {
                Pending p = Queued.Dequeue();
                string label = LabelOf(p.Sender);
                RemoteDemo d = RemoteDemoCodec.Decode(p.Payload, out string bad);
                ReadFrom.TryGetValue(label, out int fromPlayer);
                string key = label + ":" + (d?.Episode?.EpisodeId ?? -1);
                string why = RemoteLearningPolicy.Accept(d != null, d?.Version ?? 0, d != null && string.Equals(d.Map, map, StringComparison.Ordinal),
                                                         fromPlayer, d != null && SeenEpisodes.Contains(key));
                if (why != null) { Refuse(why, label, d); continue; }
                string kindKey = label + ":" + LiveDemoPolicy.KindOf(d.Episode?.Kind);   // RC235: each player's kinds have their share
                if (!LiveDemoPolicy.KindRoom(LiveDemoPolicy.Of(ReadFromKind, kindKey))) { Refuse(LiveDemoPolicy.KindCap, label, d); continue; }
                LiveDemoPolicy.Note(ReadFromKind, kindKey);
                SeenEpisodes.Add(key);
                ReadFrom[label] = fromPlayer + 1;
                Read++;
                d.Sender = label;
                d.Episode.At = Time.time;
                into.Add(d);
            }
        }

        private static string LabelOf(string sender)
        {
            string id = sender ?? string.Empty;
            if (!Order.TryGetValue(id, out int n)) { n = Order.Count + 1; Order[id] = n; }
            return RemoteLearningPolicy.Label(n);
        }

        private static void Refuse(string why, string label, RemoteDemo d)
        {
            RefusedBy.TryGetValue(why, out int n);
            RefusedBy[why] = n + 1;
            V2Log.Event("v2.demo.remote", null, new { source = label, outcome = why, episode = d?.Episode?.EpisodeId, kind = d?.Episode?.Kind, received = Received, read = Read });
        }

        // ---- the census of the players' followers (the host) ----
        private static float nextCensusAt;
        private static string lastCensus;
        internal static readonly Dictionary<string, int> Census = new Dictionary<string, int>(StringComparer.Ordinal);

        /// <summary>Every 5 s on the host: the followers of the players counted by their leader; logged when the counts change.</summary>
        internal static void CensusTick(GameWorld world, float now)
        {
            if (now < nextCensusAt) return;
            nextCensusAt = now + RemoteLearningPolicy.CensusSeconds;
            try
            {
                Census.Clear();
                Player main = world?.MainPlayer;
                List<Player> players = world?.AllAlivePlayersList;
                if (players == null) return;
                bool plays = FikaRole.LocalPlays;
                foreach (Player p in players)
                {
                    BotOwner b = p?.AIData?.BotOwner;
                    IBossToFollow lead = b?.BotFollower?.BossToFollow;
                    if (b == null || b.IsDead || b.BotFollower == null || !b.BotFollower.HaveBoss || lead == null) continue;
                    string kind = FikaRolePolicy.FollowerLeader(!lead.IsAI, main != null && lead.IsMe(main), plays, lead.IsAlive);
                    if (kind == null) continue;
                    Census.TryGetValue(kind, out int n);
                    Census[kind] = n + 1;
                }
                var sb = new StringBuilder();
                foreach (var kv in Census) sb.Append(kv.Key).Append('=').Append(kv.Value).Append(';');
                string now2 = sb.ToString();
                if (now2 == lastCensus) return;
                lastCensus = now2;
                V2Log.Event("v2.fika.followers", null, new { followers = new Dictionary<string, int>(Census), fika = FikaRole.Summary(), players = HumanPlayers.Count, others = HumanPlayers.Others });
            }
            catch (Exception ex) { V2Log.Warning("[BT] follower census: " + ex.Message); }
        }

        // ---- the raid ----
        /// <summary>The host's raid starts (CoreV2Host.RaidStarted): the role is logged once.</summary>
        internal static void HostRaidStarted()
        {
            V2Log.Event("v2.fika.role", null, new { fika = FikaRole.Summary(), transport = global::BotTraversal.Api.LearningNetworkBridge.Transport,
                                                    mode = FikaRolePolicy.TakesRemote(FikaRole.Current) ? "hostTakesClients" : "single", players = HumanPlayers.Count });
        }

        /// <summary>The game world is gone: the client's recording ends, the host's queue and counts start over.</summary>
        internal static void ResetRaid(string reason)
        {
            EndClient(reason);
            Queued.Clear(); Order.Clear(); ReadFrom.Clear(); ReadFromKind.Clear(); SeenEpisodes.Clear(); RefusedBy.Clear(); NotSentBy.Clear(); Census.Clear();
            Received = Read = ClientSent = MaxBytes = 0;
            lastCensus = null; nextCensusAt = 0f;
        }

        internal static object Summary() => new
        {
            fika = FikaRole.Summary(), transport = global::BotTraversal.Api.LearningNetworkBridge.Transport,
            client = new { active = clientActive, raids = ClientRaids, sent = ClientSent, notSent = new Dictionary<string, int>(NotSentBy), maxBytes = MaxBytes },
            host = new { received = Received, read = Read, queued = Queued.Count, senders = Order.Count, readFrom = new Dictionary<string, int>(ReadFrom), refused = new Dictionary<string, int>(RefusedBy) },
            followers = new Dictionary<string, int>(Census)
        };
    }
}
