using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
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
    /// Targeting Pod (TGP) MFD panel. When active, renders a dedicated targeting camera
    /// into the tactical map viewport and blocks underlying map input.
    /// </summary>
    internal static class TgpPanel
    {
        private static readonly float[] ZoomLevels = { 1f, 2f, 4f, 8f, 16f };
        private static readonly float[] ZoomFovs = { 45f, 22.5f, 11.2f, 5.6f, 2.8f };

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
        private static bool _isMasked;

        // Camera & RenderTexture
        private static GameObject _camGo;
        private static Camera _tgpCam;
        private static RenderTexture _rt;
        private static Aircraft _lastAircraft;
        private static bool _renderHooksAttached;
        private static bool _savedFogState = true;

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
        private static GUIStyle _hudStyle;
        private static GUIStyle _warnStyle;
        private static GUIStyle _bigStyle;

        public static bool IsActive => _active && DynamicMap.mapMaximized;
        public static bool HasDesignatedSpi => _hasDesignatedSpi;
        public static GlobalPosition DesignatedSpi => _designatedSpi;
        public static bool IsLaserActive => _laserOn;

        public static void SetDesignatedSpi(GlobalPosition pos, string label = "SPI")
        {
            _designatedSpi = pos;
            _designatedSpiLabel = string.IsNullOrWhiteSpace(label) ? "SPI" : label.Trim().ToUpperInvariant();
            _hasDesignatedSpi = true;
        }

        public static void ClearDesignatedSpi()
        {
            _hasDesignatedSpi = false;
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
            RefreshButtons();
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

            // Sensor + Zoom row
            float halfW = (innerW - 6f) * 0.5f;
            AddBtn(panel, "sensor", "EO / TV", "map_toggle", pad, y, halfW, 26f, () =>
            {
                _sensorMode = _sensorMode == TgpSensorMode.EO ? TgpSensorMode.IR : TgpSensorMode.EO;
                RefreshButtons();
            });
            AddBtn(panel, "laser", "LSR: OFF", "clear_targets", pad + halfW + 6f, y, halfW, 26f, () =>
            {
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

            // Save to GPS quick action
            AddBtn(panel, "save_gps", "SAVE -> GPS", "hud_follow", pad, y, innerW, 24f, () =>
            {
                if (TryGetLockedPosition(out GlobalPosition p))
                    GpsPanel.AddTarget(p, _trackedUnit != null ? _trackedUnit.unitName : "TGP PT");
            });
            y -= 32f;

            // Telemetry readouts
            _modeText = MfdUi.NativeLabel(panel, "TgpModeReadout", "MODE: AREA | 2X EO", 11f, FontStyles.Bold, TextAlignmentOptions.Left, MfdTheme.InkBright);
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
            "sensor" => "Switch between EO daylight TV and IR White-Hot thermal camera view.",
            "laser" => "Toggle laser designator for laser-guided munitions onto the designated SPI.",
            "zoom_out" => "Decrease TGP magnification (wider field of view).",
            "zoom_in" => "Increase TGP magnification (narrower field of view).",
            "mode_area" => "Free-slew area stabilize mode (RMB drag or HOTAS axes).",
            "mode_pt" => "Lock camera onto the ground point under the crosshair.",
            "mode_mtrk" => "Track the nearest moving unit under the crosshair.",
            "dsg" => "Designate current unit or ground point as active SPI for laser/optical munitions.",
            "bore" => "Reset TGP gimbal straight ahead of the aircraft nose.",
            "save_gps" => "Save the current TGP locked/designated coordinate to the GPS panel.",
            _ => null
        };

        private static void RefreshButtons()
        {
            SetBtnState("active", _active ? "TGP: ACTIVE" : "TGP: OFF", _active);
            SetBtnState("sensor", _sensorMode == TgpSensorMode.IR ? "IR / WHOT" : "EO / TV", _sensorMode == TgpSensorMode.IR);
            SetBtnState("laser", _laserOn ? "LSR: ARMED" : "LSR: OFF", _laserOn);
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
            _hasDesignatedSpi = false;
            _trackMode = TgpTrackMode.Area;
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
            {
                _yawDeg = ac.transform.eulerAngles.y;
                _pitchDeg = 10f;
            }
            RefreshButtons();
        }

        private static void DesignateCurrentTarget()
        {
            var hud = SceneSingleton<CombatHUD>.i;

            // Toggle OFF if already designated and user clicks DSG again
            if (_hasDesignatedSpi)
            {
                ClearDesignatedSpi();
                RefreshButtons();
                return;
            }

            // In POINT mode, ALWAYS designate the locked ground point (never hijack to a nearby unit)
            if (_trackMode == TgpTrackMode.Point)
            {
                if (_hasPointLock)
                {
                    SetDesignatedSpi(_lockedPoint, "TGP SPI");
                }
                else if (RaycastCrosshair(out GlobalPosition ptHit, out _))
                {
                    _lockedPoint = ptHit;
                    _hasPointLock = true;
                    SetDesignatedSpi(ptHit, "TGP SPI");
                }
                RefreshButtons();
                return;
            }

            if (_trackMode == TgpTrackMode.MovingTrack && _trackedUnit != null && !_trackedUnit.disabled)
            {
                hud?.SelectUnit(_trackedUnit);
                SetDesignatedSpi(_trackedUnit.GlobalPosition(), _trackedUnit.unitName);
                RefreshButtons();
                return;
            }

            // AREA mode: prefer unit near crosshair, otherwise designate ground point
            Unit nearest = FindNearestUnitToCrosshair(180f);
            if (nearest != null)
            {
                _trackedUnit = nearest;
                _trackMode = TgpTrackMode.MovingTrack;
                hud?.SelectUnit(nearest);
                SetDesignatedSpi(nearest.GlobalPosition(), nearest.unitName);
                RefreshButtons();
                return;
            }

            if (RaycastCrosshair(out GlobalPosition hitPos, out _))
            {
                _lockedPoint = hitPos;
                _hasPointLock = true;
                _trackMode = TgpTrackMode.Point;
                SetDesignatedSpi(hitPos, "TGP SPI");
                RefreshButtons();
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

        private static bool RaycastCrosshair(out GlobalPosition hitPos, out float distance)
        {
            hitPos = default;
            distance = 0f;
            if (_tgpCam == null) return false;

            Ray ray = new Ray(_tgpCam.transform.position, _tgpCam.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, 35000f, PhysicsLayers.Everything))
            {
                hitPos = hit.point.ToGlobalPosition();
                distance = hit.distance;
                return true;
            }

            // Fallback intersect with sea level
            if (ray.direction.y < -0.001f)
            {
                float t = (Datum.LocalSeaY - ray.origin.y) / ray.direction.y;
                if (t > 10f && t < 40000f)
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

                _camGo = new GameObject("TacticalMapMFD_TgpCamera");
                _tgpCam = _camGo.AddComponent<Camera>();
                _tgpCam.nearClipPlane = 1.5f;
                _tgpCam.farClipPlane = 60000f;
                _tgpCam.fieldOfView = ZoomFovs[_zoomIndex];
                _tgpCam.allowHDR = true;
                _tgpCam.depth = -10f;
                var mainCam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
                if (mainCam != null) _tgpCam.cullingMask = mainCam.cullingMask;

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

        private static void OnBeginCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _tgpCam)
            {
                _savedFogState = RenderSettings.fog;
                if (_sensorMode == TgpSensorMode.IR)
                    RenderSettings.fog = false;
            }
        }

        private static void OnEndCamRender(ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == _tgpCam)
                RenderSettings.fog = _savedFogState;
        }

        public static void LateUpdate()
        {
            if (!IsActive)
            {
                if (_tgpCam != null) _tgpCam.enabled = false;
                return;
            }

            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled)
            {
                if (_tgpCam != null) _tgpCam.enabled = false;
                return;
            }

            EnsureCamera();
            if (_tgpCam == null) return;

            _tgpCam.enabled = true;
            float fov = ZoomFovs[_zoomIndex];
            _tgpCam.fieldOfView = fov;

            // Mount underneath aircraft belly/nose
            Vector3 mountPos = ac.transform.position + ac.transform.forward * 2.2f - ac.transform.up * 1.1f;
            _camGo.transform.position = mountPos;

            // Mouse wheel zoom
            float scroll = Input.mouseScrollDelta.y;
            if (Mathf.Abs(scroll) > 0.01f && !MapInputRouter.PointerOverMfdUi)
            {
                if (scroll > 0f && _zoomIndex < ZoomLevels.Length - 1) _zoomIndex++;
                else if (scroll < 0f && _zoomIndex > 0) _zoomIndex--;
            }

            // Mouse RMB drag slewing
            float fovScale = fov / 22.5f;
            Vector2 slewDelta = Vector2.zero;
            if (Input.GetMouseButton(1) && !MapInputRouter.PointerOverMfdUi)
            {
                float s = Plugin.Cfg.TgpSlewSpeedMouse.Value * fovScale;
                slewDelta.x += Input.GetAxisRaw("Mouse X") * s * 10f;
                slewDelta.y += Input.GetAxisRaw("Mouse Y") * s * 10f;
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
            }

            if (slewDelta.sqrMagnitude > 0.0001f)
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
                else if (_trackMode == TgpTrackMode.Point)
                {
                    // In POINT mode, slewing moves the locked point without breaking lock
                    _camGo.transform.rotation = Quaternion.Euler(_pitchDeg, _yawDeg, 0f);
                    if (RaycastCrosshair(out GlobalPosition movedPt, out _))
                    {
                        _lockedPoint = movedPt;
                        _hasPointLock = true;
                    }
                }
            }

            // Lock/designate shortcut
            if (MapNavInput.ReadButtonDownSafe(Plugin.Cfg.TgpLockKey.Value, Plugin.Cfg.TgpLockButton.Value))
            {
                LockCurrentCrosshair(preferUnit: true);
                RefreshButtons();
            }

            // Apply track stabilization
            if (_trackMode == TgpTrackMode.MovingTrack && _trackedUnit != null && !_trackedUnit.disabled)
            {
                Vector3 toTgt = _trackedUnit.transform.position - mountPos;
                _camGo.transform.rotation = Quaternion.LookRotation(toTgt.normalized, Vector3.up);
                _yawDeg = _camGo.transform.eulerAngles.y;
                float p = _camGo.transform.eulerAngles.x;
                _pitchDeg = p > 180f ? p - 360f : p;
                _laserRangeMeters = toTgt.magnitude;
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
                _modeText.text = $"MODE: {mStr} | {ZoomLevels[_zoomIndex]:0}X {(_sensorMode == TgpSensorMode.IR ? "IR" : "EO")}";
            }
            if (_built && _statusText != null)
            {
                string rng = _laserRangeMeters > 10f ? $"{_laserRangeMeters / 1000f:F2} KM" : "---";
                _statusText.text = $"RNG: {rng} | LSR: {(_laserOn ? "ON" : "OFF")}";
            }
        }

        private static Rect GetMapViewportRect()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                try
                {
                    RectTransform bg = MapAccess.BackgroundRectTransform(map);
                    if (bg != null)
                    {
                        bg.GetWorldCorners(_mapCorners);
                        float xMin = Mathf.Min(_mapCorners[0].x, _mapCorners[2].x);
                        float xMax = Mathf.Max(_mapCorners[0].x, _mapCorners[2].x);
                        float yMin = Mathf.Min(_mapCorners[0].y, _mapCorners[2].y);
                        float yMax = Mathf.Max(_mapCorners[0].y, _mapCorners[2].y);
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
            if (!_hasDesignatedSpi || DynamicMap.mapMaximized || GameplayUI.GameIsPaused) return;
            Camera cam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            if (cam == null) return;
            Vector3 world = _designatedSpi.ToLocalPosition();
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0.1f) return;

            EnsureGuiResources();
            float sx = Mathf.Clamp(sp.x, 30f, Screen.width - 30f);
            float sy = Mathf.Clamp(Screen.height - sp.y, 30f, Screen.height - 30f);
            Color prev = GUI.color;
            Color amber = new Color(1f, 0.84f, 0.22f, 0.96f);
            GUI.color = amber;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, new Vector2(sx, sy));
            GUI.DrawTexture(new Rect(sx - 8f, sy - 8f, 16f, 16f), _whiteTex);
            GUI.matrix = m;

            string distStr = "";
            if (GameManager.GetLocalAircraft(out Aircraft ac) && ac != null)
                distStr = $" {Vector3.Distance(ac.transform.position, world) / 1000f:F1}KM";
            GUI.color = new Color(0f, 0f, 0f, 0.7f);
            GUI.Label(new Rect(sx - 119f, sy + 13f, 240f, 24f), $"{_designatedSpiLabel}{distStr}", _bigStyle);
            GUI.color = amber;
            GUI.Label(new Rect(sx - 120f, sy + 12f, 240f, 24f), $"{_designatedSpiLabel}{distStr}", _bigStyle);
            GUI.color = prev;
        }

        public static void DrawOverlay()
        {
            DrawSpiHudMarker();
            if (!IsActive || _rt == null) return;
            EnsureGuiResources();

            // Fit TGP viewport EXACTLY to the live DynamicMap rect (895x895 at 1080p)
            Rect vp = GetMapViewportRect();

            Color prev = GUI.color;

            // Render camera feed
            GUI.color = _sensorMode == TgpSensorMode.IR
                ? new Color(0.86f, 0.94f, 0.88f, 1f)
                : Color.white;
            GUI.DrawTexture(vp, _rt, ScaleMode.ScaleAndCrop, false);

            // Subtle IR monochrome wash
            if (_sensorMode == TgpSensorMode.IR)
            {
                GUI.color = new Color(0.08f, 0.16f, 0.10f, 0.20f);
                GUI.DrawTexture(vp, _whiteTex);
            }

            // Frame border
            Color symColor = _sensorMode == TgpSensorMode.IR
                ? new Color(0.88f, 1.0f, 0.90f, 0.95f)
                : new Color(0.35f, 1.0f, 0.58f, 0.95f);
            DrawBorder(vp, 2f, symColor);

            // Center crosshair / track gate
            Vector2 c = vp.center;
            float gap = _trackMode == TgpTrackMode.MovingTrack ? 12f : 18f;
            float arm = 22f;
            GUI.color = symColor;
            GUI.DrawTexture(new Rect(c.x - gap - arm, c.y - 1f, arm, 2f), _whiteTex);
            GUI.DrawTexture(new Rect(c.x + gap, c.y - 1f, arm, 2f), _whiteTex);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y - gap - arm, 2f, arm), _whiteTex);
            GUI.DrawTexture(new Rect(c.x - 1f, c.y + gap, 2f, arm), _whiteTex);

            if (_trackMode == TgpTrackMode.MovingTrack || _trackMode == TgpTrackMode.Point)
            {
                Rect gate = new Rect(c.x - 20f, c.y - 20f, 40f, 40f);
                DrawBorder(gate, 1.5f, _trackMode == TgpTrackMode.MovingTrack ? new Color(1f, 0.88f, 0.2f, 0.95f) : symColor);
            }

            // Top-left symbology
            GUI.color = symColor;
            string modeLabel = _trackMode == TgpTrackMode.MovingTrack ? "MTRK" : (_trackMode == TgpTrackMode.Point ? "POINT" : "AREA");
            GUI.Label(new Rect(vp.x + 12f, vp.y + 8f, 220f, 20f), $"TGP {(_sensorMode == TgpSensorMode.IR ? "WHOT" : "EO")}  {ZoomLevels[_zoomIndex]:0}X", _hudStyle);
            GUI.Label(new Rect(vp.x + 12f, vp.y + 28f, 220f, 20f), $"TRK: {modeLabel}", _hudStyle);

            // Top-right laser / range indicator
            string rngText = _laserRangeMeters > 10f ? $"RNG {_laserRangeMeters / 1000f:F2} KM" : "RNG ---";
            GUI.Label(new Rect(vp.xMax - 190f, vp.y + 8f, 180f, 20f), rngText, _hudStyle);
            if (_laserOn)
                GUI.Label(new Rect(vp.xMax - 190f, vp.y + 28f, 180f, 20f), "LSR DESIGNATING", _warnStyle);

            // Masked warning
            if (_isMasked)
                GUI.Label(new Rect(c.x - 80f, c.y + 38f, 160f, 24f), "MASKED", _warnStyle);

            // Bottom coordinates
            Vector3 p = _lockedPoint.AsVector3();
            string tgtName = (_trackedUnit != null && !_trackedUnit.disabled) ? $"  [{_trackedUnit.unitName}]" : "";
            GUI.Label(new Rect(vp.x + 12f, vp.yMax - 28f, vp.width - 24f, 20f),
                $"X:{p.x:F0}  Y:{p.y:F0}  Z:{p.z:F0}{tgtName}", _bigStyle);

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

        private static void EnsureGuiResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_hudStyle == null)
            {
                _hudStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.55f, 1f, 0.72f, 1f) }
                };
            }
            if (_warnStyle == null)
            {
                _warnStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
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
                    normal = { textColor = new Color(0.75f, 1f, 0.82f, 1f) }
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
            if (_camGo != null)
            {
                UnityEngine.Object.Destroy(_camGo);
                _camGo = null;
                _tgpCam = null;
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
        }
    }
}
