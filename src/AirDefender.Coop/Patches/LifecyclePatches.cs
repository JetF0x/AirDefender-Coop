using AirDefender;
using AirDefenderCoop.Bootstrap;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace AirDefenderCoop.Patches
{
    /// <summary>Session-lifecycle hooks: survive menu resets, follow host loads, block client saves.</summary>
    [HarmonyPatch]
    internal static class LifecyclePatches
    {
        // Returning to the main menu destroys every DontDestroyOnLoad root except Steam's,
        // which would take the BepInEx manager (and this plugin) with it.
        [HarmonyPatch(typeof(GameResetService), nameof(GameResetService.IsProcessLifetimePlatformRoot))]
        [HarmonyPostfix]
        private static void KeepModRoots(GameObject root, ref bool __result)
        {
            if (__result || root == null) return;
            if (root.GetComponent<BaseUnityPlugin>() != null || root.name == "BepInEx_Manager") __result = true;
        }

        [HarmonyPatch(typeof(GameResetService), nameof(GameResetService.ResetToMainMenu))]
        [HarmonyPrefix]
        private static void OnResetToMenu()
        {
            if (CoopSession.IsHost) WorldSync.HostReturnedToMenu();
            else if (CoopSession.IsClient && CoopSession.Connected && !ClientGate.InAllowedScope)
            {
                // The client chose to leave the shared world.
                CoopLog.Info("Client returned to the menu; leaving the co-op session");
                SteamLobbyService.Leave();
                CoopSession.Stop("partner returned to the menu");
            }
        }

        // Host loads a save mid-session: the client must get the new world.
        [HarmonyPatch(typeof(GameSaveManager), nameof(GameSaveManager.LoadFromPath))]
        [HarmonyPrefix]
        private static bool BeforeLoad(ref bool __result)
        {
            if (CoopSession.IsClient && CoopSession.Connected && !WorldSync.ApplyingRemoteWorld)
            {
                Ui.CoopToast.Show("Only the host can load a game during co-op");
                __result = false;
                return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(GameSaveManager), nameof(GameSaveManager.LoadFromPath))]
        [HarmonyPostfix]
        private static void AfterLoad(bool __result)
        {
            if (__result && CoopSession.IsHost && CoopSession.Connected) WorldSync.RequestResend("host loaded a save");
        }

        // The client's world belongs to the host; saving it locally would only create confusing files.
        [HarmonyPatch(typeof(GameSaveManager), nameof(GameSaveManager.SaveAs))]
        [HarmonyPrefix]
        private static bool BeforeSave(ref bool __result)
        {
            if ((CoopSession.IsClient && CoopSession.Connected) || CoopConfig.Sandbox)
            {
                if (!CoopConfig.Sandbox) Ui.CoopToast.Show("Only the host can save during co-op");
                __result = false;
                return false;
            }
            return true;
        }

        // Starting directly from the exe must not bounce through Steam into the registered install.
        [HarmonyPatch(typeof(Steamworks.SteamAPI), nameof(Steamworks.SteamAPI.RestartAppIfNecessary))]
        [HarmonyPrefix]
        private static bool NoRestart(ref bool __result)
        {
            __result = false;
            return false;
        }

        private static bool ConnectedClient => CoopSession.IsClient && CoopSession.Connected;

        // 0.9.0 pause menu NEW SESSION (and the training modes) reset to the menu and auto-start a solo
        // game, which would silently drop a client out of co-op. END SESSION still leaves on purpose.
        [HarmonyPatch(typeof(LoginScreenUI), nameof(LoginScreenUI.StartNewSessionFromPauseMenu))]
        [HarmonyPrefix]
        internal static bool NoClientNewSession()
        {
            if (!ConnectedClient || ClientGate.InAllowedScope) return true;
            Ui.CoopToast.Show("Only the host can start a new session. END SESSION leaves the co-op game.");
            try { TopRightMenuUI.Close(); } catch { }
            return false;
        }

        // QUIT TO DESKTOP (Ctrl+Q) saves first; client and sandbox saves are refused, which would cancel the quit.
        [HarmonyPatch(typeof(TopRightMenuUI), nameof(TopRightMenuUI.TryExit))]
        [HarmonyPrefix]
        private static bool QuitWithoutSave(ref bool __result)
        {
            if (!(ConnectedClient || CoopConfig.Sandbox)) return true;
            var ui = TopRightMenuUI.instance;
            __result = ui != null && ui.isActiveAndEnabled && (ui._desktopQuit.IsPending || ui._desktopQuit.Queue());
            return false;
        }

        // Watch Briefing (0.9.0): every LoadFromPath, including the co-op world join, opens it and stops the
        // clock until the player takes the watch. The host owns time, so on a client it is information only.
        [HarmonyPatch(typeof(WatchBriefingUI), nameof(WatchBriefingUI.Hold))]
        [HarmonyPrefix]
        private static bool NoClientBriefingHold() => !ConnectedClient;

        // Re-sent worlds (host load, resync) and scripted runs: close it straight away.
        [HarmonyPatch(typeof(WatchBriefingUI), nameof(WatchBriefingUI.Open))]
        [HarmonyPostfix]
        private static void AutoTakeWatch()
        {
            if (ConnectedClient && (WorldSync.WorldGeneration > 1 || Diagnostics.AutoTest.Active))
                WatchBriefingUI.TakeTheWatch();
        }

        // A client's ESC menu must not stop its local clock (TimeSync would fight it every half second).
        [HarmonyPatch(typeof(TopRightMenuUI), nameof(TopRightMenuUI.PauseGameForMenu))]
        [HarmonyPrefix]
        private static bool NoClientMenuPause() => !ClientGate.PuppetActive;

        // Automatic saves (FrontEndAutosaveService -> BeginDeferredSave) bypass SaveAs. Off in 0.9.0, but a
        // client must never write the shared world into the player's saves.
        [HarmonyPatch(typeof(FrontEndAutosaveService), "Update")]
        [HarmonyPrefix]
        private static bool NoClientAutosave() => !ConnectedClient && !CoopConfig.Sandbox;

        // RestoreVFRAircraft's orbit branch starts VfrLocalSortieController.LoiterThenRtb, a coroutine that sends
        // the flight home and destroys it after a random time. Coroutines aren't gated: on clients the host's
        // despawn and field sync own that.
        [HarmonyPatch(typeof(VfrLocalSortieController), nameof(VfrLocalSortieController.ResumeRestoredOrbit))]
        [HarmonyPostfix]
        private static void NoClientVfrLoiterTimer(VfrLocalSortieController __instance)
        {
            if (ConnectedClient && __instance != null) __instance.StopAllCoroutines();
        }

        // Pause-menu mode buttons (Combat Ready, Instant Action, Trade Training, Basic Training) go through an
        // explicit interface implementation, found by name suffix.
        [HarmonyPatch]
        private static class StartModePatch
        {
            private static System.Reflection.MethodBase TargetMethod() =>
                AccessTools.FirstMethod(typeof(TopRightMenuUI), m => m.Name.EndsWith("IFrontEndConsoleHost.StartMode"));

            private static bool Prefix() => NoClientNewSession();
        }
    }
}
