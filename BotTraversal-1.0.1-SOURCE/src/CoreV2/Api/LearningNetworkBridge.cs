// RC215: the public bridge for a multiplayer transport (Fika). This namespace only grows: nothing here is renamed or removed.
using System;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.Api
{
    /// <summary>
    /// RC215: multiplayer learning without a reference to any network mod. Every bot runs on the host, so only the host needs
    /// the links; every player records on their own game. A transport addon (Bot Traversal's own Fika addon, or another one)
    /// attaches itself, carries each finished demonstration a client raises to the host as it is, and hands it to
    /// <see cref="Submit"/> there. The host checks it with its own bot-body tests and publishes it. Call everything on the Unity
    /// main thread. Version 1: AttachTransport, DetachTransport, Transport, HasTransport, Role, DemonstrationReady, Submit.
    /// </summary>
    public static class LearningNetworkBridge
    {
        /// <summary>Raised by one for every addition.</summary>
        public const int Version = 1;

        /// <summary>A demonstration is at most this many UTF-8 bytes (larger ones are not raised).</summary>
        public const int MaxPayloadBytes = 60000;

        private static string transport;

        /// <summary>The attached transport's name (null: none). A Fika client records only while one is attached.</summary>
        public static string Transport => transport;

        public static bool HasTransport => !string.IsNullOrEmpty(transport);

        /// <summary>A transport is ready to carry demonstrations (its network is up for this raid).</summary>
        public static void AttachTransport(string name)
        {
            transport = string.IsNullOrEmpty(name) ? "unnamed" : name;
            V2Log.Info("[BT] learning transport attached: " + transport);
        }

        /// <summary>The transport's network went down (the raid ended). Only the attached transport's name detaches it.</summary>
        public static void DetachTransport(string name)
        {
            if (transport == null || (!string.IsNullOrEmpty(name) && !string.Equals(name, transport, StringComparison.Ordinal))) return;
            V2Log.Info("[BT] learning transport detached: " + transport);
            transport = null;
        }

        /// <summary>What this game is as Bot Traversal reads Fika: "Single", "Host", "Headless" or "Client".</summary>
        public static string Role
        {
            get { try { return global::BotTraversal.CoreV2.Host.FikaRole.Current.ToString(); } catch { return "Single"; } }
        }

        /// <summary>
        /// Client: a finished demonstration of this game's player (a JSON text of at most <see cref="MaxPayloadBytes"/> bytes).
        /// Send it to the host unchanged, reliably and in order.
        /// </summary>
        public static event Action<string> DemonstrationReady;

        /// <summary>
        /// Host: a demonstration a client sent. <paramref name="sender"/> names the client (its player's profile id). False when it
        /// is refused here (this game is not the host, the text is empty or too large, or too many wait).
        /// </summary>
        public static bool Submit(string sender, string payload)
        {
            try { return global::BotTraversal.CoreV2.Host.RemoteLearning.Receive(sender, payload); }
            catch (Exception ex) { V2Log.Warning("[BT] learning submit: " + ex.Message); return false; }
        }

        /// <summary>Hands a demonstration to every subscriber; the number that took it without an exception.</summary>
        internal static int Raise(string payload)
        {
            Delegate[] subscribers = DemonstrationReady?.GetInvocationList();
            if (subscribers == null) return 0;
            int delivered = 0;
            for (int i = 0; i < subscribers.Length; i++)
            {
                try { ((Action<string>)subscribers[i]).Invoke(payload); delivered++; }
                catch (Exception ex) { V2Log.Warning("[BT] learning transport failed: " + ex.Message); }
            }
            return delivered;
        }
    }
}
