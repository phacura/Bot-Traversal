#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using BotTraversal.CoreV2.Diagnostics;

namespace BotTraversal.CoreV2.Host
{
    /// <summary>
    /// RC178 (retirement plan, item 10): the per-bot update fan-out is Core v2's. The plugin's frame loop calls Invoke once
    /// per bot it updates; a subscriber registers by id (the legacy core subscribes at its start and leaves at its end,
    /// through its old name BotOwnerUpdateHub, which forwards here). A subscriber that throws is logged and the others
    /// still run, in their registration order. Behaviour unchanged.
    /// </summary>
    internal static class BotUpdateHub
    {
        private static readonly Dictionary<string, Action<BotOwner>> Subscribers = new Dictionary<string, Action<BotOwner>>(StringComparer.Ordinal);

        internal static void Register(string id, Action<BotOwner> callback) { if (id != null && callback != null) Subscribers[id] = callback; }
        internal static void Unregister(string id) { if (id != null) Subscribers.Remove(id); }
        internal static int Count => Subscribers.Count;

        internal static void Invoke(BotOwner bot)
        {
            foreach (var callback in Subscribers.Values.ToArray())
                try { callback(bot); } catch (Exception e) { V2Log.Error(e); }
        }

        internal static void Clear() => Subscribers.Clear();
    }
}
