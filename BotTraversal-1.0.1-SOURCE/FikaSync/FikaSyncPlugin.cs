// RC215: Bot Traversal's Fika transport (an addon). Bot Traversal never references Fika; this addon only carries what
// BotTraversal.Api.LearningNetworkBridge raises on a Fika client to the host, and hands it to the bridge there.
using System;
using System.Text;
using BepInEx;
using BotTraversal.Api;
using Comfort.Common;
using EFT;
using Fika.Core.Main.Utils;
using Fika.Core.Modding;
using Fika.Core.Modding.Events;
using Fika.Core.Networking;
using Fika.Core.Networking.LiteNetLib;
using Fika.Core.Networking.LiteNetLib.Utils;

namespace BotTraversal.FikaSync
{
    /// <summary>
    /// Every bot runs on the Fika host, so only the host needs Bot Traversal's links; every player records on their own game. On a
    /// client this addon sends each finished demonstration Bot Traversal raises to the host (reliable, in order); on the host it
    /// hands each one to Bot Traversal, which checks it with its own bot-body tests and publishes it. It uses Fika's public modding
    /// API only (the network manager event, the packet registry, SendData) - no version is pinned. If that API is not there, the
    /// addon stays detached: a client then records nothing and the host's bots keep the links they have.
    /// </summary>
    [BepInPlugin(Guid, "Bot Traversal Fika Sync", "2.1.0")]
    [BepInDependency("bottraversal.standalone", BepInDependency.DependencyFlags.HardDependency)]
    [BepInDependency("com.fika.core", BepInDependency.DependencyFlags.HardDependency)]
    public sealed class FikaSyncPlugin : BaseUnityPlugin
    {
        public const string Guid = "bottraversal.fikasync";
        private const string TransportName = "Fika";

        private static IFikaNetworkManager manager;
        private static BepInEx.Logging.ManualLogSource log;
        private static int sent, received, refused;

        private void Awake()
        {
            log = Logger;
            try
            {
                FikaEventDispatcher.SubscribeEvent<FikaNetworkManagerCreatedEvent>(OnManagerCreated);
                FikaEventDispatcher.SubscribeEvent<FikaGameEndedEvent>(OnGameEnded);
                LearningNetworkBridge.DemonstrationReady += Send;
                Logger.LogInfo("Bot Traversal Fika Sync 2.1.0 loaded (bridge v" + LearningNetworkBridge.Version + ")");
            }
            catch (Exception ex)
            {
                Logger.LogWarning("Bot Traversal Fika Sync could not attach to Fika (" + ex.Message + "); multiplayer learning stays off.");
            }
        }

        private static void OnManagerCreated(FikaNetworkManagerCreatedEvent e)
        {
            try
            {
                manager = e?.Manager;
                if (manager == null) return;
                manager.RegisterPacket<DemonstrationPacket, NetPeer>(OnPacket);
                sent = received = refused = 0;
                LearningNetworkBridge.AttachTransport(TransportName);
            }
            catch (Exception ex)
            {
                manager = null;
                log?.LogWarning("Bot Traversal Fika Sync: the packet could not be registered (" + ex.Message + ").");
            }
        }

        private static void OnGameEnded(FikaGameEndedEvent e)
        {
            if (manager != null) log?.LogInfo($"Bot Traversal Fika Sync: raid over - sent {sent}, received {received}, refused {refused}.");
            manager = null;
            LearningNetworkBridge.DetachTransport(TransportName);
        }

        /// <summary>A client's finished demonstration, sent to the host. The host reads its own player's directly.</summary>
        private static void Send(string payload)
        {
            if (FikaBackendUtils.IsServer) return;
            if (manager == null) throw new InvalidOperationException("no Fika network");
            var packet = new DemonstrationPacket
            {
                Sender = Singleton<GameWorld>.Instance?.MainPlayer?.ProfileId ?? string.Empty,
                Payload = Encoding.UTF8.GetBytes(payload ?? string.Empty)
            };
            manager.SendData(ref packet, DeliveryMethod.ReliableOrdered, false);
            sent++;
        }

        /// <summary>The host: a client's demonstration, handed to Bot Traversal as it came.</summary>
        private static void OnPacket(DemonstrationPacket packet, NetPeer peer)
        {
            if (!FikaBackendUtils.IsServer || packet == null) return;
            received++;
            string sender = string.IsNullOrEmpty(packet.Sender) ? "unnamed" : packet.Sender;
            if (packet.Version != DemonstrationPacket.CurrentVersion ||
                !LearningNetworkBridge.Submit(sender, Encoding.UTF8.GetString(packet.Payload ?? Array.Empty<byte>()))) refused++;
        }
    }

    /// <summary>One demonstration: the sender's player profile id and Bot Traversal's JSON text (UTF-8).</summary>
    public sealed class DemonstrationPacket : INetSerializable
    {
        public const int CurrentVersion = 1;
        private const int MaxSenderLength = 128;

        public int Version = CurrentVersion;
        public string Sender = string.Empty;
        public byte[] Payload = Array.Empty<byte>();

        public void Serialize(NetDataWriter writer)
        {
            writer.Put(Version);
            writer.Put(Sender ?? string.Empty, MaxSenderLength);
            writer.PutBytesWithLength(Payload ?? Array.Empty<byte>());
        }

        public void Deserialize(NetDataReader reader)
        {
            Version = reader.GetInt();
            Sender = reader.GetString(MaxSenderLength);
            Payload = reader.GetBytesWithLength();
        }
    }
}
