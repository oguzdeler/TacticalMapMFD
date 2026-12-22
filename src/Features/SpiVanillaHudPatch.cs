using System.Collections.Generic;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TacticalMapMFD.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Feeds TGP/GPS designated SPI coordinates directly into Nuclear Option's vanilla
    /// HUDBombingState (CCRP), HUDLaserGuidedState, HUDMissileState (glide bombs / A2G missiles),
    /// and HUDBoresightState (rockets / boresight A2G) displays when no real Unit is locked,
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

        // HUDMissileState fields (A2G missiles & glide bombs)
        internal static readonly AccessTools.FieldRef<HUDMissileState, bool> MslHidden =
            AccessTools.FieldRefAccess<HUDMissileState, bool>("hidden");
        internal static readonly AccessTools.FieldRef<HUDMissileState, bool> MslAllReq =
            AccessTools.FieldRefAccess<HUDMissileState, bool>("allRequirementsMet");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMinTargetDist =
            AccessTools.FieldRefAccess<HUDMissileState, float>("minTargetDist");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMaxTargetDist =
            AccessTools.FieldRefAccess<HUDMissileState, float>("maxTargetDist");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMinRange =
            AccessTools.FieldRefAccess<HUDMissileState, float>("minRange");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMaxRange =
            AccessTools.FieldRefAccess<HUDMissileState, float>("maxRange");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslNoEscapeRange =
            AccessTools.FieldRefAccess<HUDMissileState, float>("noEscapeRange");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMaxTargetAngle =
            AccessTools.FieldRefAccess<HUDMissileState, float>("maxTargetAngle");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMinAlignment =
            AccessTools.FieldRefAccess<HUDMissileState, float>("minAlignment");
        internal static readonly AccessTools.FieldRef<HUDMissileState, float> MslMinPlatformSpeed =
            AccessTools.FieldRefAccess<HUDMissileState, float>("minPlatformSpeed");
        internal static readonly AccessTools.FieldRef<HUDMissileState, GlobalPosition> MslKnownPos =
            AccessTools.FieldRefAccess<HUDMissileState, GlobalPosition>("knownPos");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image> MslNoShoot =
            AccessTools.FieldRefAccess<HUDMissileState, Image>("noShoot");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image> MslNoEscapeMark =
            AccessTools.FieldRefAccess<HUDMissileState, Image>("noEscapeMark");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image> MslMaxDistImg =
            AccessTools.FieldRefAccess<HUDMissileState, Image>("maxDistImage");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image> MslMinDistImg =
            AccessTools.FieldRefAccess<HUDMissileState, Image>("minDistImage");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image> MslDistSpanImg =
            AccessTools.FieldRefAccess<HUDMissileState, Image>("distSpanImage");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Image[]> MslLadderImgs =
            AccessTools.FieldRefAccess<HUDMissileState, Image[]>("ladderImages");
        internal static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> MslMaxRangeText =
            AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("maxRangeText");
        internal static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> MslMinRangeText =
            AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("minRangeText");
        internal static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> MslNezRangeText =
            AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("noEscapeRangeText");
        internal static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> MslTargetText =
            AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("targetText");
        internal static readonly AccessTools.FieldRef<HUDMissileState, TextMeshProUGUI> MslHint =
            AccessTools.FieldRefAccess<HUDMissileState, TextMeshProUGUI>("hint");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslRMaxTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("rMaxTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslRMinTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("rMinTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslRNeTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("rNETransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslMaxDistTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("maxTargetDistTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslMinDistTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("minTargetDistTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslDistSpanTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("targetDistSpan");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslAvgDistTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("avgDistTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Transform> MslOutRangeTf =
            AccessTools.FieldRefAccess<HUDMissileState, Transform>("outRangeTransform");
        internal static readonly AccessTools.FieldRef<HUDMissileState, WeaponStation> MslStation =
            AccessTools.FieldRefAccess<HUDMissileState, WeaponStation>("weaponStation");
        internal static readonly AccessTools.FieldRef<HUDMissileState, Missile> MslPrefabMissile =
            AccessTools.FieldRefAccess<HUDMissileState, Missile>("prefabMissile");

        // HUDBoresightState fields (rockets / boresight A2G)
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Image> BsProjectedPos =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("projectedPosition");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Image> BsTargetPos =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("targetPosition");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Image> BsBoresight =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("boresight");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Image> BsLine =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("line");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, TextMeshProUGUI> BsHint =
            AccessTools.FieldRefAccess<HUDBoresightState, TextMeshProUGUI>("hint");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Vector3> BsGunDirRel =
            AccessTools.FieldRefAccess<HUDBoresightState, Vector3>("gunDirectionRelative");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, Image> BsTargetDesignator =
            AccessTools.FieldRefAccess<HUDBoresightState, Image>("targetDesignator");
        internal static readonly AccessTools.FieldRef<HUDBoresightState, WeaponStation> BsStation =
            AccessTools.FieldRefAccess<HUDBoresightState, WeaponStation>("weaponStation");

        internal static bool CanDriveSpiHud(Aircraft ac, List<Unit> targetList, WeaponStation ws)
        {
            if (ac == null || ws == null || ws.WeaponInfo == null || ws.Ammo <= 0) return false;
            if (targetList != null && targetList.Count > 0) return false;
            if (!TgpPanel.HasDesignatedSpi) return false;
            if (!MultiplayerGuard.CanUseTgpDesignation) return false;
            if (!MultiplayerGuard.IsAirToGroundWeapon(ws.WeaponInfo)) return false;
            return true;
        }

        internal static void PlaceTargetDesignator(Aircraft aircraft, GlobalPosition spi, Camera mainCamera)
        {
            var td = SceneSingleton<CombatHUD>.i?.targetDesignator;
            if (td == null || mainCamera == null) return;
            Vector3 tdPos = mainCamera.WorldToScreenPoint(spi.ToLocalPosition());
            if (tdPos.z > 0.1f)
            {
                tdPos.z = 0f;
                td.transform.position = tdPos;
                td.enabled = !aircraft.gearDeployed;
            }
        }

        internal static void ResetTargetDesignator()
        {
            var hud = SceneSingleton<CombatHUD>.i;
            if (hud != null && hud.targetDesignator != null)
            {
                hud.targetDesignator.transform.localPosition = Vector3.zero;
                if (hud.aircraft == null || hud.aircraft.weaponManager == null || hud.aircraft.weaponManager.GetTargetList().Count == 0)
                    hud.targetDesignator.enabled = false;
            }

            var phys = SceneSingleton<PhysicalHMDCenter>.i;
            if (phys != null && phys.TargetDesignator != null)
            {
                phys.TargetDesignator.transform.localPosition = Vector3.zero;
            }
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

            SpiVanillaHudPatch.PlaceTargetDesignator(aircraft, spi, mainCamera);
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
            SpiVanillaHudPatch.PlaceTargetDesignator(aircraft, spi, mainCamera);
        }
    }

    /// <summary>
    /// Drives Nuclear Option's vanilla HUDMissileState range ladder, MAX/MIN/NEZ distances,
    /// SHOOT/OUT OF RANGE/OUT OF ARC hints, and targetDesignator for glide bombs and A2G missiles.
    /// </summary>
    [HarmonyPatch(typeof(HUDMissileState), nameof(HUDMissileState.UpdateWeaponDisplay))]
    internal static class PatchHudMissileSpi
    {
        private static float _nextRangeCalc;

        private static void Postfix(HUDMissileState __instance, Aircraft aircraft, List<Unit> targetList)
        {
            WeaponStation ws = SpiVanillaHudPatch.MslStation(__instance);
            if (!SpiVanillaHudPatch.CanDriveSpiHud(aircraft, targetList, ws)) return;

            GlobalPosition spi = TgpPanel.DesignatedSpi;
            GlobalPosition acPos = aircraft.GlobalPosition();
            float dist = FastMath.Distance(spi, acPos);

            SpiVanillaHudPatch.MslKnownPos(__instance) = spi;
            SpiVanillaHudPatch.MslMaxTargetDist(__instance) = dist;
            SpiVanillaHudPatch.MslMinTargetDist(__instance) = dist;

            float angle = Vector3.Angle(spi - acPos, aircraft.transform.forward);
            SpiVanillaHudPatch.MslMaxTargetAngle(__instance) = angle;

            Missile prefab = SpiVanillaHudPatch.MslPrefabMissile(__instance);
            if (prefab != null && Time.timeSinceLevelLoad >= _nextRangeCalc)
            {
                _nextRangeCalc = Time.timeSinceLevelLoad + 0.5f;
                float rng = prefab.CalcRange(aircraft.speed, acPos.y, spi.y, dist, 0f, out float nez);
                if (float.IsFinite(rng) && rng > 10f)
                {
                    SpiVanillaHudPatch.MslMaxRange(__instance) = rng;
                    SpiVanillaHudPatch.MslNoEscapeRange(__instance) = (float.IsFinite(nez) && nez > 0f) ? nez : rng;
                }
                else
                {
                    float fallback = Mathf.Max(ws.WeaponInfo.targetRequirements.maxRange, 100f);
                    SpiVanillaHudPatch.MslMaxRange(__instance) = fallback;
                    SpiVanillaHudPatch.MslNoEscapeRange(__instance) = fallback;
                }
            }

            float rawMax = SpiVanillaHudPatch.MslMaxRange(__instance);
            float maxRange = (float.IsFinite(rawMax) && rawMax > 10f) ? rawMax : Mathf.Max(ws.WeaponInfo.targetRequirements.maxRange, 100f);
            float minRange = SpiVanillaHudPatch.MslMinRange(__instance);
            float nezRange = SpiVanillaHudPatch.MslNoEscapeRange(__instance);
            float rangeSpan = Mathf.Max(maxRange - minRange, 1f);
            float minAlignment = SpiVanillaHudPatch.MslMinAlignment(__instance);
            float minSpeed = SpiVanillaHudPatch.MslMinPlatformSpeed(__instance);

            // Show vanilla ladder & text elements
            SpiVanillaHudPatch.MslHidden(__instance) = false;
            var maxRangeText = SpiVanillaHudPatch.MslMaxRangeText(__instance);
            var minRangeText = SpiVanillaHudPatch.MslMinRangeText(__instance);
            var nezRangeText = SpiVanillaHudPatch.MslNezRangeText(__instance);
            var targetText = SpiVanillaHudPatch.MslTargetText(__instance);
            var hint = SpiVanillaHudPatch.MslHint(__instance);
            var noShoot = SpiVanillaHudPatch.MslNoShoot(__instance);
            var noEscapeMark = SpiVanillaHudPatch.MslNoEscapeMark(__instance);
            var maxDistImg = SpiVanillaHudPatch.MslMaxDistImg(__instance);
            var minDistImg = SpiVanillaHudPatch.MslMinDistImg(__instance);
            var distSpanImg = SpiVanillaHudPatch.MslDistSpanImg(__instance);
            var ladderImgs = SpiVanillaHudPatch.MslLadderImgs(__instance);

            if (maxRangeText != null) maxRangeText.enabled = true;
            if (minRangeText != null) minRangeText.enabled = true;
            if (targetText != null) targetText.enabled = true;
            if (maxDistImg != null) maxDistImg.enabled = true;
            if (minDistImg != null) minDistImg.enabled = true;
            if (distSpanImg != null) distSpanImg.enabled = true;
            if (ladderImgs != null)
            {
                for (int i = 0; i < ladderImgs.Length; i++)
                {
                    if (ladderImgs[i] != null) ladderImgs[i].enabled = true;
                }
            }

            // Update range ladder transforms
            var rMin = SpiVanillaHudPatch.MslRMinTf(__instance);
            var rMax = SpiVanillaHudPatch.MslRMaxTf(__instance);
            var rNe = SpiVanillaHudPatch.MslRNeTf(__instance);
            var maxTf = SpiVanillaHudPatch.MslMaxDistTf(__instance);
            var minTf = SpiVanillaHudPatch.MslMinDistTf(__instance);
            var spanTf = SpiVanillaHudPatch.MslDistSpanTf(__instance);
            var avgTf = SpiVanillaHudPatch.MslAvgDistTf(__instance);
            var outTf = SpiVanillaHudPatch.MslOutRangeTf(__instance);

            if (rMin != null && rMax != null && maxTf != null && minTf != null && outTf != null)
            {
                if (rNe != null)
                    rNe.position = Vector3.Lerp(rMin.position, rMax.position, Mathf.Max((nezRange - minRange) / rangeSpan, 0.1f));

                Vector3 distPos = dist < maxRange
                    ? Vector3.Lerp(rMin.position, rMax.position, (dist - minRange) / rangeSpan)
                    : Vector3.Lerp(rMax.position, outTf.position, (dist - maxRange) / maxRange);

                maxTf.position = distPos;
                minTf.position = distPos;
                if (spanTf != null)
                {
                    float scaleFactor = 1080f / Mathf.Max(Screen.height, 1);
                    spanTf.localScale = new Vector3(spanTf.localScale.x, scaleFactor * (maxTf.position.y - minTf.position.y), 1f);
                }
                if (avgTf != null)
                    avgTf.position = distPos;
            }

            // Update texts
            if (maxRangeText != null) maxRangeText.text = "MAX \n" + UnitConverter.DistanceReading(maxRange);
            if (minRangeText != null) minRangeText.text = "MIN \n" + UnitConverter.DistanceReading(minRange);
            if (targetText != null) targetText.text = UnitConverter.DistanceReading(dist);

            bool showNez = nezRange < maxRange * 0.9f;
            if (noEscapeMark != null) noEscapeMark.enabled = showNez;
            if (nezRangeText != null)
            {
                nezRangeText.enabled = showNez;
                if (showNez) nezRangeText.text = "NEZ \n" + UnitConverter.DistanceReading(nezRange);
            }

            bool ok = false;
            if (hint != null)
            {
                hint.enabled = true;
                if (dist > maxRange) hint.text = "OUT OF RANGE";
                else if (dist < minRange) hint.text = "TOO CLOSE";
                else if (angle > minAlignment && minAlignment > 0.1f) hint.text = "OUT OF ARC";
                else if (aircraft.speed < minSpeed) hint.text = "TOO SLOW";
                else { ok = true; hint.text = "SHOOT"; }
            }

            SpiVanillaHudPatch.MslAllReq(__instance) = ok;
            if (noShoot != null) noShoot.enabled = !ok;

            var mainCamera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            SpiVanillaHudPatch.PlaceTargetDesignator(aircraft, spi, mainCamera);
        }
    }

    /// <summary>
    /// Drives Nuclear Option's vanilla HUDBoresightState for unguided A2G rockets when no real Unit
    /// is locked: computes ballistic lead pipper to SPI, shows OUT OF RANGE / SHOOT + MAX range,
    /// places targetDesignator, and renders a matching vanilla-style radial circle-of-arc ring.
    /// </summary>
    [HarmonyPatch(typeof(HUDBoresightState), nameof(HUDBoresightState.UpdateWeaponDisplay))]
    internal static class PatchHudBoresightSpi
    {
        private static Sprite _ringSprite;
        private static Image _outerArc;
        private static Image _innerArc;
        private static TextMeshProUGUI _maxRangeLabel;
        private static HUDBoresightState _ownerState;

        private static void EnsureRocketArcOverlay(HUDBoresightState state, Image refImage)
        {
            if (_ownerState == state && _outerArc != null && _innerArc != null && _maxRangeLabel != null)
                return;

            _ownerState = state;

            if (_ringSprite == null)
                _ringSprite = CreateRingSprite(128, 10);

            var parent = state.transform;

            var outerGo = new GameObject("TacticalMapMFD_RocketOuterArc", typeof(RectTransform), typeof(Image));
            outerGo.layer = state.gameObject.layer;
            outerGo.transform.SetParent(parent, false);
            _outerArc = outerGo.GetComponent<Image>();
            _outerArc.sprite = _ringSprite;
            _outerArc.type = Image.Type.Simple;
            _outerArc.raycastTarget = false;
            var ort = (RectTransform)outerGo.transform;
            ort.sizeDelta = new Vector2(84f, 84f);

            var innerGo = new GameObject("TacticalMapMFD_RocketInnerArc", typeof(RectTransform), typeof(Image));
            innerGo.layer = state.gameObject.layer;
            innerGo.transform.SetParent(parent, false);
            _innerArc = innerGo.GetComponent<Image>();
            _innerArc.sprite = _ringSprite;
            _innerArc.type = Image.Type.Filled;
            _innerArc.fillMethod = Image.FillMethod.Radial360;
            _innerArc.fillOrigin = (int)Image.Origin360.Top;
            _innerArc.fillClockwise = true;
            _innerArc.raycastTarget = false;
            var irt = (RectTransform)innerGo.transform;
            irt.sizeDelta = new Vector2(76f, 76f);

            var txtGo = new GameObject("TacticalMapMFD_RocketMaxRange", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.layer = state.gameObject.layer;
            txtGo.transform.SetParent(parent, false);
            _maxRangeLabel = txtGo.GetComponent<TextMeshProUGUI>();
            var hintRef = SpiVanillaHudPatch.BsHint(state);
            if (hintRef != null)
            {
                _maxRangeLabel.font = hintRef.font;
                _maxRangeLabel.fontSize = Mathf.Max(11f, hintRef.fontSize * 0.8f);
            }
            else
            {
                _maxRangeLabel.fontSize = 13f;
            }
            _maxRangeLabel.alignment = TextAlignmentOptions.Center;
            _maxRangeLabel.raycastTarget = false;
            var trt = (RectTransform)txtGo.transform;
            trt.sizeDelta = new Vector2(180f, 24f);
        }

        private static void HideArcOverlay()
        {
            if (_outerArc != null) _outerArc.enabled = false;
            if (_innerArc != null) _innerArc.enabled = false;
            if (_maxRangeLabel != null) _maxRangeLabel.enabled = false;
        }

        private static Sprite CreateRingSprite(int size, int thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            float rOuter = size * 0.5f - 1f;
            float rInner = rOuter - thickness;
            Vector2 center = new Vector2(size * 0.5f - 0.5f, size * 0.5f - 0.5f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), center);
                    float a = 0f;
                    if (d <= rOuter && d >= rInner)
                    {
                        float edgeOut = Mathf.Clamp01(rOuter - d);
                        float edgeIn = Mathf.Clamp01(d - rInner);
                        a = Mathf.Min(edgeOut, edgeIn);
                    }
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        private static void Postfix(HUDBoresightState __instance, Aircraft aircraft, List<Unit> targetList)
        {
            WeaponStation ws = SpiVanillaHudPatch.BsStation(__instance);
            if (!SpiVanillaHudPatch.CanDriveSpiHud(aircraft, targetList, ws))
            {
                HideArcOverlay();
                return;
            }

            var mainCamera = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            if (mainCamera == null) return;

            Image projectedPos = SpiVanillaHudPatch.BsProjectedPos(__instance);
            Image targetPos = SpiVanillaHudPatch.BsTargetPos(__instance);
            Image boresight = SpiVanillaHudPatch.BsBoresight(__instance);
            Image line = SpiVanillaHudPatch.BsLine(__instance);
            TextMeshProUGUI hint = SpiVanillaHudPatch.BsHint(__instance);
            Image td = SpiVanillaHudPatch.BsTargetDesignator(__instance);

            if (boresight == null || projectedPos == null || targetPos == null || line == null || hint == null)
                return;

            GlobalPosition spi = TgpPanel.DesignatedSpi;
            GlobalPosition acPos = aircraft.GlobalPosition();
            Vector3 toSpi = spi - acPos;
            float dist = toSpi.magnitude;
            float maxRange = Mathf.Max(ws.WeaponInfo.targetRequirements.maxRange, 100f);

            // Place target designator on SPI
            SpiVanillaHudPatch.PlaceTargetDesignator(aircraft, spi, mainCamera);

            Vector3 spiLocal = spi.ToLocalPosition();
            Vector3 spiScreen = mainCamera.WorldToScreenPoint(spiLocal);
            bool inFront = spiScreen.z > 0.1f;

            // Simple ballistic lead accounting for rocket speed & gravity drop
            float rocketSpeed = Mathf.Max(ws.WeaponInfo.muzzleVelocity, 200f) + Mathf.Max(aircraft.speed, 0f);
            float tof = dist / rocketSpeed;
            float grav = 9.81f * ws.WeaponInfo.gravMult;
            Vector3 aimLocal = spiLocal + Vector3.up * (0.5f * grav * tof * tof);
            Vector3 aimScreen = mainCamera.WorldToScreenPoint(aimLocal);

            var colors = ThemeManager.Active.ColorTheme;

            if (!inFront || aimScreen.z <= 0.1f || aircraft.gearDeployed)
            {
                HideArcOverlay();
                return;
            }

            spiScreen.z = 0f;
            aimScreen.z = 0f;
            targetPos.transform.position = spiScreen;

            Vector3 lagScreen = boresight.transform.position - aimScreen + spiScreen;
            lagScreen.z = 0f;
            projectedPos.transform.position = PlayerSettings.lagPip ? lagScreen : aimScreen;
            projectedPos.enabled = true;

            Vector3 fromLocal = PlayerSettings.lagPip ? Vector3.zero : targetPos.transform.localPosition;
            Vector3 toLocal = projectedPos.transform.localPosition;
            line.transform.localPosition = (fromLocal + toLocal) * 0.5f;
            Vector3 dir = fromLocal - toLocal;
            line.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg);
            float len = dir.magnitude;
            if (len > 14f)
            {
                line.enabled = true;
                line.transform.localScale = new Vector3(len - 14f, 1f, 1f);
            }
            else
            {
                line.enabled = false;
            }

            bool aligned = FastMath.InRange(projectedPos.transform.position, boresight.transform.position, 24f);
            bool inRange = dist <= maxRange;
            bool shootReady = inRange && dist <= maxRange * 0.85f && aligned;

            boresight.color = aligned ? colors.AllClear : colors.Warning;

            if (!inRange)
            {
                hint.enabled = true;
                hint.text = "OUT OF RANGE";
            }
            else if (shootReady)
            {
                hint.enabled = true;
                hint.text = "SHOOT";
            }
            else
            {
                hint.enabled = false;
                hint.text = "";
            }

            // Circle-of-arc range ring around the designated SPI
            EnsureRocketArcOverlay(__instance, boresight);
            _outerArc.enabled = true;
            _innerArc.enabled = true;
            _maxRangeLabel.enabled = true;

            _outerArc.transform.position = spiScreen;
            _innerArc.transform.position = spiScreen;
            _maxRangeLabel.transform.position = spiScreen + Vector3.down * 54f;

            _innerArc.fillAmount = dist > 1f ? Mathf.Clamp01(maxRange / dist) : 1f;
            _outerArc.color = shootReady ? Color.black : (Color.white * 0.45f);
            _innerArc.color = shootReady ? colors.AllClear : (inRange ? colors.Warning : colors.Alert);
            _maxRangeLabel.color = _innerArc.color;
            _maxRangeLabel.text = "MAX " + UnitConverter.DistanceReading(maxRange);

            if (td != null)
            {
                td.color = colors.AllClear.WithAlpha(Mathf.Clamp01(Vector3.Distance(td.transform.position, boresight.transform.position) * 0.05f - 0.1f));
            }
        }
    }

    /// <summary>
    /// Cockpit 3D HUD counterpart of PatchHudMissileSpi: drives Nuclear Option's vanilla
    /// PhysicalHUDMissileState range ladder, MAX/MIN/NEZ/TGT readouts, and SHOOT hints for
    /// glide bombs and A2G missiles when no real Unit is locked.
    /// </summary>
    [HarmonyPatch(typeof(PhysicalHUDMissileState), nameof(PhysicalHUDMissileState.UpdateWeaponDisplay))]
    internal static class PatchPhysicalHudMissileSpi
    {
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, bool> HiddenRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, bool>("hidden");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, bool> AllReqRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, bool>("allRequirementsMet");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MinTargetDistRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("minTargetDist");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MaxTargetDistRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("maxTargetDist");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MinRangeRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("minRange");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MaxRangeRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("maxRange");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> NezRangeRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("noEscapeRange");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MaxTargetAngleRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("maxTargetAngle");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MinAlignmentRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("minAlignment");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, float> MinSpeedRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, float>("minPlatformSpeed");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, GlobalPosition> KnownPosRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, GlobalPosition>("knownPos");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer> NoShootRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer>("noShoot");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer> NezMarkRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer>("noEscapeMark");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer> MaxDistImgRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer>("maxDistImage");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer> MinDistImgRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer>("minDistImage");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer> DistSpanImgRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer>("distSpanImage");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, MeshRenderer[]> LadderImgsRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, MeshRenderer[]>("ladderImages");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, TextMeshPro> MaxRangeTxtRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, TextMeshPro>("maxRangeText");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, TextMeshPro> MinRangeTxtRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, TextMeshPro>("minRangeText");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, TextMeshPro> NezRangeTxtRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, TextMeshPro>("noEscapeRangeText");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, TextMeshPro> TargetTxtRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, TextMeshPro>("targetText");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, TextMeshPro> HintRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, TextMeshPro>("hint");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> RMaxRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("rMaxTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> RMinRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("rMinTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> RNeRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("rNETransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> MaxDistTfRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("maxTargetDistTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> MinDistTfRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("minTargetDistTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> SpanTfRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("targetDistSpanTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> AvgDistTfRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("avgDistTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Transform> OutRangeTfRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Transform>("outRangeTransform");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, WeaponStation> StationRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, WeaponStation>("weaponStation");
        private static readonly AccessTools.FieldRef<PhysicalHUDMissileState, Missile> PrefabMissileRef =
            AccessTools.FieldRefAccess<PhysicalHUDMissileState, Missile>("prefabMissile");

        private static float _nextRangeCalc;

        private static Vector3 LadderLocalPos(float dist, float minRange, float maxRange, float span, Vector3 rMin, Vector3 rMax, Vector3 outRng)
        {
            if (dist < maxRange)
                return Vector3.Lerp(rMin, rMax, Mathf.Clamp01((dist - minRange) / span));
            return Vector3.Lerp(rMax, outRng, Mathf.Clamp01((dist - maxRange) / Mathf.Max(1f, maxRange)));
        }

        private static void Postfix(PhysicalHUDMissileState __instance, Aircraft aircraft, List<Unit> targetList)
        {
            WeaponStation ws = StationRef(__instance);
            if (!SpiVanillaHudPatch.CanDriveSpiHud(aircraft, targetList, ws)) return;

            GlobalPosition spi = TgpPanel.DesignatedSpi;
            GlobalPosition acPos = aircraft.GlobalPosition();
            float dist = FastMath.Distance(spi, acPos);

            KnownPosRef(__instance) = spi;
            MaxTargetDistRef(__instance) = dist;
            MinTargetDistRef(__instance) = dist;

            float angle = Vector3.Angle(spi - acPos, aircraft.transform.forward);
            MaxTargetAngleRef(__instance) = angle;

            Missile prefab = PrefabMissileRef(__instance);
            if (prefab != null && Time.timeSinceLevelLoad >= _nextRangeCalc)
            {
                _nextRangeCalc = Time.timeSinceLevelLoad + 0.5f;
                float rng = prefab.CalcRange(aircraft.speed, acPos.y, spi.y, dist, 0f, out float nez);
                if (float.IsFinite(rng) && rng > 10f)
                {
                    MaxRangeRef(__instance) = rng;
                    NezRangeRef(__instance) = (float.IsFinite(nez) && nez > 0f) ? nez : rng;
                }
                else
                {
                    float fallback = Mathf.Max(ws.WeaponInfo.targetRequirements.maxRange, 100f);
                    MaxRangeRef(__instance) = fallback;
                    NezRangeRef(__instance) = fallback;
                }
            }

            float rawMax = MaxRangeRef(__instance);
            float maxRange = (float.IsFinite(rawMax) && rawMax > 10f) ? rawMax : Mathf.Max(ws.WeaponInfo.targetRequirements.maxRange, 100f);
            float minRange = MinRangeRef(__instance);
            float nezRange = NezRangeRef(__instance);
            float span = Mathf.Max(1f, maxRange - minRange);
            float minAlignment = MinAlignmentRef(__instance);
            float minSpeed = MinSpeedRef(__instance);

            HiddenRef(__instance) = false;
            var maxRangeTxt = MaxRangeTxtRef(__instance);
            var minRangeTxt = MinRangeTxtRef(__instance);
            var nezRangeTxt = NezRangeTxtRef(__instance);
            var targetTxt = TargetTxtRef(__instance);
            var hint = HintRef(__instance);
            var noShoot = NoShootRef(__instance);
            var nezMark = NezMarkRef(__instance);
            var maxDistImg = MaxDistImgRef(__instance);
            var minDistImg = MinDistImgRef(__instance);
            var distSpanImg = DistSpanImgRef(__instance);
            var ladderImgs = LadderImgsRef(__instance);

            if (maxRangeTxt != null) maxRangeTxt.enabled = true;
            if (minRangeTxt != null) minRangeTxt.enabled = true;
            if (targetTxt != null) targetTxt.enabled = true;
            if (maxDistImg != null) maxDistImg.enabled = true;
            if (minDistImg != null) minDistImg.enabled = true;
            if (distSpanImg != null) distSpanImg.enabled = true;
            if (ladderImgs != null)
            {
                for (int i = 0; i < ladderImgs.Length; i++)
                {
                    if (ladderImgs[i] != null) ladderImgs[i].enabled = true;
                }
            }

            var rMin = RMinRef(__instance);
            var rMax = RMaxRef(__instance);
            var rNe = RNeRef(__instance);
            var maxTf = MaxDistTfRef(__instance);
            var minTf = MinDistTfRef(__instance);
            var spanTf = SpanTfRef(__instance);
            var avgTf = AvgDistTfRef(__instance);
            var outTf = OutRangeTfRef(__instance);

            if (rMin != null && rMax != null && maxTf != null && minTf != null && outTf != null)
            {
                if (rNe != null)
                    rNe.localPosition = Vector3.Lerp(rMin.localPosition, rMax.localPosition, Mathf.Clamp((nezRange - minRange) / span, 0.1f, 1f));

                Vector3 distPos = LadderLocalPos(dist, minRange, maxRange, span, rMin.localPosition, rMax.localPosition, outTf.localPosition);
                maxTf.localPosition = distPos;
                minTf.localPosition = distPos;
                if (spanTf != null)
                {
                    spanTf.localPosition = new Vector3(spanTf.localPosition.x, distPos.y, spanTf.localPosition.z);
                    spanTf.localScale = new Vector3(spanTf.localScale.x, 0.2f, 1f);
                }
                if (avgTf != null) avgTf.localPosition = distPos;
            }

            if (maxRangeTxt != null) maxRangeTxt.text = "MAX\n" + UnitConverter.DistanceReading(maxRange);
            if (minRangeTxt != null) minRangeTxt.text = "MIN\n" + UnitConverter.DistanceReading(minRange);
            if (targetTxt != null) targetTxt.text = "TGT\n" + UnitConverter.DistanceReading(dist);

            bool showNez = nezRange < maxRange * 0.9f;
            if (nezMark != null) nezMark.enabled = showNez;
            if (nezRangeTxt != null)
            {
                nezRangeTxt.enabled = showNez;
                if (showNez) nezRangeTxt.text = "NEZ\n" + UnitConverter.DistanceReading(nezRange);
            }

            bool ok = false;
            if (hint != null)
            {
                string txt;
                if (dist > maxRange) txt = "OUT OF RANGE";
                else if (dist < minRange) txt = "TOO CLOSE";
                else if (angle > minAlignment && minAlignment > 0.1f) txt = "OUT OF ARC";
                else if (aircraft.speed < minSpeed) txt = "TOO SLOW";
                else { ok = true; txt = "SHOOT"; }
                if (hint.text != txt) hint.text = txt;
                hint.enabled = true;
            }

            AllReqRef(__instance) = ok;
            if (noShoot != null) noShoot.enabled = !ok;
        }
    }
}
