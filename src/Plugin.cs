using System;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.Features;
using TacticalMapMFD.UI;

namespace TacticalMapMFD
{
    /// <summary>
    /// Tactical Map MFD — Advanced MFD-style tactical map, cartographic terrain visualization,
    /// dedicated base selection, ALT+drag region selection, independent landing guidance,
    /// and a versioned optional API for third-party Nuclear Option mods.
    /// </summary>
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.nuclearoption.tacticalmapmfd";
        public const string PluginName = "Tactical Map MFD";
        public const string PluginVersion = "1.2.1";

        internal static ManualLogSource Log;
        internal static Plugin Instance;
        internal static Settings Cfg;

        private Harmony _harmony;
        private float _nextUpdateErrLog;
        private float _nextLateUpdateErrLog;
        private float _nextOnGuiErrLog;

        private static void LogThrottledError(string scope, Exception ex, ref float nextAllowedTime)
        {
            float now = UnityEngine.Time.unscaledTime;
            if (now < nextAllowedTime) return;
            nextAllowedTime = now + 2.0f;
            Log?.LogError($"{scope} error: {ex.Message}");
        }

        private void Awake()
        {
            Log = Logger;
            Instance = this;
            Cfg = new Settings(Config);

            try
            {
                _harmony = new Harmony(PluginGuid);
                _harmony.PatchAll(typeof(Plugin).Assembly);
                Log.LogInfo($"{PluginName} v{PluginVersion} loaded (API v{TacticalMapApi.ApiVersion}).");
            }
            catch (Exception ex)
            {
                Log.LogError($"Failed to apply Harmony patches: {ex}");
            }
        }

        private void Update()
        {
            try
            {
                MapInputRouter.Update();
                MapNavInput.Update();
                RegionSelector.Update();
            }
            catch (Exception ex)
            {
                LogThrottledError("Update", ex, ref _nextUpdateErrLog);
            }
        }

        private void LateUpdate()
        {
            try
            {
                MfdMapShell.LateUpdate();
                WpnPanel.LateUpdate();
                TgpPanel.LateUpdate();
                NavPanel.LateUpdate();
            }
            catch (Exception ex)
            {
                LogThrottledError("LateUpdate", ex, ref _nextLateUpdateErrLog);
            }
        }

        private void OnGUI()
        {
            try
            {
                NavPanel.DrawOverlay();
                GpsPanel.DrawMapOverlay();
                SpiMarkerUnit.DrawMapOverlay();
                SpiMarkerUnit.DrawHudMarkers();
                TgpPanel.DrawOverlay();
                MapNavInput.DrawOverlay();
                RegionSelector.DrawOverlay();
                WpnPanel.DrawHudOverlay();
                TacticalMapApi.InvokeOverlayDraw();
                MfdTooltip.DrawOverlay();
            }
            catch (Exception ex)
            {
                LogThrottledError("OnGUI", ex, ref _nextOnGuiErrLog);
            }
        }

        private void OnDestroy()
        {
            try
            {
                MfdMapShell.Cleanup();
                TerrainPalette.RestoreOriginal();
                RegionSelector.Cleanup();
                MapNavInput.Cleanup();
                TgpPanel.Cleanup();
                SpiMarkerUnit.ClearAll();
                GpsPanel.Cleanup();
                NavPanel.Cleanup();
                FactionFactoryPatch.Cleanup();
                MfdTooltip.Cleanup();
                _harmony?.UnpatchSelf();
            }
            catch (Exception ex)
            {
                Log.LogError($"Cleanup error: {ex.Message}");
            }
        }
    }
}
