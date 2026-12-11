// Copyright (c) 2025 xaze_
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
// 
// I <3 🦈s :3c

using System.Linq;
using CustomPlayerEffects;
using GameCore;
using InventorySystem.Items.Scp1509;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.CustomHandlers;
using LabApi.Events.Handlers;
using LabApi.Features.Wrappers;
using Mirror;
using NorthwoodLib.Pools;
using PlayerRoles;
using UnityEngine;
using XazeAPI.API.Enums;
using XazeAPI.API.Extensions;
using XazeCustomRoles.Features;
using XazeCustomRoles.Features.Factions;
using XazeCustomRoles.Interfaces;
using XazeCustomRoles.Patches;
using Color = System.Drawing.Color;
using Scp1509Item = InventorySystem.Items.Scp1509.Scp1509Item;

namespace XazeCustomRoles
{
    public class CustomRoleHandler : CustomEventsHandler
    {
        public static readonly CustomRoleHandler Instance;
        static CustomRoleHandler()
        {
            Instance = new();
            _winningFaction = new UnclassifiedFaction();
        }

        private static bool RoundCanEnd;
        public static ICustomFaction WinningFaction => _winningFaction;
        private static ICustomFaction _winningFaction;

        public override void OnPlayerScp1509Resurrecting(PlayerScp1509ResurrectingEventArgs ev)
        {
            if (!ev.IsAllowed || ev.RevivedPlayer is not { IsDestroyed: false } || !CustomRoleManager.TryGetRole(ev.Player, out var role) || role is not IResurrectable resurrectable)
                return;

            var effect = ev.KilledPlayer.GetEffect<PocketCorroding>();
            bool isEnabled = effect?.IsEnabled ?? false;
            var captured = effect!.CapturePosition;
            
            Vector3 position = ev.KilledPlayer.Position;
            if (!Physics.Raycast(position, Vector3.down, 1f, Scp1509Item.ValidGroundLinecast))
                position = ev.Player.Position;
            resurrectable.Resurrect(ev.KilledPlayer, ev.RevivedPlayer, position);

            var item = ev.Item;
            item.NextResurrectTime = item.ReviveCooldown;
            
            if (ev.RevivedPlayer is { IsAlive: true })
            {
                item.Base.RevivedPlayers.Add(ev.RevivedPlayer.ReferenceHub);
                if (isEnabled)
                {
                    var pocket = ev.RevivedPlayer.GetEffect<PocketCorroding>();
                    pocket!.ServerSetState(1);
                    pocket.ServerOverrideCapturePosition(captured);
                }
                
                ev.RevivedPlayer.AddEffect<Blurred>(1, item.RevivedPlayerBlurTime);
                foreach (var revived in item.RevivedPlayers.Where(plr => Vector3.Distance(plr.Position, ev.Player.Position) <= item.RevivedPlayerAOEBonusAHPDistance))
                    revived.CreateAhpProcess(item.RevivedPlayerAOEBonusAHP, item.RevivedPlayerAOEBonusAHP, 0, 0.7f, 0f, false);
                
                item.Base.SendRpc(Scp1509MessageType.SpawnResurrectParticles, writer => writer.WriteVector3(ev.RevivedPlayer.Position));
                PlayerEvents.OnScp1509Resurrected(new (item.Base.Owner, item.Base, ev.KilledPlayer.ReferenceHub, ev.RevivedPlayer.ReferenceHub, ev.RevivedPlayer.Role));
            }
            
            ev.IsAllowed = false;
        }

        public override void OnServerRoundEnding(RoundEndingEventArgs ev)
        {
            ev.IsAllowed = RoundCanEnd;
            ev.LeadingTeam = WinningFaction.WinTeam;
        }

        public override void OnServerRoundEnded(RoundEndedEventArgs ev)
        {
            if (WinningFaction is null or BaseGameFaction)
                return;

            ev.ShowSummary = false;

            var waitTime = Mathf.Clamp(ConfigFile.ServerConfig.GetInt("auto_round_restart_time", 10), 5, 1000);
            // Show custom Round Summary
        }

        public override void OnServerRoundEndingConditionsCheck(RoundEndingConditionsCheckEventArgs ev)
        {
            ev.CanEnd = RoundCanEnd;
        }

        public override void OnPlayerChangingRole(PlayerChangingRoleEventArgs ev)
        {
            if (ev.OldRole == null || ev.NewRole == ev.OldRole.RoleTypeId)
                return;

            CustomRoleManager.DisableRole(ev.Player);
        }

        public override void OnPlayerChangedRole(PlayerChangedRoleEventArgs ev)
        {
            if (ev.NewRole == null || ev.NewRole.RoleTypeId == ev.OldRole)
                return;
            
            RoundCanEnd = ShouldEndRound(out _winningFaction);
        }

        public override void OnPlayerDying(PlayerDyingEventArgs ev)
        {
            if (ev?.Player == null)
                return;

            if (CustomRoleManager.TryGetRole(ev.Player, out var role))
                role.OnDying(ev);
        }

