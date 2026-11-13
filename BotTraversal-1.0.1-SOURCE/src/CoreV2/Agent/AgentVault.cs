#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Knowledge;
using Runtime = BotTraversal.Core.FollowerTraversalTestRuntime;

namespace BotTraversal.CoreV2.Agent
{
    /// <summary>
    /// RC170: the agent's side of a Vault / Climb crossing. The executor decides; this releases sprint during the
    /// entry, performs the single injection through MotionDriver when the executor asks for it, clears the animator
    /// bools when an injected action fails before EFT took it, and writes the G6 trace (v2.agent.vault, and the
    /// "vault" field of v2.agent.crossing / result / failure).
    /// </summary>
    internal sealed partial class TraversalAgent
    {
        private ExecutorStatus TickVault(Player player, float now, out Vector3 dir)
        {
            if (vault.Phase == VaultPhase.LeadIn || vault.Phase == VaultPhase.RunIn) MotionDriver.ReleaseSprint(lease);   // contract: walk into the entry
            ExecutorStatus status = vault.Tick(Bot, player, now, blockedNow, out dir);
            if (status == ExecutorStatus.Running && vault.InjectNow)
            {
                VaultData d = edge?.Vault;
                var v = new MotionDriver.VaultInjection
                {
                    Climb = vault.Climb, Direction = vault.Direction, EdgeId = EdgeId,
                    VaultingPoint = d != null && !float.IsNaN(d.VaultingPoint.X) ? new Vector3(d.VaultingPoint.X, d.VaultingPoint.Y, d.VaultingPoint.Z) : new Vector3(float.NaN, 0f, 0f),
                    Height = d?.Height ?? 0f, Length = d?.Length ?? 0f, BehindRatio = d?.BehindRatio ?? 0f,
                    ForwardVelocity = d?.ForwardVelocity ?? 0f, DemonstratedSpeed = d?.DemonstratedSpeed ?? 0f
                };
                bool ok = MotionDriver.InjectVault(lease, v, out string error);
                vault.Injection(ok, error, Bot.Position, now);
                Runtime.WriteDiagnosticsV2Event("v2.agent.vault", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), strategy = vault.Climb ? "Climb" : "Vault", ok, error,
                    entry = EntrySample(), corrections = vault.Corrections, blocks = vault.Blocks,
                    height = Math.Round(v.Height, 3), length = Math.Round(v.Length, 3), behindRatio = Math.Round(v.BehindRatio, 3), forwardVelocity = Math.Round(v.ForwardVelocity, 3),
                    body = Body()
                });
                if (!ok) status = ExecutorStatus.Failed;
                dir = Vector3.zero;
            }
            if (status == ExecutorStatus.Failed)
            {
                if (vault.Phase == VaultPhase.Injected) { MotionDriver.ClearVault(lease); AgentHost.VaultNoState++; }
                if (!vault.Injected) AgentHost.VaultEntryFailures++;
            }
            return status;
        }

        private object EntrySample() => new
        {
            distance = Math.Round(vault.AtDistance, 2), forward = Math.Round(vault.AtForward, 2), lateral = Math.Round(vault.AtLateral, 2),
            heading = Math.Round(vault.AtHeading, 1), gain = Math.Round(vault.AtGain, 2), state = vault.AtState, sprinting = vault.AtSprinting,
            speed = Math.Round(vault.AtSpeed, 2), lateralTolerance = Math.Round(vault.LateralTolerance, 2)
        };

        /// <summary>RC170: v2.agent.crossing "vault": the data the executor starts from.</summary>
        private object VaultBegin()
        {
            VaultData d = edge?.Vault;
            return new
            {
                strategy = d == null ? null : d.Strategy, phase = vault.Phase.ToString(), refused = vault.FailureReason,
                rawStart = d == null ? null : V(new Vector3(d.RawStart.X, d.RawStart.Y, d.RawStart.Z)),
                forward = Math.Round(vault.Forward, 2), lateral = Math.Round(vault.Lateral, 2), heading = Math.Round(vault.Heading, 1),
                lateralTolerance = Math.Round(vault.LateralTolerance, 2), approachMode = d?.ApproachMode,
                obstacle = new { recorded = d?.ObstacleName, hit = vault.ObstacleHit, matches = vault.ObstacleMatches, at = Math.Round(vault.ObstacleAt, 2) }
            };
        }

        /// <summary>RC170: v2.agent.result / failure "vault" (G6: where it stopped and why).</summary>
        private object VaultTrace() => new
        {
            strategy = vault.Climb ? "Climb" : "Vault", phase = vault.Phase.ToString(), injected = vault.Injected, sawState = vault.SawState, state = vault.StateName,
            stateSeconds = Math.Round(vault.StateSeconds, 2), corrections = vault.Corrections, entryBlock = vault.EntryBlock, blocks = vault.Blocks,
            forward = Math.Round(vault.Forward, 2), lateral = Math.Round(vault.Lateral, 2), heading = Math.Round(vault.Heading, 1),
            entry = vault.Injected ? EntrySample() : null, landForward = Math.Round(vault.LandForward, 2), toSettle = Math.Round(vault.LandToSettle, 2),
            injectError = vault.InjectError, completion = vault.Completion,
            culling = global::BotTraversal.CoreV2.Host.CullingExemption.Probe(Bot)   // RC170b: did ABC try to cull this bot
        };
    }
}
