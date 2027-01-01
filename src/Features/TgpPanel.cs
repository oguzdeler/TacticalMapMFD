using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.UIStyleSystem;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    public enum TgpTrackMode
    {
        Area,
        Point,
        MovingTrack
    }

    public enum TgpSensorMode
    {
        EO,
        IR
    }

    /// <summary>
    /// Invisible UGUI raycast blocker placed over the map rect while TGP is active so
    /// neither DynamicMap nor external mods receive RMB/LMB pointer events meant for TGP.
    /// </summary>
    internal sealed class TgpInputShield : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler
    {
        public void OnPointerDown(PointerEventData eventData) { eventData?.Use(); }
        public void OnPointerUp(PointerEventData eventData) { eventData?.Use(); }
        public void OnPointerClick(PointerEventData eventData) { eventData?.Use(); }
    }

    /// <summary>
    /// Targeting Pod (TGP) MFD panel. When active, renders a dedicated targeting camera
    /// into the tactical map viewport using the game's native TargetCam IR/COLOR look and
    /// TargetScreenUI HUD style, enforces aircraft LaserDesignator range, and blocks map input.
    /// </summary>
    internal static class TgpPanel
    {
        private static readonly float[] ZoomLevels = { 1f, 2f, 4f, 8f, 16f };
        private static readonly float[] ZoomFovs = { 45f, 22.5f, 11.2f, 5.6f, 2.8f };
        private static readonly FieldInfo LaserRangeField = AccessTools.Field(typeof(LaserDesignator), "range");
        private static readonly MethodInfo TargetCamSwitchIrMethod = AccessTools.Method(typeof(TargetCam), "SwitchIRState", new[] { typeof(bool) });

        private static bool _active;
        private static TgpTrackMode _trackMode = TgpTrackMode.Area;
        private static TgpSensorMode _sensorMode = TgpSensorMode.EO;
        private static int _zoomIndex = 1;
        private static bool _laserOn;

        // Gimbal orientation (pitch/yaw in world degrees) and lock targets
        private static float _yawDeg;
        private static float _pitchDeg = 18f; // Unity X euler: positive = looking down, negative = looking up
        private static bool _hasPointLock;
        private static GlobalPosition _lockedPoint;
        private static Unit _trackedUnit;

        // Designated SPI (works even for non-unit ground/GPS locations)
        private static bool _hasDesignatedSpi;
        private static GlobalPosition _designatedSpi;
        private static string _designatedSpiLabel = "SPI";
        private static readonly Vector3[] _mapCorners = new Vector3[4];
        private static float _laserRangeMeters;
        private static float _aircraftLaserRange;
        private static bool _hasLaserPod;
        private static bool _isMasked;
        private static bool _rmbDragging;
        private static Vector2 _lastMousePos;

        // HOTAS / key TGP lock short-press (POINT <-> AREA) vs hold (BORESIGHT) state
        private const float TgpLockHoldThreshold = 0.55f;
        private static bool _tgpLockHeld;
        private static float _tgpLockHoldTime;
        private static bool _tgpLockHoldTriggered;
        private static float _nextHotasZoomTime;
        private const float HotasZoomRepeatDelay = 0.18f;

        // Camera, Volume & RenderTexture
        private static GameObject _camGo;
        private static Camera _tgpCam;
        private static RenderTexture _rt;
        private static Volume _tgpVolume;
        private static ColorAdjustments _colorAdj;
        private static Aircraft _lastAircraft;
        private static bool _renderHooksAttached;
        private static bool _savedVolumeState;

        // Map UGUI shield (blocks RMB/LMB from reaching map or external mods)
        private static GameObject _shieldGo;

        // Panel UI refs
        private static MFDScreen _screen;
        private static bool _built;
        private static TextMeshProUGUI _statusText;
        private static TextMeshProUGUI _modeText;
        private static TextMeshProUGUI _coordText;
        private static readonly Dictionary<string, (Image Frame, TextMeshProUGUI Label, MfdControlStyleSpec Style)> _btns
            = new Dictionary<string, (Image, TextMeshProUGUI, MfdControlStyleSpec)>(StringComparer.OrdinalIgnoreCase);

        // OnGUI viewport resources
        private static Texture2D _whiteTex;
        private static Texture2D _compassTex;
        private static GUIStyle _stripStyle;
        private static GUIStyle _stripRightStyle;
        private static GUIStyle _titleStyle;
        private static GUIStyle _warnStyle;
        private static GUIStyle _bearingStyle;
        private static GUIStyle _bigStyle;
        private static GUIContent _tmpContent = new GUIContent();

        public static bool IsActive => _active && DynamicMap.mapMaximized;
        public static bool HasDesignatedSpi => _hasDesignatedSpi;
        public static GlobalPosition DesignatedSpi => _designatedSpi;
        public static string DesignatedSpiLabel => _designatedSpiLabel;
        public static bool IsLaserActive => _laserOn && MultiplayerGuard.CanUseLaser;
        public static float AircraftLaserRange => _aircraftLaserRange;
        public static bool IsLaserInRange =>
            MultiplayerGuard.CanUseLaser &&
            _hasLaserPod &&
            _aircraftLaserRange > 10f &&
            !_isMasked &&
            _laserRangeMeters > 1f &&
            _laserRangeMeters <= _aircraftLaserRange;

        public static void SetDesignatedSpi(GlobalPosition pos, string label = "SPI", bool clearUnitTarget = false)
        {
            if (!MultiplayerGuard.CanUseTgpDesignation) return;
            _designatedSpi = pos;
            _designatedSpiLabel = string.IsNullOrWhiteSpace(label) ? "SPI" : label.Trim().ToUpperInvariant();
            _hasDesignatedSpi = true;

            if (clearUnitTarget)
            {
                _trackedUnit = null;
                _lockedPoint = pos;
                _hasPointLock = true;
                _trackMode = TgpTrackMode.Point;
            }

            // Place or move the exclusive per-player TGP marker unit (sole target in WeaponManager)
            SpiMarkerUnit.SetOrMoveTgpMarker(pos, _designatedSpiLabel);
            RefreshButtons();
        }

        public static void ClearDesignatedSpi()
        {
            _hasDesignatedSpi = false;
            _laserOn = false;
            SpiMarkerUnit.ClearTgpMarker();
            SpiVanillaHudPatch.ResetTargetDesignator();
            RefreshButtons();
        }

        public static void ResetOnRespawn()
        {
            _hasDesignatedSpi = false;
            _hasPointLock = false;
            _trackedUnit = null;
            _laserOn = false;
            _rmbDragging = false;
            _tgpLockHeld = false;
            _tgpLockHoldTime = 0f;
            _tgpLockHoldTriggered = false;
            SpiVanillaHudPatch.ResetTargetDesignator();
            RefreshButtons();
        }

        public static void OnMapClosed()
        {
            _rmbDragging = false;
            _tgpLockHeld = false;
            _tgpLockHoldTime = 0f;
            _tgpLockHoldTriggered = false;
            if (_tgpCam != null) _tgpCam.enabled = false;
            if (_tgpVolume != null) _tgpVolume.enabled = false;
            UpdateInputShield();
        }

        public static bool TryGetLockedPosition(out GlobalPosition pos)
        {
            if (_trackedUnit != null && !_trackedUnit.disabled)
            {
                pos = _trackedUnit.GlobalPosition();
                return true;
            }
            if (_hasPointLock)
            {
                pos = _lockedPoint;
                return true;
            }
            if (_hasDesignatedSpi)
            {
                pos = _designatedSpi;
                return true;
            }
            pos = default;
            return false;
        }

        public static void SlewToGlobalPosition(GlobalPosition pos)
        {
            _lockedPoint = pos;
            _hasPointLock = true;
            _trackedUnit = null;
            _trackMode = TgpTrackMode.Point;
            if (!_active)
                SetActive(true);
            RefreshButtons();
        }

        public static void SetActive(bool active)
        {
            if (_active == active) return;
            _active = active;
            if (_active && GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
            {
                _yawDeg = ac.transform.eulerAngles.y;
                _pitchDeg = Mathf.Clamp(_pitchDeg, -20f, 85f);
                EnsureCamera();
            }
            else if (!_active && _tgpCam != null)
            {
                _tgpCam.enabled = false;
            }
            UpdateInputShield();
            RefreshButtons();
        }

        private static void UpdateInputShield()
        {
            var map = SceneSingleton<DynamicMap>.i;
            bool shouldShow = IsActive && map != null;
            if (!shouldShow)
            {
                if (_shieldGo != null && _shieldGo.activeSelf)
                    _shieldGo.SetActive(false);
                return;
            }

            RectTransform bg = null;
            try { bg = MapAccess.BackgroundRectTransform(map); }
            catch { }
            if (bg == null) return;

            if (_shieldGo == null)
            {
                _shieldGo = new GameObject("TacticalMapMFD_TgpInputShield", typeof(RectTransform), typeof(Image), typeof(TgpInputShield));
                _shieldGo.layer = bg.gameObject.layer;
                var img = _shieldGo.GetComponent<Image>();
                img.color = new Color(0f, 0f, 0f, 0f);
                img.raycastTarget = true;
            }

            if (_shieldGo.transform.parent != bg.transform)
                _shieldGo.transform.SetParent(bg.transform, false);

            var rt = (RectTransform)_shieldGo.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            _shieldGo.transform.SetAsLastSibling();
            if (!_shieldGo.activeSelf)
                _shieldGo.SetActive(true);
        }

        public static void Build(MFDScreen screen)
        {
            if (!MfdUi.PrepareNativePanel(screen, out RectTransform panel, out Vector2 size)) return;
            _screen = screen;
            _btns.Clear();

            float pad = 12f;
            float w = size.x;
            float innerW = w - pad * 2f;
            float y = -10f;

            // Title + native divider
            var title = MfdUi.NativeLabel(panel, "TgpTitle", "TARGETING POD", 14f, FontStyles.Bold, TextAlignmentOptions.Center, MfdTheme.InkBright);
            PlaceTop(title.rectTransform, pad, y, innerW, 22f);
            MfdUi.AddDivider(panel, "TgpDivider", -36f, innerW);
            y = -44f;

            // Master Active toggle
            AddBtn(panel, "active", "TGP: OFF", "laser", pad, y, innerW, 28f, () =>
            {
                SetActive(!_active);
            });
            y -= 34f;

            // Sensor + Laser row
            float halfW = (innerW - 6f) * 0.5f;
            AddBtn(panel, "sensor", "COLOR / EO", "map_toggle", pad, y, halfW, 26f, () =>
            {
                _sensorMode = _sensorMode == TgpSensorMode.EO ? TgpSensorMode.IR : TgpSensorMode.EO;
                ApplySensorVolumeState();
                SyncPlaneCameraIrMode(_sensorMode == TgpSensorMode.IR);
                RefreshButtons();
            });
            AddBtn(panel, "laser", "LSR: OFF", "clear_targets", pad + halfW + 6f, y, halfW, 26f, () =>
            {
                if (!MultiplayerGuard.CanUseLaser)
                {
                    _laserOn = false;
                    RefreshButtons();
                    return;
                }
                _laserOn = !_laserOn;
                RefreshButtons();
            });
            y -= 32f;

            // Zoom buttons
            AddBtn(panel, "zoom_out", "ZOOM -", "default", pad, y, halfW, 24f, () =>
            {
                _zoomIndex = Mathf.Max(0, _zoomIndex - 1);
                RefreshButtons();
            });
            AddBtn(panel, "zoom_in", "ZOOM +", "default", pad + halfW + 6f, y, halfW, 24f, () =>
            {
                _zoomIndex = Mathf.Min(ZoomLevels.Length - 1, _zoomIndex + 1);
                RefreshButtons();
            });
            y -= 32f;

            // Track modes
            float thirdW = (innerW - 8f) / 3f;
            AddBtn(panel, "mode_area", "AREA", "map_toggle", pad, y, thirdW, 24f, () =>
            {
                _trackMode = TgpTrackMode.Area;
                _hasPointLock = false;
                _trackedUnit = null;
                RefreshButtons();
            });
            AddBtn(panel, "mode_pt", "POINT", "map_toggle", pad + thirdW + 4f, y, thirdW, 24f, () =>
            {
                LockCurrentCrosshair(preferUnit: false);
                RefreshButtons();
            });
            AddBtn(panel, "mode_mtrk", "MTRK", "map_toggle", pad + (thirdW + 4f) * 2f, y, thirdW, 24f, () =>
            {
                LockCurrentCrosshair(preferUnit: true);
                RefreshButtons();
            });
            y -= 32f;

            // Designate + Bore-sight
            AddBtn(panel, "dsg", "DESIGNATE", "laser", pad, y, halfW, 26f, DesignateCurrentTarget);
            AddBtn(panel, "bore", "BORESIGHT", "reset_filter", pad + halfW + 6f, y, halfW, 26f, Boresight);
            y -= 32f;

            // Save to GPS quick action (numbered TGP-PT-01, TGP-PT-02, ...)
            AddBtn(panel, "save_gps", "SAVE -> GPS", "hud_follow", pad, y, innerW, 24f, () =>
            {
                if (TryGetLockedPosition(out GlobalPosition p))
                {
                    if (_trackedUnit != null && !_trackedUnit.disabled)
                        GpsPanel.AddTarget(p, _trackedUnit.unitName, autoNumberGeneric: false);
                    else
                        GpsPanel.AddNumberedTarget(p, "TGP-PT");
                }
            });
            y -= 32f;

            // Telemetry readouts
            _modeText = MfdUi.NativeLabel(panel, "TgpModeReadout", "MODE: AREA | 2X COLOR", 11f, FontStyles.Bold, TextAlignmentOptions.Left, MfdTheme.InkBright);
            PlaceTop(_modeText.rectTransform, pad, y, innerW, 18f);
            y -= 20f;

            _statusText = MfdUi.NativeLabel(panel, "TgpRngReadout", "RNG: ---", 11f, FontStyles.Normal, TextAlignmentOptions.Left, MfdTheme.Ink);
            PlaceTop(_statusText.rectTransform, pad, y, innerW, 18f);
            y -= 20f;

            _coordText = MfdUi.NativeLabel(panel, "TgpCoordReadout", "RMB DRAG / HOTAS SLEW\nSPACE: LOCK | WHEEL: ZOOM", 9.5f, FontStyles.Normal, TextAlignmentOptions.Left, MfdTheme.InkDim);
            _coordText.textWrappingMode = TextWrappingModes.Normal;
            PlaceTop(_coordText.rectTransform, pad, y, innerW, 38f);

            _built = true;
            RefreshButtons();
        }

        private static void AddBtn(RectTransform parent, string id, string label, string preset, float x, float y, float w, float h, Action onClick)
        {
            var style = MfdTheme.GetControl(preset);
            var btn = MfdJsonFormRenderer.CreatePresetButton(parent, "Btn_TGP_" + id, label, style, false, out Image frame, out TextMeshProUGUI tmp);
            PlaceTop((RectTransform)btn.transform, x, y, w, h);
            btn.onClick.AddListener(() => onClick?.Invoke());
            MfdTooltip.Attach(btn.gameObject, GetTooltip(id));
            _btns[id] = (frame, tmp, style);
        }

        private static void PlaceTop(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static string GetTooltip(string id) => id switch
        {
            "active" => "Toggle Targeting Pod viewport over the tactical map (blocks map input while active).",
            "sensor" => "Switch between native COLOR daylight view and IR grayscale thermal view.",
            "laser" => "Toggle laser designator for laser-guided munitions (limited to aircraft pod range).",
            "zoom_out" => "Decrease TGP magnification (wider field of view).",
            "zoom_in" => "Increase TGP magnification (narrower field of view).",
            "mode_area" => "Free-slew area stabilize mode (RMB drag or HOTAS axes).",
            "mode_pt" => "Lock camera onto the ground point under the crosshair.",
            "mode_mtrk" => "Track the nearest moving unit under the crosshair.",
            "dsg" => "Designate current unit or ground point as active SPI (overrides any prior target).",
            "bore" => "Reset TGP gimbal straight ahead of the aircraft nose.",
            "save_gps" => "Save the current TGP locked/designated coordinate to GPS (auto-numbered TGP-PT-XX).",
            _ => null
        };

        private static void RefreshButtons()
        {
            SetBtnState("active", _active ? "TGP: ACTIVE" : "TGP: OFF", _active);
            SetBtnState("sensor", _sensorMode == TgpSensorMode.IR ? "MODE: IR" : "MODE: COLOR", _sensorMode == TgpSensorMode.IR);
            SetBtnState("laser", !MultiplayerGuard.CanUseLaser ? "LSR: MP OFF" : (_laserOn ? "LSR: ARMED" : "LSR: OFF"), MultiplayerGuard.CanUseLaser && _laserOn);
            SetBtnState("mode_area", "AREA", _trackMode == TgpTrackMode.Area);
            SetBtnState("mode_pt", "POINT", _trackMode == TgpTrackMode.Point);
            SetBtnState("mode_mtrk", "MTRK", _trackMode == TgpTrackMode.MovingTrack);
            SetBtnState("dsg", _hasDesignatedSpi ? "DSG: ON" : "DESIGNATE", _hasDesignatedSpi);
        }

        private static void SetBtnState(string id, string label, bool active)
        {
            if (!_btns.TryGetValue(id, out var ctrl) || ctrl.Frame == null || ctrl.Label == null) return;
            ctrl.Label.text = label;
            ctrl.Frame.color = MfdTheme.SoftenBorder(active ? ctrl.Style.ColorEnabled : ctrl.Style.ColorDisabled, active ? 0.92f : 0.55f);
            ctrl.Label.color = active ? ctrl.Style.ColorEnabled : ctrl.Style.ColorDisabled;
        }

        public static void Boresight()
        {
            _hasPointLock = false;
            _trackedUnit = null;
            _laserOn = false;
            _trackMode = TgpTrackMode.Area;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
            {
                _yawDeg = ac.transform.eulerAngles.y;
                _pitchDeg = 10f;
            }
            ClearDesignatedSpi();
        }

        private static void HandleTgpLockShortPress()
        {
            if (_trackMode == TgpTrackMode.Point)
            {
                _trackMode = TgpTrackMode.Area;
                _hasPointLock = false;
                _trackedUnit = null;
                ClearDesignatedSpi();
                return;
            }

            LockCurrentCrosshair(preferUnit: false);
            if (_hasPointLock)
            {
                SetDesignatedSpi(_lockedPoint, "TGP-PT", clearUnitTarget: true);
                if (MultiplayerGuard.CanUseLaser)
                    _laserOn = true;
            }
            RefreshButtons();
        }

        private static void DesignateCurrentTarget()
        {
            if (!MultiplayerGuard.CanUseTgpDesignation) return;
            var hud = SceneSingleton<CombatHUD>.i;

            // Toggle OFF if already designated and user clicks DSG again
            if (_hasDesignatedSpi)
            {
                ClearDesignatedSpi();
                return;
            }

            // In POINT mode, ALWAYS designate the locked ground point (never hijack to a nearby unit)
            if (_trackMode == TgpTrackMode.Point)
            {
                if (_hasPointLock)
                {
                    SetDesignatedSpi(_lockedPoint, "TGP-PT", clearUnitTarget: true);
                }
                else if (RaycastCrosshair(out GlobalPosition ptHit, out _))
                {
                    _lockedPoint = ptHit;
                    _hasPointLock = true;
                    SetDesignatedSpi(ptHit, "TGP-PT", clearUnitTarget: true);
                }
                return;
            }

            if (_trackMode == TgpTrackMode.MovingTrack && _trackedUnit != null && !_trackedUnit.disabled)
            {
                hud?.SelectUnit(_trackedUnit);
                SetDesignatedSpi(_trackedUnit.GlobalPosition(), _trackedUnit.unitName, clearUnitTarget: false);
                return;
            }

            // AREA mode: prefer unit near crosshair, otherwise designate ground point
            Unit nearest = FindNearestUnitToCrosshair(180f);
            if (nearest != null)
            {
                _trackedUnit = nearest;
                _trackMode = TgpTrackMode.MovingTrack;
                hud?.SelectUnit(nearest);
                SetDesignatedSpi(nearest.GlobalPosition(), nearest.unitName, clearUnitTarget: false);
                return;
            }

            if (RaycastCrosshair(out GlobalPosition hitPos, out _))
            {
                _lockedPoint = hitPos;
                _hasPointLock = true;
                _trackMode = TgpTrackMode.Point;
                SetDesignatedSpi(hitPos, "TGP-PT", clearUnitTarget: true);
            }
        }

        private static void LockCurrentCrosshair(bool preferUnit)
        {
            if (preferUnit)
            {
                Unit u = FindNearestUnitToCrosshair(400f);
                if (u != null)
                {
                    _trackedUnit = u;
                    _hasPointLock = false;
                    _trackMode = TgpTrackMode.MovingTrack;
                    return;
                }
            }

            if (RaycastCrosshair(out GlobalPosition hitPos, out _))
            {
                _lockedPoint = hitPos;
                _hasPointLock = true;
                _trackedUnit = null;
                _trackMode = TgpTrackMode.Point;
            }
        }

        private static readonly RaycastHit[] _rayHits = new RaycastHit[16];

        private static bool RaycastCrosshair(out GlobalPosition hitPos, out float distance)
        {
            hitPos = default;
            distance = 0f;
            if (_tgpCam == null) return false;

            Transform selfRoot = null;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
                selfRoot = ac.transform.root;

            Ray ray = new Ray(_tgpCam.transform.position, _tgpCam.transform.forward);
            int hitCount = Physics.RaycastNonAlloc(ray, _rayHits, 35000f, PhysicsLayers.Everything, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            Vector3 bestPoint = default;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                var h = _rayHits[i];
                if (h.collider == null || h.distance < 25f) continue;
                if (selfRoot != null && h.transform.IsChildOf(selfRoot)) continue;
                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestPoint = h.point;
                    found = true;
                }
            }
            if (found)
            {
                hitPos = bestPoint.ToGlobalPosition();
                distance = bestDist;
                return true;
            }

            // Fallback intersect with sea level
            if (ray.direction.y < -0.001f)
            {
                float t = (Datum.LocalSeaY - ray.origin.y) / ray.direction.y;
                if (t > 25f && t < 40000f)
                {
                    Vector3 pt = ray.origin + ray.direction * t;
                    hitPos = pt.ToGlobalPosition();
                    distance = t;
                    return true;
                }
            }
            return false;
        }

        private static Unit FindNearestUnitToCrosshair(float maxAngDistMeters)
        {
            if (_tgpCam == null) return null;
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return null;

            Dictionary<Unit, UnitMapIcon> icons;
            try { icons = MapAccess.UnitIcons(map); }
            catch { return null; }
            if (icons == null) return null;

            Ray ray = new Ray(_tgpCam.transform.position, _tgpCam.transform.forward);
            Unit best = null;
            float bestPerp = maxAngDistMeters;

            foreach (var kv in icons)
            {
                Unit u = kv.Key;
                if (u == null || u.disabled) continue;
                Vector3 toU = u.transform.position - ray.origin;
                float forward = Vector3.Dot(toU, ray.direction);
                if (forward < 50f || forward > 35000f) continue;

                float perp = Vector3.Cross(ray.direction, toU).magnitude;
                if (perp < bestPerp)
                {
                    bestPerp = perp;
                    best = u;
                }
            }
            return best;
        }

        private static void EnsureCamera()
        {
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled)
            {
                if (_tgpCam != null) _tgpCam.enabled = false;
                return;
            }

            if (_camGo == null || _tgpCam == null || _lastAircraft != ac)
            {
                if (_camGo != null) UnityEngine.Object.Destroy(_camGo);
                _lastAircraft = ac;
                _tgpVolume = null;
                _colorAdj = null;

                _camGo = new GameObject("TacticalMapMFD_TgpCamera");
                _tgpCam = _camGo.AddComponent<Camera>();
                _tgpCam.nearClipPlane = 1.5f;
                _tgpCam.farClipPlane = 60000f;
                _tgpCam.fieldOfView = ZoomFovs[_zoomIndex];
                _tgpCam.allowHDR = true;
                _tgpCam.depth = -10f;
                var mainCam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
                if (mainCam != null) _tgpCam.cullingMask = mainCam.cullingMask;
                var urpData = _tgpCam.GetUniversalAdditionalCameraData();
                if (urpData != null) urpData.renderPostProcessing = true;

                SetupTargetCamVolume();

                if (_rt == null)
                {
                    _rt = new RenderTexture(1024, 1024, 24, RenderTextureFormat.ARGB32)
                    {
                        name = "TacticalMapMFD_TgpRT",
                        filterMode = FilterMode.Bilinear
                    };
                    _rt.Create();
                }
                _tgpCam.targetTexture = _rt;
            }

            if (!_renderHooksAttached)
            {
                _renderHooksAttached = true;
                RenderPipelineManager.beginCameraRendering += OnBeginCamRender;
                RenderPipelineManager.endCameraRendering += OnEndCamRender;
            }
        }

        private static void SetupTargetCamVolume()
        {
            try
            {
                Volume srcVol = GameAssets.i?.targetCam != null
                    ? GameAssets.i.targetCam.GetComponentInChildren<Volume>(true)
                    : null;

                _tgpVolume = _camGo.AddComponent<Volume>();
                _tgpVolume.isGlobal = true;
                _tgpVolume.priority = 999f;
                _tgpVolume.enabled = false;

                VolumeProfile profile = srcVol != null && srcVol.sharedProfile != null
                    ? UnityEngine.Object.Instantiate(srcVol.sharedProfile)
                    : ScriptableObject.CreateInstance<VolumeProfile>();

                if (!profile.TryGet<ColorAdjustments>(out _colorAdj))
                    _colorAdj = profile.Add<ColorAdjustments>(true);

                _tgpVolume.profile = profile;
                ApplySensorVolumeState();
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[TGP] Failed to clone TargetCam Volume profile: {ex.Message}");
            }
        }

        private static void ApplySensorVolumeState()
        {
            if (_colorAdj == null) return;
            bool ir = _sensorMode == TgpSensorMode.IR;
            float ambient = 0.25f;
            try
            {
                if (NetworkSceneSingleton<LevelInfo>.i != null)
                    ambient = NetworkSceneSingleton<LevelInfo>.i.GetAmbientLight();
            }
            catch { }

            float t = Mathf.InverseLerp(0.02f, 0.4f, ambient);
            _colorAdj.active = true;
            _colorAdj.saturation.overrideState = ir;
            _colorAdj.saturation.value = ir ? -100f : 0f;
            _colorAdj.postExposure.overrideState = true;
            _colorAdj.contrast.overrideState = true;
            if (ir)
            {
                _colorAdj.postExposure.value = Mathf.Lerp(3f, -0.5f, t);
                _colorAdj.contrast.value = 1f;
            }
            else
            {
                _colorAdj.postExposure.value = Mathf.Lerp(0.5f, -1f, t);
                _colorAdj.contrast.value = 5f;
            }
        }

        private static void SyncPlaneCameraIrMode(bool ir)
        {
            try
            {
                var tCam = UnityEngine.Object.FindFirstObjectByType<TargetCam>(FindObjectsInactive.Include);
                if (tCam != null && TargetCamSwitchIrMethod != null)
                    TargetCamSwitchIrMethod.Invoke(tCam, new object[] { ir });
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[TGP] Could not sync plane TargetCam IR state: {ex.Message}");
            }
        }

        private static void OnBeginCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _tgpCam)
            {
                if (_tgpVolume != null)
                {
                    _savedVolumeState = _tgpVolume.enabled;
                    ApplySensorVolumeState();
                    _tgpVolume.enabled = true;
                }
            }
        }

        private static void OnEndCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _tgpCam)
            {
                if (_tgpVolume != null)
                    _tgpVolume.enabled = _savedVolumeState;
            }
        }

        private static void UpdateAircraftLaserCapability(Aircraft ac)
        {
            LaserDesignator ld = ac != null ? ac.GetLaserDesignator() : null;
            if (ld == null)
            {
                _hasLaserPod = false;
                _aircraftLaserRange = 0f;
                return;
            }
            _hasLaserPod = true;
            float rng = 0f;
            if (LaserRangeField != null)
            {
                object val = LaserRangeField.GetValue(ld);
                if (val is float f) rng = f;
            }
            _aircraftLaserRange = rng;
        }

        public static void LateUpdate()
        {
            if (MfdMapShell.IsCorePanelOverridden("TGP")) return;
            UpdateInputShield();
            SpiMarkerUnit.CheckAircraftChanged();

            if (_hasDesignatedSpi)
            {
                if (_trackedUnit != null && !_trackedUnit.disabled)
                    _designatedSpi = _trackedUnit.GlobalPosition();
                else if (_trackMode == TgpTrackMode.Point && _hasPointLock)
                    _designatedSpi = _lockedPoint;
                SpiMarkerUnit.UpdateTgpPosition(_designatedSpi);
            }
            else if (SpiMarkerUnit.HasActiveTgpMarker)
            {
                SpiMarkerUnit.ClearTgpMarker();
            }

            if (GpsPanel.IsRenaming)
            {
                _rmbDragging = false;
                return;
            }

            if (!IsActive)
            {
                if (_tgpCam != null) _tgpCam.enabled = false;
                if (_laserOn && _hasDesignatedSpi && GameManager.GetLocalAircraft(out Aircraft lsrAc) && lsrAc != null && !lsrAc.disabled)
                {
                    UpdateAircraftLaserCapability(lsrAc);
                    Vector3 toSpi = _designatedSpi.ToLocalPosition() - lsrAc.transform.position;
                    _laserRangeMeters = toSpi.magnitude;
                    _isMasked = Vector3.Dot(lsrAc.transform.up, toSpi.normalized) > 0.25f;
                }
                return;
            }

            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled)
            {
                if (_tgpCam != null) _tgpCam.enabled = false;
                return;
            }

            UpdateAircraftLaserCapability(ac);
            EnsureCamera();
            if (_tgpCam == null) return;

            _tgpCam.enabled = true;
            float fov = ZoomFovs[_zoomIndex];
            _tgpCam.fieldOfView = fov;

            // Mount underneath aircraft belly/nose
            Vector3 mountPos = ac.transform.position + ac.transform.forward * 2.2f - ac.transform.up * 1.1f;
            _camGo.transform.position = mountPos;

            // Mouse wheel zoom + native camera/HOTAS "Zoom View" binding
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f && !MapInputRouter.PointerOverMfdUi)
            {
                if (scroll > 0f && _zoomIndex < ZoomLevels.Length - 1) _zoomIndex++;
                else if (scroll < 0f && _zoomIndex > 0) _zoomIndex--;
            }
            else if (!MapInputRouter.PointerOverMfdUi)
            {
                float zoomAxis = MapNavInput.ReadAxisSafe("Zoom View");
                if (Mathf.Abs(zoomAxis) > 0.05f && Time.unscaledTime >= _nextHotasZoomTime)
                {
                    if (zoomAxis > 0f && _zoomIndex < ZoomLevels.Length - 1) _zoomIndex++;
                    else if (zoomAxis < 0f && _zoomIndex > 0) _zoomIndex--;
                    _nextHotasZoomTime = Time.unscaledTime + HotasZoomRepeatDelay;
                }
                else if (Mathf.Abs(zoomAxis) <= 0.05f)
                {
                    _nextHotasZoomTime = 0f;
                }
            }

            // Smooth pixel-exact mouse RMB drag slewing (avoids GetAxisRaw stutter & POINT-mode feedback jitter)
            float fovScale = fov / 22.5f;
            Rect vpForSlew = GetMapViewportRect();
            Vector2 slewDelta = Vector2.zero;
            bool isSlewing = false;
            bool rmbHeld = Input.GetMouseButton(1);
            if (rmbHeld && !MapInputRouter.PointerOverMfdUi)
            {
                Vector2 mouseNow = Input.mousePosition;
                if (!_rmbDragging)
                {
                    _rmbDragging = true;
                    _lastMousePos = mouseNow;
                }
                else
                {
                    Vector2 pxDelta = mouseNow - _lastMousePos;
                    _lastMousePos = mouseNow;
                    if (pxDelta.sqrMagnitude > 0.0001f)
                    {
                        float degPerPx = fov / Mathf.Max(vpForSlew.height, 200f);
                        float gain = Mathf.Clamp(Plugin.Cfg.TgpSlewSpeedMouse.Value, 0.05f, 10f) * 2.2f;
                        slewDelta.x += pxDelta.x * degPerPx * gain;
                        slewDelta.y += pxDelta.y * degPerPx * gain;
                        isSlewing = true;
                    }
                }
            }
            else
            {
                _rmbDragging = false;
            }

            // HOTAS / Arrow key slewing
            float hx = MapNavInput.ReadAxisSafe(Plugin.Cfg.TgpHotasHorizontalAxis.Value);
            float hy = MapNavInput.ReadAxisSafe(Plugin.Cfg.TgpHotasVerticalAxis.Value);
            if (Mathf.Abs(hx) < 0.001f && Mathf.Abs(hy) < 0.001f)
            {
                Vector2 nav = MapNavInput.ReadNavVector();
                hx = nav.x;
                hy = nav.y;
            }
            if (Mathf.Abs(hx) > 0.1f || Mathf.Abs(hy) > 0.1f)
            {
                float hs = Plugin.Cfg.TgpSlewSpeedHotas.Value * fovScale * 25f * Time.unscaledDeltaTime;
                slewDelta.x += hx * hs;
                slewDelta.y += hy * hs;
                isSlewing = true;
            }

            if (isSlewing && slewDelta.sqrMagnitude > 0.00001f)
            {
                _yawDeg = (_yawDeg + slewDelta.x) % 360f;
                _pitchDeg = Mathf.Clamp(_pitchDeg - slewDelta.y, -25f, 89f);

                if (_trackMode == TgpTrackMode.MovingTrack)
                {
                    // Slewing breaks moving unit track back to area stabilize
                    _trackMode = TgpTrackMode.Area;
                    _hasPointLock = false;
                    _trackedUnit = null;
                    RefreshButtons();
                }
            }

            // HOTAS / key TGP lock shortcut:
            // - Short press: toggle POINT <-> AREA (POINT auto-enables Designation & Laser; AREA stops both)
            // - Hold (>= 0.55s): BORESIGHT (and stops Designation & Laser)
            bool lockHeld = MapNavInput.ReadButtonHeldSafe(Plugin.Cfg.TgpLockKey.Value, Plugin.Cfg.TgpLockButton.Value);
            if (lockHeld)
            {
                if (!_tgpLockHeld)
                {
                    _tgpLockHeld = true;
                    _tgpLockHoldTime = 0f;
                    _tgpLockHoldTriggered = false;
                }
                else
                {
                    _tgpLockHoldTime += Time.unscaledDeltaTime;
                    if (!_tgpLockHoldTriggered && _tgpLockHoldTime >= TgpLockHoldThreshold)
                    {
                        _tgpLockHoldTriggered = true;
                        Boresight();
                    }
                }
            }
            else if (_tgpLockHeld)
            {
                bool wasShortPress = !_tgpLockHoldTriggered;
                _tgpLockHeld = false;
                _tgpLockHoldTime = 0f;
                _tgpLockHoldTriggered = false;

                if (wasShortPress)
                    HandleTgpLockShortPress();
            }

            // Apply track stabilization (while actively slewing in POINT mode, follow gimbal directly with zero feedback bounce)
            if (_trackMode == TgpTrackMode.MovingTrack && _trackedUnit != null && !_trackedUnit.disabled)
            {
                Vector3 toTgt = _trackedUnit.transform.position - mountPos;
                _camGo.transform.rotation = Quaternion.LookRotation(toTgt.normalized, Vector3.up);
                _yawDeg = _camGo.transform.eulerAngles.y;
                float p = _camGo.transform.eulerAngles.x;
                _pitchDeg = p > 180f ? p - 360f : p;
                _laserRangeMeters = toTgt.magnitude;
            }
            else if (_trackMode == TgpTrackMode.Point && isSlewing)
            {
                _camGo.transform.rotation = Quaternion.Euler(_pitchDeg, _yawDeg, 0f);
                if (RaycastCrosshair(out GlobalPosition movedPt, out float movedDist))
                {
                    _lockedPoint = movedPt;
                    _hasPointLock = true;
                    _laserRangeMeters = movedDist;
                }
            }
            else if (_trackMode == TgpTrackMode.Point && _hasPointLock)
            {
                Vector3 toTgt = _lockedPoint.ToLocalPosition() - mountPos;
                _camGo.transform.rotation = Quaternion.LookRotation(toTgt.normalized, Vector3.up);
                _yawDeg = _camGo.transform.eulerAngles.y;
                float p = _camGo.transform.eulerAngles.x;
                _pitchDeg = p > 180f ? p - 360f : p;
                _laserRangeMeters = toTgt.magnitude;
            }
            else
            {
                _camGo.transform.rotation = Quaternion.Euler(_pitchDeg, _yawDeg, 0f);
                if (RaycastCrosshair(out GlobalPosition hp, out float d))
                {
                    _laserRangeMeters = d;
                    _lockedPoint = hp;
                }
                else
                {
                    _laserRangeMeters = 0f;
                }
            }

            _isMasked = Vector3.Dot(ac.transform.up, _camGo.transform.forward) > 0.25f;

            if (_built && _modeText != null)
            {
                string mStr = _trackMode == TgpTrackMode.MovingTrack ? "MTRK" : (_trackMode == TgpTrackMode.Point ? "POINT" : "AREA");
                _modeText.text = $"MODE: {mStr} | Mag x{10f / fov:F1} {(_sensorMode == TgpSensorMode.IR ? "IR" : "COLOR")}";
            }
            if (_built && _statusText != null)
            {
                string rng = _laserRangeMeters > 10f ? UnitConverter.DistanceReading(_laserRangeMeters) : "---";
                string lsrState = GetLaserStatusText();
                _statusText.text = $"RNG: {rng} | {lsrState}";
            }
        }

        private static string GetLaserStatusText()
        {
            if (!MultiplayerGuard.CanUseLaser) return "LSR: OFF (MP)";
            if (!_hasLaserPod) return "NO LSR POD";
            if (!_laserOn) return $"LSR: OFF (MAX {UnitConverter.DistanceReading(_aircraftLaserRange)})";
            if (_isMasked) return "LSR: MASKED";
            if (_laserRangeMeters > _aircraftLaserRange) return $"LSR: OUT RNG ({UnitConverter.DistanceReading(_aircraftLaserRange)})";
            return "LSR: ON";
        }

        private static Rect GetMapViewportRect()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                try
                {
                    // Exact static square map viewport (mapRectTransform == mapScaleMaximized, without the +20px background border)
                    RectTransform rt = MapAccess.MapRectTransform(map);
                    if (rt == null) rt = MapAccess.BackgroundRectTransform(map);
                    if (rt != null)
                    {
                        Canvas canvas = rt.GetComponentInParent<Canvas>();
                        Camera uiCam = (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                            ? canvas.worldCamera
                            : null;

                        rt.GetWorldCorners(_mapCorners);
                        Vector2 p0 = RectTransformUtility.WorldToScreenPoint(uiCam, _mapCorners[0]);
                        Vector2 p2 = RectTransformUtility.WorldToScreenPoint(uiCam, _mapCorners[2]);
                        float xMin = Mathf.Min(p0.x, p2.x);
                        float xMax = Mathf.Max(p0.x, p2.x);
                        float yMin = Mathf.Min(p0.y, p2.y);
                        float yMax = Mathf.Max(p0.y, p2.y);
                        float w = xMax - xMin;
                        float h = yMax - yMin;
                        if (w > 100f && h > 100f)
                            return new Rect(xMin, Screen.height - yMax, w, h);
                    }
                }
                catch { }
            }
            float s = 895f * (Screen.height / 1080f);
            return new Rect((Screen.width - s) * 0.5f, (Screen.height - s) * 0.5f, s, s);
        }

        private static void DrawSpiHudMarker()
        {
            // Target diamond, distance, and guidance are now rendered natively by the game
            // via the local invisible friendly SpiMarkerUnit selected in WeaponManager.targetList.
        }

        private static void DrawStripLabel(float x, float y, string text, GUIStyle style, Color textColor, bool rightAlign = false)
        {
            _tmpContent.text = text;
            Vector2 sz = style.CalcSize(_tmpContent);
            float padX = 6f;
            float padY = 2f;
            float w = sz.x + padX * 2f;
            float h = sz.y + padY * 2f;
            float rx = rightAlign ? x - w : x;
            Color prev = GUI.color;
            GUI.color = new Color(0.02f, 0.03f, 0.04f, 0.62f);
            GUI.DrawTexture(new Rect(rx, y, w, h), _whiteTex);
            GUI.color = textColor;
            GUI.Label(new Rect(rx + padX, y + padY, sz.x + 2f, sz.y), _tmpContent, style);
            GUI.color = prev;
        }

        private static void DrawLine(Vector2 a, Vector2 b, float width, Color color)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.5f) return;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Matrix4x4 m = GUI.matrix;
            Color prev = GUI.color;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(angle, a);
            GUI.DrawTexture(new Rect(a.x, a.y - width * 0.5f, len, width), _whiteTex);
            GUI.matrix = m;
            GUI.color = prev;
        }

        public static void DrawOverlay()
        {
            if (MfdMapShell.IsCorePanelOverridden("TGP")) return;
            DrawSpiHudMarker();
            if (!IsActive || _rt == null) return;
            EnsureGuiResources();

            // Fit TGP viewport EXACTLY to the live DynamicMap rect (895x895 at 1080p)
            Rect vp = GetMapViewportRect();
            Color prev = GUI.color;

            // Render camera feed (native Volume handles COLOR vs IR grayscale)
            GUI.color = Color.white;
            GUI.DrawTexture(vp, _rt, ScaleMode.ScaleAndCrop, false);

            // Thin subtle border matching vanilla TargetCam viewport
            DrawBorder(vp, 1.5f, new Color(0.9f, 0.95f, 0.95f, 0.45f));

            // Center TargetScreenUI reticle: crisp square box with X inside
            Vector2 c = vp.center;
            float boxHalf = 14f;
            Color reticleCol = _trackMode == TgpTrackMode.MovingTrack
                ? new Color(1f, 0.88f, 0.25f, 0.95f)
                : new Color(0.96f, 0.98f, 0.98f, 0.92f);
            DrawBorder(new Rect(c.x - boxHalf, c.y - boxHalf, boxHalf * 2f, boxHalf * 2f), 2f, reticleCol);
            DrawLine(new Vector2(c.x - boxHalf, c.y - boxHalf), new Vector2(c.x + boxHalf, c.y + boxHalf), 1.5f, reticleCol);
            DrawLine(new Vector2(c.x - boxHalf, c.y + boxHalf), new Vector2(c.x + boxHalf, c.y - boxHalf), 1.5f, reticleCol);

            // Gather live target telemetry matching TargetScreenUI.cs
            GameManager.GetLocalAircraft(out Aircraft ac);
            GlobalPosition pos = (_trackedUnit != null && !_trackedUnit.disabled) ? _trackedUnit.GlobalPosition() : _lockedPoint;
            Color nameColor = Color.white;
            string nameText;
            bool hasDynamicInfo = false;
            Unit u = (_trackedUnit != null && !_trackedUnit.disabled) ? _trackedUnit : null;

            if (u != null)
            {
                nameText = u is Aircraft ? u.definition.unitName : u.unitName;
                if (ac != null && u.NetworkHQ != null)
                {
                    var theme = ThemeManager.Active?.ColorTheme;
                    if (theme != null)
                        nameColor = u.NetworkHQ == ac.NetworkHQ ? theme.HudUnitFriendly : theme.HudUnitHostile;
                    else
                        nameColor = u.NetworkHQ == ac.NetworkHQ ? new Color(0.25f, 0.72f, 1f, 1f) : new Color(1f, 0.32f, 0.32f, 1f);
                }
                hasDynamicInfo = (u is Aircraft || u is Missile);
            }
            else if (_hasDesignatedSpi)
            {
                nameText = _designatedSpiLabel;
                nameColor = new Color(1f, 0.88f, 0.3f, 1f);
            }
            else
            {
                nameText = _trackMode == TgpTrackMode.Point ? "POINT LOCK" : "AREA TRACK";
            }

            string rngStr = _laserRangeMeters > 10f ? $"RNG {UnitConverter.DistanceReading(_laserRangeMeters)}" : "RNG -";
            string altStr;
            string spdStr;
            string hdgStr;
            string relAltStr;
            string relSpdStr;

            if (hasDynamicInfo && u != null && ac != null)
            {
                Vector3 delta = pos - ac.GlobalPosition();
                altStr = "ALT " + UnitConverter.AltitudeReading(pos.y);
                spdStr = "SPD " + UnitConverter.SpeedReading(u.speed);
                hdgStr = $"HDG {u.transform.eulerAngles.y:F0}°";
                relAltStr = "REL " + UnitConverter.AltitudeReading(delta.y);
                float closing = Vector3.Dot(ac.rb.linearVelocity, delta.normalized) - Vector3.Dot(u.rb.linearVelocity, delta.normalized);
                relSpdStr = "REL " + UnitConverter.SpeedReading(closing);
            }
            else
            {
                altStr = _trackMode == TgpTrackMode.Point || _hasDesignatedSpi ? "ALT " + UnitConverter.AltitudeReading(pos.y) : "ALT -";
                spdStr = "SPD -";
                hdgStr = "HDG -";
                relAltStr = "REL -";
                relSpdStr = "REL -";
            }

            // Top-left TargetScreenUI stack
            float lx = vp.x + 6f;
            float ly = vp.y + 6f;
            DrawStripLabel(lx, ly, nameText, _titleStyle, nameColor);
            ly += 24f;
            DrawStripLabel(lx, ly, rngStr, _stripStyle, Color.white);
            ly += 20f;
            DrawStripLabel(lx, ly, altStr, _stripStyle, Color.white);
            ly += 20f;
            DrawStripLabel(lx, ly, spdStr, _stripStyle, Color.white);

            // Top-right TargetScreenUI stack
            float rx = vp.xMax - 6f;
            float ry = vp.y + 26f;
            DrawStripLabel(rx, ry, hdgStr, _stripRightStyle, Color.white, rightAlign: true);
            ry += 20f;
            DrawStripLabel(rx, ry, relAltStr, _stripRightStyle, Color.white, rightAlign: true);
            ry += 20f;
            DrawStripLabel(rx, ry, relSpdStr, _stripRightStyle, Color.white, rightAlign: true);

            // Bottom-left bearing circle (matching image_0bf9e0.png)
            float relBearing = 0f;
            if (ac != null)
            {
                float brg = _yawDeg - ac.transform.eulerAngles.y;
                relBearing = ((brg % 360f) + 360f) % 360f;
            }
            float compSize = 86f;
            Rect compRect = new Rect(vp.x + 6f, vp.yMax - compSize - 6f, compSize, compSize);
            GUI.color = new Color(0.02f, 0.03f, 0.04f, 0.62f);
            GUI.DrawTexture(new Rect(compRect.x, compRect.y - 18f, compSize, compSize + 18f), _whiteTex);
            GUI.color = Color.white;
            GUI.Label(new Rect(compRect.x, compRect.y - 18f, compSize, 18f), $"{relBearing:F0}°", _bearingStyle);
            GUI.DrawTexture(compRect, _compassTex);

            // Dashed bearing vector arrow from center of compass ring
            Vector2 cc = compRect.center;
            float rad = (relBearing - 90f) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            float rMax = compSize * 0.42f;
            for (float d = 7f; d < rMax - 6f; d += 7f)
            {
                DrawLine(cc + dir * d, cc + dir * Mathf.Min(d + 3.5f, rMax - 6f), 1.5f, Color.white);
            }
            Vector2 tip = cc + dir * rMax;
            Vector2 perp = new Vector2(-dir.y, dir.x);
            DrawLine(tip, tip - dir * 7f + perp * 4f, 1.5f, Color.white);
            DrawLine(tip, tip - dir * 7f - perp * 4f, 1.5f, Color.white);

            // Bottom-right TargetScreenUI stack: GRID, MODE, Mag
            string grid = "----";
            try
            {
                var map = SceneSingleton<DynamicMap>.i;
                if (map?.gridLabels != null)
                    grid = map.gridLabels.GetGridPosition(pos);
            }
            catch { }
            float mag = _tgpCam != null ? 10f / _tgpCam.fieldOfView : 1f;
            float by = vp.yMax - 24f;
            DrawStripLabel(rx, by, $"Mag x{mag:F1}", _stripRightStyle, Color.white, rightAlign: true);
            by -= 20f;
            DrawStripLabel(rx, by, _sensorMode == TgpSensorMode.IR ? "MODE: IR" : "MODE: COLOR", _stripRightStyle, Color.white, rightAlign: true);
            by -= 20f;
            DrawStripLabel(rx, by, $"GRID: {grid}", _stripRightStyle, Color.white, rightAlign: true);

            if (_laserOn || !_hasLaserPod)
            {
                by -= 20f;
                Color lsrCol = IsLaserInRange ? new Color(1f, 0.85f, 0.25f, 1f) : new Color(1f, 0.35f, 0.35f, 1f);
                DrawStripLabel(rx, by, GetLaserStatusText(), _stripRightStyle, lsrCol, rightAlign: true);
            }

            if (_isMasked)
                DrawStripLabel(c.x - 36f, c.y + 30f, "MASKED", _warnStyle, new Color(1f, 0.80f, 0.22f, 1f));

            GUI.color = prev;
        }

        private static void DrawBorder(Rect r, float t, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), _whiteTex);
        }

        private static Texture2D BuildCompassRingTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float outerR = half - 3f;
            float innerDotR = 5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - half;
                    float dy = y - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    bool onOuter = Mathf.Abs(dist - outerR) <= 1.2f;
                    bool onInner = Mathf.Abs(dist - innerDotR) <= 1.0f;
                    tex.SetPixel(x, y, (onOuter || onInner) ? new Color(1f, 1f, 1f, 0.92f) : Color.clear);
                }
            }
            tex.Apply();
            return tex;
        }

        private static void EnsureGuiResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_compassTex == null)
            {
                _compassTex = BuildCompassRingTexture(96);
            }
            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = Color.white }
                };
            }
            if (_stripStyle == null)
            {
                _stripStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = Color.white }
                };
            }
            if (_stripRightStyle == null)
            {
                _stripRightStyle = new GUIStyle(_stripStyle)
                {
                    alignment = TextAnchor.MiddleRight
                };
            }
            if (_bearingStyle == null)
            {
                _bearingStyle = new GUIStyle(_stripStyle)
                {
                    alignment = TextAnchor.MiddleCenter
                };
            }
            if (_warnStyle == null)
            {
                _warnStyle = new GUIStyle(_stripStyle)
                {
                    normal = { textColor = new Color(1f, 0.80f, 0.22f, 1f) }
                };
            }
            if (_bigStyle == null)
            {
                _bigStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    normal = { textColor = Color.white }
                };
            }
        }

        public static void Cleanup()
        {
            _active = false;
            if (_renderHooksAttached)
            {
                _renderHooksAttached = false;
                RenderPipelineManager.beginCameraRendering -= OnBeginCamRender;
                RenderPipelineManager.endCameraRendering -= OnEndCamRender;
            }
            if (_shieldGo != null)
            {
                UnityEngine.Object.Destroy(_shieldGo);
                _shieldGo = null;
            }
            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
                _tgpCam = null;
                _tgpVolume = null;
                _colorAdj = null;
            }
            if (_rt != null)
            {
                _rt.Release();
                UnityEngine.Object.Destroy(_rt);
                _rt = null;
            }
            if (_whiteTex != null)
            {
                UnityEngine.Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
            if (_compassTex != null)
            {
                UnityEngine.Object.Destroy(_compassTex);
                _compassTex = null;
            }
        }
    }
}