        public override void OnPlayerDeath(PlayerDeathEventArgs ev)
        {
            if (ev?.Player == null)
                return;
            
            RoundCanEnd = ShouldEndRound(out _winningFaction);
        }

        public override void OnPlayerSpawned(PlayerSpawnedEventArgs ev)
        {
            if (ev?.Player == null)
                return;

            RoundCanEnd = ShouldEndRound(out _winningFaction);
        }

        public override void OnPlayerLeft(PlayerLeftEventArgs ev)
        {
            if (ev?.Player == null)
                return;
            
            CustomRoleManager.DisableRole(ev.Player);
            RoundCanEnd = ShouldEndRound(out _winningFaction);
        }

        private static bool ShouldEndRound(out ICustomFaction winningFaction)
        {
            var alivePlayers = Player.ReadyList.Where(p => p.IsAlive && (p.Role != RoleTypeId.Tutorial || CustomRoleManager.IsCustomRole(p))).ToList();
            var aliveFactions = alivePlayers.Select(p => CustomRoleManager.GetTeam(p).Faction).Distinct(new FactionComparer()).ToList();

            if (aliveFactions.Count == 0)
            {
                winningFaction = new UnclassifiedFaction();
                return true;
            }

            winningFaction = aliveFactions.OrderByDescending(f => f.WinningWeight).First();
            var outcome = !alivePlayers.Any(p1 => alivePlayers.Any(p2 => p1 != p2 && CustomRoleManager.IsEnemy(p1, p2)));
            
            //Logging.Debug("AlivePlayers:", alivePlayers.Count, "| AliveFactions:", aliveFactions.Count, "| RoundCanEnd:", outcome, "| WinningFaction:", winningFaction, "| WinTeam:", winningFaction?.WinTeam?? RoundSummary.LeadingTeam.Draw);
            return outcome;
        }

        public override void OnServerWaitingForPlayers()
        {
            FootprintPatch.SavedRoles.Clear();
        }

        /*
        private static string GetRoundSummary(int waitTime)
        {
            var sb = StringBuilderPool.Shared.Rent();

            sb.SetAlignment(Alignment.Center)
                .SetSize(60, Measurement.Percentage);

            sb.SetSize(90, Measurement.Percentage)
                .AppendLine("The Round has finished!")
                .CloseSize()
                .AddLinebreak();

            sb.SetSize(250, Measurement.Percentage)
                .SetBold()
                .SetColor(WinningFaction.DisplayColor)
                .AppendLine(WinningFaction.DisplayName + " wins")
                .CloseColor()
                .CloseBold()
                .CloseSize();

            // Seperator
            sb.AddLinebreak();

            if (!Warhead.IsDetonated)
                sb.AppendLine("The Alpha Warhead was not detonated during this mission.");
            else
                sb.Append("The Alpha Warhead's detonation terminated ")
                    .SetColor(Color.Red)
                    .Append(AlphaWarheadController.Singleton.WarheadKills)
                    .CloseColor()
                    .AppendLine(" beings.");

            // Seperator
            sb.AddLinebreak();
            
            sb.SetColor(Color.Red)
                .Append(RoundSummary.EscapedClassD)
                .CloseColor()
                .Append("/")
                .SetColor(Color.Red)
                .Append("15")
                .CloseColor()
                .AppendLine(" Class-D Escaped");
            
            sb.SetColor(Color.Red)
                .Append(RoundSummary.EscapedScientists)
                .CloseColor()
                .Append("/")
                .SetColor(Color.Red)
                .Append("5")
                .CloseColor()
                .AppendLine(" Scientist(s) survived");
            
            sb.SetColor(Color.Red)
                .Append(RoundSummary.singleton.classlistStart.scps_except_zombies - RoundSummary.SurvivingSCPs)
                .CloseColor()
                .Append("/")
                .SetColor(Color.Red)
                .Append(RoundSummary.singleton.classlistStart.scps_except_zombies)
                .CloseColor()
                .AppendLine(" terminated SCPs");

            // Seperator
            sb.AddLinebreak();
            
            sb.Append("The mission took ")
                .SetColor(Color.Red)
                .Append(RoundSummary.roundTime / 60)
                .CloseColor()
                .Append(" minutes and ")
                .SetColor(Color.Red)
                .Append(RoundSummary.roundTime % 60)
                .CloseColor()
                .AppendLine(" seconds.");
            
            sb.Append("Next Round in ")
                .SetColor(Color.Red)
                .Append(waitTime)
                .CloseColor()
                .AppendLine(" seconds.");

            sb.Append("The SCPs killed ")
                .SetColor(Color.Red)
                .Append(RoundSummary.KilledBySCPs)
                .CloseColor()
                .AppendLine(" human beings.");

            return StringBuilderPool.Shared.ToStringReturn(sb
                .CloseSize()
                .CloseAlignment()
            );
        }*/
    }
}
