using System;
using System.Collections.Generic;
using System.Linq;
using AirDefender;
using HarmonyLib;
using UnityEngine;

namespace AirDefenderCoop.Diagnostics
{
    /// <summary>
    /// "host-support" / "client-support": the AWACS and Nimrod map selectors used from a client. The
    /// client opens the game's own selector (as the ASSETS / airfield panels do) and the test fakes the
    /// map click, so the game's click code runs unchanged: launch an AWACS to a loiter point, re-task
    /// it against a track, launch a Nimrod. The host checks its aircraft and its ASMA console.
    /// </summary>
    public static partial class AutoTest
    {
        private static Harmony _inputHarmony;
        private static bool _fakePosition, _fakeClick;
        private static Vector2 _fakeScreen;

        private static AwacsMover _testAwacs;
        private static string _testTrack;
        private static HashSet<AwacsMover> _awacsBefore;
        private static HashSet<NimrodSigintMover> _nimrodBefore;

        // ------------------------------------------------------------ fake mouse (test only)

        private static void EnsureInputPatches()
        {
            if (_inputHarmony != null) return;
            _inputHarmony = new Harmony("airdefender.coop.autotest.input");
            var t = typeof(MouseInputService);
            _inputHarmony.Patch(AccessTools.Method(t, nameof(MouseInputService.GetButtonDown)), postfix: new HarmonyMethod(typeof(AutoTest), nameof(FakeButtonDown)));
            _inputHarmony.Patch(AccessTools.PropertyGetter(t, nameof(MouseInputService.Position)), postfix: new HarmonyMethod(typeof(AutoTest), nameof(FakePosition2)));
            _inputHarmony.Patch(AccessTools.PropertyGetter(t, nameof(MouseInputService.PositionV3)), postfix: new HarmonyMethod(typeof(AutoTest), nameof(FakePosition3)));
        }

        private static void FakeButtonDown(int button, ref bool __result) { if (_fakeClick && button == 0) __result = true; }
        private static void FakePosition2(ref Vector2 __result) { if (_fakePosition) __result = _fakeScreen; }
        private static void FakePosition3(ref Vector3 __result) { if (_fakePosition) __result = new Vector3(_fakeScreen.x, _fakeScreen.y, 0f); }

        private static void StopFakeMouse() { _fakeClick = false; _fakePosition = false; }

        /// <summary>A screen point with no track within 80 px (the AWACS selector treats a click near a track as "support that track").</summary>
        private static Vector2 ClearScreenPoint()
        {
            var cam = Camera.main;
            var tracks = UnityEngine.Object.FindObjectsByType<TrackRenderer>(FindObjectsSortMode.None)
                .Where(t => t != null).Select(t => (Vector2)cam.WorldToScreenPoint(t.transform.position)).ToList();
            float w = Screen.width, h = Screen.height;
            var candidates = new[]
            {
                new Vector2(w * 0.62f, h * 0.55f), new Vector2(w * 0.45f, h * 0.6f), new Vector2(w * 0.7f, h * 0.4f),
                new Vector2(w * 0.35f, h * 0.45f), new Vector2(w * 0.55f, h * 0.3f), new Vector2(w * 0.8f, h * 0.65f),
            };
            foreach (var c in candidates)
                if (tracks.All(t => Vector2.Distance(t, c) > 80f)) return c;
            return candidates[0];
        }

