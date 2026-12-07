using System;
using AirDefender;
using AirDefender.Weather;
using AirDefenderCoop.Puppet;
using HarmonyLib;
using UnityEngine;

namespace AirDefenderCoop.Replication
{
    /// <summary>
    /// 0.9.0 weather (27172987). WeatherEngine is deterministic from its configuration (seed, month,
    /// surprises, authored block) and the shared clock, but every process starts with its own random
    /// seed. The world join carries it (SaveBlob.weatherJson); this keeps it in step afterwards (a
    /// scenario reconfiguring the day, ATIS letters, runways, radio colour states) through the game's
    /// own save format, and makes the client's radar use the host's weather settings, which decide
    /// whether a ground hit happens. Weather decisions themselves run in gated host code.
    /// </summary>
    [HarmonyPatch]
    internal static class WeatherMirror
    {
        private static string _lastConfig;

        public static string Capture() => WeatherEngine.CaptureSaveStateJson() ?? "";

        public static void Apply(string json)
        {
            if (string.IsNullOrEmpty(json) || WeatherEngine.Find() == null) return;
            var dto = JsonUtility.FromJson<WeatherEngine.SaveDto>(json);
            if (dto == null) return;
            string config = $"{dto.seed}|{dto.month}|{dto.surprises}|{dto.enabled}|{dto.authoredBlockJson}";
            if (config != _lastConfig)
            {
                // New day or new configuration: rebuild it exactly as a load would.
                _lastConfig = config;
                WeatherEngine.RestoreSaveStateJson(json);
                CoopLog.Info($"Weather applied from host (seed {dto.seed}, month {dto.month}, {dto.surprises})");
                return;
            }
            var w = WeatherEngine.Find();
            w.pendingLetters = dto.letters;
            w.pendingRunways = dto.runways;
            w.pendingRadio = dto.radio;
            w.ApplyPendingRunways();
            w.ApplyPendingRadio();
            w.ApplyPendingLetters(GameTimeline.IsAvailable() ? GameTimeline.GetCurrentTime() : DateTime.UtcNow);
        }

        public static void ClientWorldLoaded() => _lastConfig = null;

        [Serializable] private sealed class RadarWx { public bool propagation; public bool horizon; }

        // Per-profile settings; the static fields are written directly so the client's saved preference stays.
        public static string CaptureRadar() =>
            JsonUtility.ToJson(new RadarWx { propagation = RadarWeatherSettings.PropagationEnabled, horizon = RadarWeatherSettings.HorizonEnabled });

        public static void ApplyRadar(string json)
        {
            var r = JsonUtility.FromJson<RadarWx>(json);
            if (r == null) return;
            RadarWeatherSettings.PropagationEnabled = r.propagation;
            RadarWeatherSettings.HorizonEnabled = r.horizon;
        }

        // The host's MET colour lines and radio calls are forwarded (PresentationSync); a client
        // running its own would post them twice, on its own timing.
        [HarmonyPatch(typeof(WeatherEngine), nameof(WeatherEngine.PostColourLineIfDue))]
        [HarmonyPrefix]
        private static bool NoClientColourLine() => !ClientGate.PuppetActive;

        [HarmonyPatch(typeof(WeatherEngine), nameof(WeatherEngine.RaiseRadioCallIfDue))]
        [HarmonyPrefix]
        private static bool NoClientRadioCall() => !ClientGate.PuppetActive;

        // Track Repair popups/reports start from new tracks; the host forwards its TR voice and ASMA.
        [HarmonyPatch(typeof(TrPopupHost), nameof(TrPopupHost.NotifyTrackCreated))]
        [HarmonyPrefix]
        private static bool NoClientTrackRepair() => !ClientGate.PuppetActive;
    }
}
