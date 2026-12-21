using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TacticalMapMFD.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Feeds TGP/GPS designated SPI coordinates directly into Nuclear Option's vanilla
    /// HUDBombingState (CCRP) and HUDLaserGuidedState displays when no real Unit is locked,
    /// giving authentic vanilla HUD symbology and ballistic predictions with zero fake
    /// networked Units in Mirage multiplayer.
    /// </summary>
    internal static class SpiVanillaHudPatch
    {
        // HUDBombingState fields
        internal static readonly AccessTools.FieldRef<HUDBombingState, Image> BombAlignBar =
            AccessTools.FieldRefAccess<HUDBombingState, Image>("alignmentBar");
        internal static readonly AccessTools.FieldRef<HUDBombingState, TextMeshProUGUI> BombDropCountdown =
            AccessTools.FieldRefAccess<HUDBombingState, TextMeshProUGUI>("dropCountdown");
        internal static readonly AccessTools.FieldRef<HUDBombingState, TextMeshProUGUI> BombCcrpFallTime =
            AccessTools.FieldRefAccess<HUDBombingState, TextMeshProUGUI>("ccrpFallTime");
        internal static readonly AccessTools.FieldRef<HUDBombingState, Image> BombUpperMarker =
            AccessTools.FieldRefAccess<HUDBombingState, Image>("upperMarker");
        internal static readonly AccessTools.FieldRef<HUDBombingState, Image> BombLowerMarker =
            AccessTools.FieldRefAccess<HUDBombingState, Image>("lowerMarker");
        internal static readonly AccessTools.FieldRef<HUDBombingState, Image> BombCcrpCircle =
            AccessTools.FieldRefAccess<HUDBombingState, Image>("ccrpCircle");
        internal static readonly AccessTools.FieldRef<HUDBombingState, WeaponStation> BombStation =
            AccessTools.FieldRefAccess<HUDBombingState, WeaponStation>("weaponStation");

        // HUDLaserGuidedState fields
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, GlobalPosition> LaserKnownPos =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, GlobalPosition>("knownPos");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> LaserMaxRange =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("maxRange");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> LaserMaxRangeSmoothed =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("maxRangeSmoothed");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> LaserTargetDist =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("targetDist");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> LaserMinRange =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("minRange");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, float> LaserCurrentMaxArc =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, float>("currentMaxArc");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> LaserOuterCircle =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("outerCircle");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> LaserInnerCircle =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("innerCircle");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, Image> LaserNoShoot =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Image>("noShoot");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, TextMeshProUGUI> LaserMaxRangeText =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, TextMeshProUGUI>("maxRangeText");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, TextMeshProUGUI> LaserHint =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, TextMeshProUGUI>("hint");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, Missile> LaserPrefabMissile =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, Missile>("prefabMissile");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, WeaponStation> LaserStation =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, WeaponStation>("weaponStation");
        internal static readonly AccessTools.FieldRef<HUDLaserGuidedState, bool> LaserHidden =
            AccessTools.FieldRefAccess<HUDLaserGuidedState, bool>("hidden");

        internal static bool CanDriveSpiHud(Aircraft ac, List<Unit> targetList, WeaponStation ws)
        {
            if (ac == null || ws == null || ws.WeaponInfo == null || ws.Ammo <= 0) return false;
            if (targetList != null && targetList.Count > 0) return false;
            if (!TgpPanel.HasDesignatedSpi) return false;
            if (!MultiplayerGuard.CanUseTgpDesignation) return false;
            if (!MultiplayerGuard.IsAirToGroundWeapon(ws.WeaponInfo)) return false;
            return true;
        }
    }

    [HarmonyPatch(typeof(HUDBombingState), nameof(HUDBombingState.UpdateWeaponDisplay))]
    internal static class PatchHudBombingSpi
    {
        private static void Postfix(HUDBombingState __instance, Aircraft aircraft, List<Unit> targetList)
        {
            WeaponStation ws = SpiVanillaHudPatch.BombStation(__instance);
            if (!SpiVanillaHudPatch.CanDriveSpiHud(aircraft, targetList, ws)) return;

            var mainCamera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            if (mainCamera == null) return;

            Image alignBar = SpiVanillaHudPatch.BombAlignBar(__instance);
            TextMeshProUGUI dropCountdown = SpiVanillaHudPatch.BombDropCountdown(__instance);
            TextMeshProUGUI fallTime = SpiVanillaHudPatch.BombCcrpFallTime(__instance);
            Image upperMarker = SpiVanillaHudPatch.BombUpperMarker(__instance);
            Image lowerMarker = SpiVanillaHudPatch.BombLowerMarker(__instance);
            Image ccrpCircle = SpiVanillaHudPatch.BombCcrpCircle(__instance);
            if (alignBar == null || dropCountdown == null || fallTime == null || ccrpCircle == null) return;

            GlobalPosition spi = TgpPanel.DesignatedSpi + Vector3.up * ws.WeaponInfo.airburstHeight;
            Vector3 fwdFlat = aircraft.transform.forward;
            fwdFlat.y = 0f;
            Vector3 delta = spi - aircraft.GlobalPosition();
            Vector3 deltaFlat = delta;
            deltaFlat.y = 0f;

            float upDot = Vector3.Dot(aircraft.transform.forward, Vector3.up);
            bool validCcrp = upDot > -0.01f
                && Vector3.Dot(mainCamera.transform.forward, aircraft.transform.forward) > 0f
                && Vector3.Dot(fwdFlat, deltaFlat) > 0.5f
                && delta.y < 0f;

            if (!validCcrp) return;

            if (!alignBar.gameObject.activeSelf) alignBar.gameObject.SetActive(true);
            dropCountdown.enabled = true;
            fallTime.enabled = true;
            ccrpCircle.enabled = true;

            float initialHeight = -delta.y;
            float horizDist = deltaFlat.magnitude;
            float tof = Kinematics.FallTime(initialHeight, aircraft.rb.linearVelocity.y);
            float alignDot = Vector3.Dot(aircraft.rb.linearVelocity.normalized, deltaFlat.normalized);
            if (Mathf.Abs(alignDot) < 0.001f) alignDot = 0.001f;
            float timeToOverfly = horizDist / (alignDot * Mathf.Max(aircraft.rb.linearVelocity.magnitude, 1f));
            float dropTime = timeToOverfly - tof;

            dropCountdown.text = $"REL {dropTime:F1}";
            dropCountdown.enabled = dropTime < 100f && dropTime > -10f;
            dropCountdown.transform.eulerAngles = Vector3.zero;
            fallTime.text = $"ToF {tof:F1}";

            float barH = -delta.y + Vector3.Project(deltaFlat, aircraft.transform.forward).y;
            Vector3 pTop = mainCamera.WorldToScreenPoint(spi.ToLocalPosition() + Vector3.up * barH);
            pTop.z = 0f;
            alignBar.transform.position = pTop;
            Vector3 pLow = mainCamera.WorldToScreenPoint(spi.ToLocalPosition() + Vector3.up * barH * 0.9f);
            pLow.z = 0f;
            float zAngle = -Mathf.Atan2(pLow.x - pTop.x, pLow.y - pTop.y) * Mathf.Rad2Deg + 180f;
            alignBar.transform.eulerAngles = new Vector3(0f, 0f, zAngle);

            if (float.IsFinite(dropTime))
            {
                float clamped = Mathf.Clamp(dropTime, -10f, 10f);
                if (upperMarker != null) upperMarker.transform.localPosition = new Vector3(0f, clamped * 15f, 0f);
                if (lowerMarker != null) lowerMarker.transform.localPosition = new Vector3(0f, clamped * -15f, 0f);
                ccrpCircle.fillAmount = Mathf.Clamp01(1f - Mathf.Abs(clamped / 10f));
            }

            var colors = ThemeManager.Active.ColorTheme;
            Color c = Mathf.Abs(dropTime) < 2f ? colors.AllClear : (dropTime > 0f ? colors.Warning : colors.Alert);
            dropCountdown.gameObject.transform.localPosition = dropTime >= 0f ? Vector3.right * 30f : -Vector3.right * 30f;
            dropCountdown.color = c;
            ccrpCircle.color = c;
            fallTime.color = c;

            // Place vanilla targetDesignator onto SPI
            var td = SceneSingleton<CombatHUD>.i?.targetDesignator;
            if (td != null)
            {
                Vector3 tdPos = mainCamera.WorldToScreenPoint(spi.ToLocalPosition());
                if (tdPos.z > 0.1f)
                {
                    tdPos.z = 0f;
                    td.transform.position = tdPos;
                    td.enabled = !aircraft.gearDeployed;
                }
            }
        }
    }

    [HarmonyPatch(typeof(HUDLaserGuidedState), nameof(HUDLaserGuidedState.UpdateWeaponDisplay))]
    internal static class PatchHudLaserGuidedSpi
    {
        private static float _nextRangeCalc;

        private static void Postfix(HUDLaserGuidedState __instance, Aircraft aircraft, List<Unit> targetList)
        {
            WeaponStation ws = SpiVanillaHudPatch.LaserStation(__instance);
            if (!SpiVanillaHudPatch.CanDriveSpiHud(aircraft, targetList, ws)) return;

            GlobalPosition spi = TgpPanel.DesignatedSpi;
            SpiVanillaHudPatch.LaserKnownPos(__instance) = spi;

            float dist = FastMath.Distance(spi, aircraft.GlobalPosition());
            SpiVanillaHudPatch.LaserTargetDist(__instance) = dist;

            Missile prefab = SpiVanillaHudPatch.LaserPrefabMissile(__instance);
            if (prefab != null && Time.timeSinceLevelLoad >= _nextRangeCalc)
            {
                _nextRangeCalc = Time.timeSinceLevelLoad + 0.5f;
                float rng = prefab.CalcRange(aircraft.speed, aircraft.GlobalPosition().y, spi.y, dist, 0f, out _);
                SpiVanillaHudPatch.LaserMaxRange(__instance) = rng;
                SpiVanillaHudPatch.LaserMaxRangeSmoothed(__instance) = rng;
            }

            float maxRange = SpiVanillaHudPatch.LaserMaxRangeSmoothed(__instance);
            float minRange = SpiVanillaHudPatch.LaserMinRange(__instance);
            float maxArc = SpiVanillaHudPatch.LaserCurrentMaxArc(__instance);

            Image outer = SpiVanillaHudPatch.LaserOuterCircle(__instance);
            Image inner = SpiVanillaHudPatch.LaserInnerCircle(__instance);
            Image noShoot = SpiVanillaHudPatch.LaserNoShoot(__instance);
            TextMeshProUGUI maxRngTxt = SpiVanillaHudPatch.LaserMaxRangeText(__instance);
            TextMeshProUGUI hint = SpiVanillaHudPatch.LaserHint(__instance);

            if (outer == null || inner == null || hint == null || maxRngTxt == null) return;

            SpiVanillaHudPatch.LaserHidden(__instance) = false;
            outer.enabled = true;
            inner.enabled = true;
            hint.enabled = true;
            maxRngTxt.enabled = (dist > 1f && maxRange / dist < 2f);
            maxRngTxt.text = "MAX " + UnitConverter.DistanceReading(maxRange);
            inner.fillAmount = dist > 1f ? Mathf.Clamp01(maxRange / dist) : 0f;

            Vector3 toSpi = spi - aircraft.GlobalPosition();
            float angle = Vector3.Angle(aircraft.transform.forward, toSpi);
            bool lased = MultiplayerGuard.CanUseLaser && TgpPanel.IsLaserActive && TgpPanel.IsLaserInRange;
            bool ok = false;

            if (dist > maxRange) hint.text = "OUT OF RANGE";
            else if (angle > maxArc && maxArc > 0.1f) hint.text = "OUT OF ARC";
            else if (!lased) hint.text = MultiplayerGuard.CanUseLaser ? "NOT LASED" : "MP: NO LSR";
            else if (dist < minRange) hint.text = "TOO CLOSE";
            else { ok = true; hint.text = "SHOOT"; }

            var colors = ThemeManager.Active.ColorTheme;
            if (noShoot != null) noShoot.enabled = !ok;
            outer.color = ok ? Color.black : (Color.white * 0.5f);
            inner.color = ok ? colors.AllClear : (colors.AllClear * 0.5f + colors.Alert * 0.5f);

            var mainCamera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            var td = SceneSingleton<CombatHUD>.i?.targetDesignator;
            if (td != null && mainCamera != null)
            {
                Vector3 tdPos = mainCamera.WorldToScreenPoint(spi.ToLocalPosition());
                if (tdPos.z > 0.1f)
                {
                    tdPos.z = 0f;
                    td.transform.position = tdPos;
                    td.enabled = !aircraft.gearDeployed;
                }
            }
        }
    }
}