        private static (string baseName, string assetType) FindSupportBase(string typeContains)
        {
            Bootstrapper.EnsureManifestEntriesCache();
            foreach (var kv in Bootstrapper.s_manifestEntriesByBase)
                foreach (var e in kv.Value)
                {
                    if (string.IsNullOrEmpty(e.assetName) || e.assetName.IndexOf(typeContains, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    try { if (Bootstrapper.GetRemainingCountForBaseAndType(kv.Key, e.assetName) > 0) return (kv.Key, e.assetName); }
                    catch { }
                }
            return (null, null);
        }

        private static bool ConsoleHas(string header) =>
            AsmaService.GetMessages().Any(m => m != null && string.Equals(m.header, header, StringComparison.OrdinalIgnoreCase));

        // ------------------------------------------------------------ client

        private static void AddClientSupportChecks()
        {
            _steps.Add(new Step { Name = "wait for host world", Ready = () => ClientGate.PuppetActive, Delay = 15f, Timeout = 180f });
            _steps.Add(TakeWatchStep());

            // 1. AWACS from a base to a loiter point (deferred selector: ASSETS / airfield panel "TASK").
            _steps.Add(new Step
            {
                Name = "client opens the AWACS selector and clicks the map",
                Run = () =>
                {
                    var (b, type) = FindSupportBase("awacs");
                    if (b == null) (b, type) = FindSupportBase("sentry");
                    if (b == null) throw new Exception("no base with an AWACS in the manifest");
                    _awacsBefore = new HashSet<AwacsMover>(AwacsMover.GetAllActive().Where(a => a != null && !a.IsParkedAtBase()));
                    EnsureInputPatches();
                    AwacsTargetSelector.StartDeferredSelection(b, type, ignoreAssetsWindow: true);
                    _fakeScreen = ClearScreenPoint();
                    _fakePosition = _fakeClick = true;
                    CoopLog.Info($"[AUTOTEST] AWACS selector opened for {b} ({type}), clicking screen {_fakeScreen}");
                },
            });
            _steps.Add(new Step
            {
                Name = "AWACS selector finished", Ready = () => !AwacsTargetSelector.IsActiveNow(), Timeout = 15f, Delay = 0.2f,
                Run = () =>
                {
                    StopFakeMouse();
                    _testAwacs = AwacsMover.GetAllActive().FirstOrDefault(a => a != null && !a.IsParkedAtBase() && !_awacsBefore.Contains(a));
                    Report(_testAwacs != null && _testAwacs.hasExplicitLoiter,
                        $"AWACS launched by the client's selector ({(_testAwacs != null ? _testAwacs.ContactId + " phase " + _testAwacs.phase + " order " + _testAwacs.lastOrderType : "none airborne")})");
                    Report(ConsoleHas("AWACS LOITER"), "client console shows AWACS LOITER");
                },
            });

            // 2. Re-task that AWACS against a track (selector click on a track -> AwacsMover.Configure).
            _steps.Add(new Step
            {
                Name = "client tasks the AWACS against a track", Delay = 6f, Timeout = 60f,
                Ready = () => _testAwacs == null || TrackManager.Instance != null && TrackManager.Instance.contactToTrack.Count > 0,
                Run = () =>
                {
                    if (_testAwacs == null) throw new Exception("no AWACS from step 1");
                    if (!AwacsTargetSelector.StartSelection(_testAwacs, ignoreAssetsWindow: true)) throw new Exception("selector refused");
                    var cam = Camera.main;
                    var sel = AwacsTargetSelector.instance;
                    _fakePosition = true;
                    _testTrack = null;
                    foreach (var kv in TrackManager.Instance.contactToTrack)
                    {
                        var r = kv.Value?.renderer;
                        if (r == null || kv.Key == _testAwacs.ContactId) continue;
                        Vector3 sp = cam.WorldToScreenPoint(r.transform.position);
                        if (sp.x < 0 || sp.y < 0 || sp.x > Screen.width || sp.y > Screen.height) continue;
                        _fakeScreen = sp;
                        if (sel.IsPointerOverBlockingUi()) continue;
                        var hit = sel.FindNearestTrackAtMouse();
                        if (hit == null) continue;
                        _testTrack = hit.ContactId;
                        break;
                    }
                    if (_testTrack == null) { StopFakeMouse(); AwacsTargetSelector.CancelSelection(); throw new Exception("no clickable track on screen"); }
                    _fakeClick = true;
                    CoopLog.Info($"[AUTOTEST] AWACS selector opened for {_testAwacs.ContactId}, clicking track {_testTrack}");
                },
            });
            _steps.Add(new Step
            {
                Name = "AWACS track tasking finished", Ready = () => !AwacsTargetSelector.IsActiveNow(), Timeout = 15f, Delay = 0.2f,
                Run = () =>
                {
                    StopFakeMouse();
                    Report(_testAwacs != null && _testTrack != null && _testAwacs.enemyContactId == _testTrack && !_testAwacs.hasExplicitLoiter,
                        $"AWACS tasked against track {_testTrack} by the client's selector (target {_testAwacs?.enemyContactId}, order {_testAwacs?.lastOrderType})");
                    Report(ConsoleHas("AWACS TASKED"), "client console shows AWACS TASKED");
                },
            });

            // 3. Nimrod from a base (deferred selector).
            _steps.Add(new Step
            {
                Name = "client opens the Nimrod selector and clicks the map", Delay = 4f,
                Run = () =>
                {
                    var (b, type) = FindSupportBase("nimrod");
                    if (b == null) throw new Exception("no base with a Nimrod in the manifest");
                    _nimrodBefore = new HashSet<NimrodSigintMover>(NimrodSigintMover.GetAllNimrods().Where(n => n != null && !n.IsParkedAtBase));
                    EnsureInputPatches();
                    NimrodSigintSelector.StartDeferredSelection(b, type, ignoreAssetsWindow: true);
                    _fakeScreen = ClearScreenPoint();
                    _fakePosition = _fakeClick = true;
                    CoopLog.Info($"[AUTOTEST] Nimrod selector opened for {b} ({type}), clicking screen {_fakeScreen}");
                },
            });
            _steps.Add(new Step
            {
                Name = "Nimrod selector finished", Ready = () => !NimrodSigintSelector.IsActiveNow(), Timeout = 15f, Delay = 0.2f,
                Run = () =>
                {
                    StopFakeMouse();
                    var n = NimrodSigintMover.GetAllNimrods().FirstOrDefault(x => x != null && !x.IsParkedAtBase && !_nimrodBefore.Contains(x));
                    Report(n != null, $"Nimrod launched by the client's selector ({(n != null ? n.ContactId + " phase " + n.phase : "none airborne")})");
                    Report(ConsoleHas("SIGINT TASKED"), "client console shows SIGINT TASKED");
                },
            });
            _steps.Add(new Step { Name = "client support state", Delay = 30f, Run = () => DumpSupport("client") });
            _steps.Add(new Step { Name = "client support state 2", Delay = 70f, Run = () => DumpSupport("client") });
        }

        private static void DumpSupport(string who)
        {
            foreach (var a in AwacsMover.GetAllActive().Where(a => a != null && !a.IsParkedAtBase()))
                CoopLog.Info($"[AUTOTEST] {who} AWACS {a.ContactId} phase {a.phase} at {a.transform.position}");
            foreach (var n in NimrodSigintMover.GetAllNimrods().Where(n => n != null && !n.IsParkedAtBase))
                CoopLog.Info($"[AUTOTEST] {who} Nimrod {n.ContactId} phase {n.phase} at {n.transform.position}");
            int Count(string h) => AsmaService.GetMessages().Count(m => m != null && string.Equals(m.header, h, StringComparison.OrdinalIgnoreCase));
            CoopLog.Info($"[AUTOTEST] {who} console lines: AWACS LOITER x{Count("AWACS LOITER")}, AWACS TASKED x{Count("AWACS TASKED")}, SIGINT TASKED x{Count("SIGINT TASKED")}");
        }

        // ------------------------------------------------------------ host

        private static void AddHostSupportSteps()
        {
            _steps.Add(new Step
            {
                Name = "host sees the client's AWACS", Timeout = 120f,
                Ready = () => ConsoleHas("AWACS LOITER") && AwacsMover.GetAllActive().Any(a => a != null && !a.IsParkedAtBase()),
                Run = () =>
                {
                    var a = AwacsMover.GetAllActive().First(x => x != null && !x.IsParkedAtBase());
                    Report(a.hasExplicitLoiter, $"host AWACS {a.ContactId} launched to a loiter point for the client (phase {a.phase}); AWACS LOITER on the host console");
                },
            });
            _steps.Add(new Step
            {
                Name = "host sees the AWACS track tasking", Timeout = 90f,
                Ready = () => ConsoleHas("AWACS TASKED") && AwacsMover.GetAllActive().Any(a => a != null && !string.IsNullOrEmpty(a.enemyContactId)),
                Run = () =>
                {
                    var a = AwacsMover.GetAllActive().First(x => x != null && !string.IsNullOrEmpty(x.enemyContactId));
                    Report(true, $"host AWACS {a.ContactId} tasked against {a.enemyContactId} for the client; AWACS TASKED on the host console");
                },
            });
            _steps.Add(new Step
            {
                Name = "host sees the client's Nimrod", Timeout = 90f,
                Ready = () => ConsoleHas("SIGINT TASKED") && NimrodSigintMover.GetAllNimrods().Any(n => n != null && !n.IsParkedAtBase),
                Run = () =>
                {
                    var n = NimrodSigintMover.GetAllNimrods().First(x => x != null && !x.IsParkedAtBase);
                    Report(true, $"host Nimrod {n.ContactId} launched for the client (phase {n.phase}); SIGINT TASKED on the host console");
                },
            });
            _steps.Add(new Step { Name = "host support state", Delay = 30f, Run = () => DumpSupport("host") });
            _steps.Add(new Step { Name = "host support state 2", Delay = 70f, Run = () => DumpSupport("host") });
        }
    }
}
