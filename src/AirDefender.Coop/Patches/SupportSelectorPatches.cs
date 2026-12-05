using AirDefender;
using AirDefenderCoop.Commands;
using HarmonyLib;

namespace AirDefenderCoop.Patches
{
    /// <summary>
    /// AWACS / Nimrod map selectors (AwacsTargetSelector, NimrodSigintSelector). The selector is a
    /// throw-away object on the clicking player's PC. On a client the game's own click code runs
    /// locally; everything it changes goes through routed calls (SpawnMilitaryAsset,
    /// TryPrepareParkedLaunch, Configure, SetLoiterAt), each of which returns after the host has
    /// applied it and pushed the aircraft's new state. The tasking line the selector then writes to
    /// its own ASMA console ("AWACS LOITER", "AWACS TASKED", "SIGINT TASKED") is passed to the host,
    /// which posts it for everyone, the way a host's own click does.
    /// </summary>
    [HarmonyPatch]
    internal static class SupportSelectorPatches
    {
        private static int _depth;

        /// <summary>True while a selector's click handler runs on this PC.</summary>
        internal static bool InSelector => _depth > 0;

        [HarmonyPatch(typeof(AwacsTargetSelector), "Update")]
        [HarmonyPrefix]
        private static void AwacsEnter() => _depth++;

        [HarmonyPatch(typeof(AwacsTargetSelector), "Update")]
        [HarmonyFinalizer]
        private static void AwacsExit() => _depth--;

        [HarmonyPatch(typeof(NimrodSigintSelector), "Update")]
        [HarmonyPrefix]
        private static void NimrodEnter() => _depth++;

        [HarmonyPatch(typeof(NimrodSigintSelector), "Update")]
        [HarmonyFinalizer]
        private static void NimrodExit() => _depth--;

        /// <summary>Client: a message this player's selector just posted locally. Advisory lines are the tasking reports.</summary>
        internal static void ShareTaskingLine(AsmaMessage m)
        {
            if (!InSelector || m == null || m.severity != AsmaMessageSeverity.Advisory || string.IsNullOrEmpty(m.header)) return;
            CommandRouter.Route("SupportTaskingLine", w => { w.Str(m.header); w.Str(m.body ?? ""); });
        }

        internal static void RegisterCommands()
        {
            // The host's post is forwarded to every other client; the sender already has its own line.
            CommandRouter.Register("SupportTaskingLine", r =>
            {
                string header = r.Str(), body = r.Str();
                Replication.PresentationSync.AsmaSkipPeer = CoopSession.CurrentSender;
                try { AsmaService.PostSortie(header, body, AsmaMessageSeverity.Advisory); }
                finally { Replication.PresentationSync.AsmaSkipPeer = 0; }
            });
        }
    }
}
