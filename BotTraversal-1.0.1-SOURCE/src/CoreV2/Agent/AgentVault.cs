#nullable disable
using System;
using EFT;
using UnityEngine;
using BotTraversal.CoreV2.Knowledge;
using BotTraversal.CoreV2.Diagnostics;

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
                long injectStart = System.Diagnostics.Stopwatch.GetTimestamp();   // RC173w rule 4: EFT's own action, timed
                bool ok = MotionDriver.InjectVault(lease, v, out string error);
                double injectMs = (System.Diagnostics.Stopwatch.GetTimestamp() - injectStart) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                global::BotTraversal.CoreV2.Host.AgentScheduler.NoteInject(injectMs, EdgeId);
                vault.Injection(ok, error, Bot.Position, now);
                V2Log.Event("v2.agent.vault", Bot, new
                {
                    edgeId = EdgeId, kind = edge?.Kind.ToString(), strategy = vault.Climb ? "Climb" : "Vault", ok, error, injectMs = Math.Round(injectMs, 3),
                    entry = EntrySample(), corrections = vault.Corrections, blocks = vault.Blocks,
                    height = Math.Round(v.Height, 3), length = Math.Round(v.Length, 3), behindRatio = Math.Round(v.BehindRatio, 3), forwardVelocity = Math.Round(v.ForwardVelocity, 3),
                    body = Body(),
                    notice = MotionDriver.LastVaultNotice, noticePlayer = player?.GetType().Name,   // RC237: the game's vault notice (observers in multiplayer)
                    noticeSender = VaultNotice.SenderType, noticeSpeed = VaultNotice.LastSpeed < 0f ? (double?)null : Math.Round(VaultNotice.LastSpeed, 3)   // RC238: the version that told, the speed it carried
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

        // ---------------- RC170c: facing ----------------

        private float faceWrongSince = -1f, faceTurnSeconds, faceMaxError;
        private int faceTurnFrames;

        private void ResetFacing() { faceWrongSince = -1f; faceTurnSeconds = 0f; faceMaxError = 0f; faceTurnFrames = 0; stillLookFrames = 0; }

        /// <summary>
        /// RC170c: after Face (the steering target), turn the body itself when FacingPolicy says so: at once for a
        /// Vault / Climb entry, after LooseStuckSeconds of a wrong heading otherwise.
        /// </summary>
        private void TurnFacing(Vector3 face, bool precise, float now)
        {
            Player player = Bot?.GetPlayer;
            MovementContext mc = player?.MovementContext;
            face.y = 0f;
            if (mc == null || face.sqrMagnitude < 1e-6f) return;
            Vector3 fwd = mc.PlayerRealForward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-6f) return;
            float abs = Vector3.Angle(fwd, face);
            if (abs > faceMaxError) faceMaxError = abs;
            if (abs > FacingPolicy.LooseErrorDegrees) { if (faceWrongSince < 0f) faceWrongSince = now; }
            else faceWrongSince = -1f;
            if (!FacingPolicy.Direct(precise, abs, faceWrongSince < 0f ? 0f : now - faceWrongSince)) return;
            MotionDriver.TurnBody(lease, face, FacingPolicy.TurnRateDegrees * Time.deltaTime);
            faceTurnFrames++;
            faceTurnSeconds += Time.deltaTime;
        }

        /// <summary>RC172a2: a standing Climb (no room behind its raw start) turns in place: no input, the body turned toward the obstacle.</summary>
        private void TurnInPlaceTick(float now)
        {
            MotionDriver.Stop(lease, StopIntent.TurnInPlace);
            MotionDriver.Face(lease, vault.Direction);
            TurnFacing(vault.Direction, true, now);
        }

        /// <summary>
        /// RC172c2: no input of its own (EFT's Vault / Climb action, its landing, a Jump's flight): the look stays on the
        /// travel direction (FacingPolicy.HoldsTravelLook), and once EFT no longer owns the body (the landing) the body is
        /// turned there too, loose. Raid 20261117-231236: with no look set the box Climbs ended 47 - 92 degrees off.
        /// </summary>
        private void HoldTravelLook(float now)
        {
            bool climb = edgeClass == EdgeClass.VaultClimb, jumping = edgeClass == EdgeClass.Jump;
            if (!FacingPolicy.HoldsTravelLook(climb, jumping)) return;
            Vector3 travel = climb ? vault.Direction : jump.Direction;
            travel.y = 0f;
            if (travel.sqrMagnitude < 1e-6f) return;
            MotionDriver.Face(lease, travel);
            stillLookFrames++;
            if (FacingPolicy.StillTurnsBody(climb, vault.Phase == VaultPhase.Injected || vault.Phase == VaultPhase.InState))
                TurnFacing(travel, false, now);
        }

        private int stillLookFrames;

        private object FacingTrace() => new
        {
            turnFrames = faceTurnFrames, turnSeconds = Math.Round(faceTurnSeconds, 2), maxError = Math.Round(faceMaxError, 1),
            stillLookFrames,                                                                       // RC172c2
            actionEndHeading = float.IsNaN(vault.ActionEndHeading) ? -1 : Math.Round(vault.ActionEndHeading, 1)   // RC172c2: off the travel line when EFT's action ended
        };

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
                obstacle = new { recorded = d?.ObstacleName, hit = vault.ObstacleHit, matches = vault.ObstacleMatches, at = Math.Round(vault.ObstacleAt, 2) },
                door = DoorOnLine(),   // RC170d
                start = StartTrace()   // RC172a2
            };
        }

        /// <summary>RC170d: the door on the travel line at the takeover (null: none), for v2.agent.crossing.</summary>
        private object DoorOnLineAfter() => DoorOnLine(true);   // after the crossing: did the gate swing shut behind the body?

        private object DoorOnLine(bool afterInjection = false)
        {
            try
            {
                var d = vault.FindDoorOnLine(Bot.GetPlayer, afterInjection);
                if (d == null) return null;
                float swing = DoorPolicy.SwingFraction(d.CurrentAngle, d.GetAngle(EFT.Interactive.EDoorState.Shut), d.GetAngle(EFT.Interactive.EDoorState.Open));
                return new { id = d.Id, state = d.DoorState.ToString(), operatable = d.Operatable, swing = Math.Round(swing, 2) };
            }
            catch { return null; }
        }

        /// <summary>RC170: v2.agent.result / failure "vault" (G6: where it stopped and why).</summary>
        private object VaultTrace() => new
        {
            strategy = vault.Climb ? "Climb" : "Vault", phase = vault.Phase.ToString(), injected = vault.Injected, sawState = vault.SawState, state = vault.StateName,
            stateSeconds = Math.Round(vault.StateSeconds, 2), corrections = vault.Corrections, entryBlock = vault.EntryBlock, blocks = vault.Blocks,
            forward = Math.Round(vault.Forward, 2), lateral = Math.Round(vault.Lateral, 2), heading = Math.Round(vault.Heading, 1),
            entry = vault.Injected ? EntrySample() : null, landForward = Math.Round(vault.LandForward, 2), toSettle = Math.Round(vault.LandToSettle, 2),
            injectError = vault.InjectError, completion = vault.Completion,
            dismounted = vault.Dismounted, landRise = Math.Round(vault.LandRise, 2),   // RC170c: walked off the top to the settle point
            landing = new { frames = vault.LandingFrames, grounded = vault.LandingGroundedFrames, maxVy = Math.Round(vault.LandingMaxVerticalSpeed, 2), unsteady = vault.LandingUnsteady,
                            ungroundedRest = vault.LandedUngrounded, atSettle = vault.LandedAtSettle },   // RC173j: landed at the settle point   // RC170f; RC172c3: rested by the settle point, EFT said not grounded
            facing = FacingTrace(),                                                       // RC170c: body turns while lining up
            doorHeld = Math.Round(vault.DoorHeldSeconds, 2), doorAfter = vault.Injected ? DoorOnLineAfter() : null,   // RC170d
            culling = global::BotTraversal.CoreV2.Host.CullingExemption.Probe(Bot),   // RC170b: did ABC try to cull this bot
            start = StartTrace()   // RC172a2
        };

        /// <summary>RC172a2: the room behind the raw start, the lead-in it allowed, and the standing start's turn.</summary>
        private object StartTrace() => new
        {
            room = float.IsNaN(vault.RoomBehind) ? -1 : Math.Round(vault.RoomBehind, 2), leadIn = Math.Round(vault.LeadInLength, 2),
            standing = vault.Standing, turnSeconds = Math.Round(vault.TurnedSeconds, 2),
            rolling = vault.Rolling, rollingMissed = vault.RollingMissed, speedAlong = Math.Round(vault.SpeedAlong, 2)   // RC173f
        };
    }
}
