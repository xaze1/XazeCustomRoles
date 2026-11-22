// Copyright (c) 2025 xaze_
//
// This source code is licensed under the MIT license found in the
// LICENSE file in the root directory of this source tree.
// 
// I <3 🦈s :3c

using System;
using System.Linq;
using GameCore;
using LabApi.Events.Arguments.PlayerEvents;
using LabApi.Events.Arguments.ServerEvents;
using LabApi.Events.CustomHandlers;
using LabApi.Features.Wrappers;
using NorthwoodLib.Pools;
using PlayerRoles;
using RueI.API;
using RueI.API.Elements;
using RueI.Utils;
using RueI.Utils.Enums;
using UnityEngine;
using XazeCustomRoles.Features;
using XazeCustomRoles.Features.Factions;
using XazeCustomRoles.Interfaces;
using XazeCustomRoles.Patches;
using Color = System.Drawing.Color;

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
        private static readonly Tag _summaryTag = new();
        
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
            var element = new BasicElement(800, GetRoundSummary(waitTime));
            foreach (var display in Player.ReadyList.Select(RueDisplay.Get))
                display.Show(_summaryTag, element, TimeSpan.FromSeconds(waitTime));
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

            if (CustomRoleManager.TryGet(ev.Player, out var manager) && manager._anySet && !manager.CurrentRole!.OnDying(ev))
                return;

            CustomRoleManager.DisableRole(ev.Player);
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

        private static string GetRoundSummary(int waitTime)
        {
            var sb = StringBuilderPool.Shared.Rent();

            sb.SetAlignment(AlignStyle.Center)
                .SetSize(60, MeasurementUnit.Percentage);

            sb.SetSize(90, MeasurementUnit.Percentage)
                .AppendLine("The Round has finished!")
                .CloseSize()
                .AddLinebreak();

            sb.SetSize(250, MeasurementUnit.Percentage)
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
                .CloseAlign()
            );
        }
    }
}
