using EFT;
using EFT.Vaulting;
using System;
using UnityEngine;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.Core
{
    /// <summary>
    /// Optional integration point for multiplayer transports. Bot Traversal owns traversal intent
    /// but does not reference Fika. A transport addon can subscribe and replay the same native EFT
    /// vault parameters for remote observers.
    /// RC178 (retirement plan, item 7): the file is Core v2's (CoreV2/Api); the public type keeps its
    /// name and namespace, so an addon built against it needs no change. Its error lines go to Core v2's output.
    /// </summary>
    public static class FollowerNativeVaultNetworkBridge
    {
        public sealed class VaultEvent
        {
            public Player Player;
            public string ProfileId;
            public EVaultingStrategy Strategy;
            public Vector3 VaultingPoint;
            public float VaultingHeight;
            public float VaultingLength;
            public float DemonstratedVaultingSpeed;
            public float BehindObstacleRatio;
            public float AbsoluteForwardVelocity;
            public int EdgeId;
            public float TriggeredAt;
        }

        public static event Action<VaultEvent> VaultInjected;

        internal static void Publish(VaultEvent value)
        {
            if (value == null)
            {
                return;
            }

            Delegate[] subscribers = VaultInjected?.GetInvocationList();
            if (subscribers == null)
            {
                return;
            }

            for (int i = 0; i < subscribers.Length; i++)
            {
                try
                {
                    ((Action<VaultEvent>)subscribers[i]).Invoke(value);
                }
                catch (Exception ex)
                {
                    V2Log.Error("[TraversalTest][FikaBridge] Native vault subscriber failed.");
                    V2Log.Error(ex);
                }
            }
        }
    }
}
