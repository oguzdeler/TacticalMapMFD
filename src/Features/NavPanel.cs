using System;
using System.Collections.Generic;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// NAV MFD panel &amp; enhanced HUD landing guidance overlay.
    /// Features airfield switcher (&lt; / &gt;), compass line-up marker, runway/pad outline + glide slope line,
    /// localizer &amp; glide-slope diamond scales, weight-adjusted TGT speed (&gt;5% slow warning, hidden for pads),
    /// TGT sink rate, and view-following field/runway/distance/course readout with LINE UP, GEAR UP, and SHORT FIELD callouts.
    /// </summary>
    internal static class NavPanel
    {
        private static readonly List<Airbase> _airbases = new List<Airbase>(16);
        private static int _selectedIndex = -1; // -1 = AUTO (nearest)
        private static Airbase _activeAirbase;
        private static Airbase.Runway _activeRunway;
        private static bool _activeRunwayReverse;
        private static Airbase.VerticalLandingPoint _activePad;
        private static bool _isPad;

        private static TextMeshProUGUI _airfieldText;
        private static TextMeshProUGUI _infoText;
        private static readonly Dictionary<string, (Image Frame, TextMeshProUGUI Label, MfdControlStyleSpec Style)> _btns
            = new Dictionary<string, (Image, TextMeshProUGUI, MfdControlStyleSpec)>(StringComparer.OrdinalIgnoreCase);

        private static Texture2D _whiteTex;
        private static GUIStyle _labelStyle;
        private static GUIStyle _warnStyle;
        private static GUIStyle _centerStyle;
        private static GUIStyle _smallStyle;

        private static float _nextAirbaseRefresh;

        public static void Build(MFDScreen screen)
        {
            if (!MfdUi.PrepareNativePanel(screen, out RectTransform panel, out Vector2 size)) return;
            _btns.Clear();

            float pad = 12f;
            float w = size.x;
            float innerW = w - pad * 2f;
            float y = -10f;

            var title = MfdUi.NativeLabel(panel, "NavTitle", "NAV / APPROACH", 14f, FontStyles.Bold, TextAlignmentOptions.Center, MfdTheme.InkBright);
            PlaceTop(title.rectTransform, pad, y, innerW, 22f);
            MfdUi.AddDivider(panel, "NavDivider", -36f, innerW);
            y = -44f;

            // Airfield switcher: [<] [AIRFIELD NAME] [>]
            float arrowW = 30f;
            AddBtn(panel, "prev", "<", "default", pad, y, arrowW, 28f, () => CycleAirbase(-1));
            _airfieldText = MfdUi.NativeLabel(panel, "NavAirfieldName", "AUTO (NEAREST)", 10.5f, FontStyles.Bold, TextAlignmentOptions.Center, MfdTheme.InkBright);
            PlaceTop(_airfieldText.rectTransform, pad + arrowW + 4f, y, innerW - (arrowW + 4f) * 2f, 28f);
            AddBtn(panel, "next", ">", "default", pad + innerW - arrowW, y, arrowW, 28f, () => CycleAirbase(1));
            y -= 34f;

            AddBtn(panel, "auto", "AUTO NEAREST", "map_toggle", pad, y, innerW, 24f, () =>
            {
                _selectedIndex = -1;
                RefreshPanelStates();
            });
            y -= 30f;

            AddBtn(panel, "ovr", "LDG OVR: AUTO", "laser", pad, y, innerW, 26f, CycleLandingOverlayMode);
            y -= 32f;

            _infoText = MfdUi.NativeLabel(panel, "NavInfo", "NO AIRFIELD", 10f, FontStyles.Normal, TextAlignmentOptions.Left, MfdTheme.Ink);
            _infoText.textWrappingMode = TextWrappingModes.Normal;
            PlaceTop(_infoText.rectTransform, pad, y, innerW, 120f);

            RefreshPanelStates();
        }

        private static void AddBtn(RectTransform parent, string id, string label, string preset, float x, float y, float w, float h, Action onClick)
        {
            var style = MfdTheme.GetControl(preset);
            var btn = MfdJsonFormRenderer.CreatePresetButton(parent, "Btn_NAV_" + id, label, style, false, out Image frame, out TextMeshProUGUI tmp);
            PlaceTop((RectTransform)btn.transform, x, y, w, h);
            btn.onClick.AddListener(() => onClick?.Invoke());
            MfdTooltip.Attach(btn.gameObject, GetTooltip(id));
            _btns[id] = (frame, tmp, style);
        }

        private static string GetTooltip(string id) => id switch
        {
            "prev" => "Select the previous available airfield.",
            "next" => "Select the next available airfield.",
            "auto" => "Automatically track the nearest airfield.",
            "ovr" => "Toggle the enhanced NAV HUD landing guidance overlay.",
            "ldg_guide" => "Keep vanilla runway/glideslope guidance visible regardless of landing gear state.",
            _ => null
        };

        private static void PlaceTop(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void CycleAirbase(int delta)
        {
            RefreshAirbaseList();
            if (_airbases.Count == 0) return;

            if (_selectedIndex < 0)
            {
                _selectedIndex = delta > 0 ? 0 : _airbases.Count - 1;
            }
            else
            {
                _selectedIndex = (_selectedIndex + delta + _airbases.Count) % _airbases.Count;
            }
            RefreshPanelStates();
        }

        private static void RefreshAirbaseList()
        {
            _airbases.Clear();
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;

            GameManager.GetLocalAircraft(out Aircraft ac);
            bool showAll = Plugin.Cfg != null && Plugin.Cfg.ShowAllFactionBases.Value;

            try
            {
                var abIcons = Core.MapAccess.AirbaseIcons(map);
                if (abIcons != null)
                {
                    foreach (var kv in abIcons)
                    {
                        Airbase ab = kv.Key;
                        if (ab == null) continue;
                        if (!showAll && ac != null && ab.CurrentHQ != null && ac.NetworkHQ != null && ab.CurrentHQ != ac.NetworkHQ)
                            continue;
                        _airbases.Add(ab);
                    }
                }
            }
            catch { }
            _airbases.Sort((a, b) => string.Compare(GetAirbaseName(a), GetAirbaseName(b), StringComparison.OrdinalIgnoreCase));
        }

        private static void RefreshPanelStates()
        {
            if (Plugin.Cfg == null) return;
            SetBtn("auto", "AUTO NEAREST", _selectedIndex < 0);
            string ovrMode = GetLandingOverlayModeLabel();
            bool ovrActive = Plugin.Cfg.EnableNavOverlay.Value;
            SetBtn("ovr", $"LDG OVR: {ovrMode}", ovrActive);

            if (_airfieldText != null)
            {
                _airfieldText.text = _activeAirbase != null
                    ? GetAirbaseName(_activeAirbase)
                    : "NO FIELD";
            }
        }

        private static void SetBtn(string id, string label, bool active)
        {
            if (!_btns.TryGetValue(id, out var ctrl) || ctrl.Frame == null || ctrl.Label == null) return;
            ctrl.Label.text = label;
            ctrl.Frame.color = MfdTheme.SoftenBorder(active ? ctrl.Style.ColorEnabled : ctrl.Style.ColorDisabled, active ? 0.92f : 0.55f);
            ctrl.Label.color = active ? ctrl.Style.ColorEnabled : ctrl.Style.ColorDisabled;
        }

        private static string GetAirbaseName(Airbase ab)
        {
            if (ab == null) return "UNKNOWN";
            if (ab.SavedAirbase != null && !string.IsNullOrEmpty(ab.SavedAirbase.DisplayName))
                return ab.SavedAirbase.DisplayName.ToUpperInvariant();
            return ab.name.ToUpperInvariant();
        }

        public static void LateUpdate()
        {
            if (MfdMapShell.IsCorePanelOverridden("NAV"))
                return;

            if (Time.unscaledTime >= _nextAirbaseRefresh)
            {
                _nextAirbaseRefresh = Time.unscaledTime + 0.5f;
                RefreshAirbaseList();
                UpdateActiveTarget();
                RefreshPanelStates();
            }
        }

        private static void UpdateActiveTarget()
        {
            _activeAirbase = null;
            _activeRunway = null;
            _activePad = null;
            _isPad = false;

            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled)
                return;

            if (_airbases.Count == 0) return;

            if (_selectedIndex >= 0 && _selectedIndex < _airbases.Count)
            {
                _activeAirbase = _airbases[_selectedIndex];
            }
            else
            {
                float bestDist = float.MaxValue;
                Vector3 acPos = ac.transform.position;
                for (int i = 0; i < _airbases.Count; i++)
                {
                    Airbase ab = _airbases[i];
                    if (ab == null || ab.center == null) continue;
                    float d = (ab.center.position - acPos).sqrMagnitude;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        _activeAirbase = ab;
                    }
                }
            }

            if (_activeAirbase == null) return;

            AircraftParameters param = ac.GetAircraftParameters();
            bool prefersPad = param != null && param.verticalLanding && _activeAirbase.verticalLandingPoints != null && _activeAirbase.verticalLandingPoints.Length > 0;

            if (prefersPad)
            {
                float bestPadDist = float.MaxValue;
                foreach (var pad in _activeAirbase.verticalLandingPoints)
                {
                    if (pad == null || pad.point == null) continue;
                    float d = (pad.point.position - ac.transform.position).sqrMagnitude;
                    if (d < bestPadDist)
                    {
                        bestPadDist = d;
                        _activePad = pad;
                    }
                }
                if (_activePad != null)
                {
                    _isPad = true;
                    UpdateInfoText(ac);
                    return;
                }
            }

            // Pick best landing runway direction aligned with aircraft position
            if (_activeAirbase.runways != null && _activeAirbase.runways.Length > 0)
            {
                Airbase.Runway bestRwy = null;
                bool bestRev = false;
                float bestScore = float.MaxValue;
                Vector3 acPos = ac.transform.position;

                foreach (var rwy in _activeAirbase.runways)
                {
                    if (rwy == null || !rwy.Landing || rwy.Start == null || rwy.End == null) continue;
                    float dStart = (rwy.Start.position - acPos).sqrMagnitude;
                    if (dStart < bestScore)
                    {
                        bestScore = dStart;
                        bestRwy = rwy;
                        bestRev = false;
                    }
                    if (rwy.Reversable)
                    {
                        float dEnd = (rwy.End.position - acPos).sqrMagnitude;
                        if (dEnd < bestScore)
                        {
                            bestScore = dEnd;
                            bestRwy = rwy;
                            bestRev = true;
                        }
                    }
                }

                if (bestRwy != null)
                {
                    _activeRunway = bestRwy;
                    _activeRunwayReverse = bestRev;
                    UpdateInfoText(ac);
                    return;
                }
            }

            // Fallback to pad if no runway exists
            if (_activeAirbase.verticalLandingPoints != null && _activeAirbase.verticalLandingPoints.Length > 0)
            {
                _activePad = _activeAirbase.verticalLandingPoints[0];
                _isPad = _activePad != null && _activePad.point != null;
            }
            UpdateInfoText(ac);
        }

        private static void UpdateInfoText(Aircraft ac)
        {
            if (_infoText == null || _activeAirbase == null || ac == null) return;

            Vector3 targetPos = _isPad && _activePad?.point != null
                ? _activePad.point.position
                : (_activeRunway != null
                    ? (_activeRunwayReverse ? _activeRunway.End.position : _activeRunway.Start.position)
                    : (_activeAirbase.center != null ? _activeAirbase.center.position : ac.transform.position));

            float distKm = Vector3.Distance(ac.transform.position, targetPos) / 1000f;
            string rwyLabel = _isPad ? "VTOL PAD" : (_activeRunway != null ? _activeRunway.GetName(_activeRunwayReverse) : "---");
            float len = _isPad ? (_activePad != null ? _activePad.size : 40f) : (_activeRunway != null ? _activeRunway.Length : 0f);
            string fieldType = (!_isPad && _activeRunway != null && _activeRunway.Length < Plugin.Cfg.NavShortFieldLengthMeters.Value)
                ? " [SHORT]" : "";

            _infoText.text = $"FIELD: {GetAirbaseName(_activeAirbase)}\nRWY: {rwyLabel}{fieldType}\nDIST: {UnitConverter.DistanceReading(distKm * 1000f)}\nLEN: {UnitConverter.AltitudeReading(len)}";
        }

        private static bool _gearStateInitialized;
        private static bool _lastGearDeployed;

        private static string GetLandingOverlayModeLabel()
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.EnableNavOverlay.Value) return "OFF";
            return Plugin.Cfg.AlwaysShowLandingGuidance.Value ? "ON" : "AUTO";
        }

        private static void CycleLandingOverlayMode()
        {
            if (Plugin.Cfg == null) return;
            // AUTO -> ON -> OFF -> AUTO
            if (!Plugin.Cfg.EnableNavOverlay.Value)
            {
                Plugin.Cfg.EnableNavOverlay.Value = true;
                Plugin.Cfg.AlwaysShowLandingGuidance.Value = false;
            }
            else if (!Plugin.Cfg.AlwaysShowLandingGuidance.Value)
            {
                Plugin.Cfg.EnableNavOverlay.Value = true;
                Plugin.Cfg.AlwaysShowLandingGuidance.Value = true;
            }
            else
            {
                Plugin.Cfg.EnableNavOverlay.Value = false;
                Plugin.Cfg.AlwaysShowLandingGuidance.Value = false;
            }
            MfdMapShell.RequestImmediateRefresh();
            RefreshPanelStates();
        }

        public static void DrawOverlay()
        {
            if (MfdMapShell.IsCorePanelOverridden("NAV")) return;
            if (Plugin.Cfg == null) return;
            if (DynamicMap.mapMaximized || GameplayUI.GameIsPaused) return;
            if (!GameManager.GetLocalAircraft(out Aircraft ac) || ac == null || ac.disabled) return;

            // When set to ON, toggling landing gear switches the mode to AUTO.
            // When set to OFF, it stays OFF until changed by the user.
            bool gearNow = ac.gearDeployed;
            if (!_gearStateInitialized)
            {
                _gearStateInitialized = true;
                _lastGearDeployed = gearNow;
            }
            else if (gearNow != _lastGearDeployed)
            {
                _lastGearDeployed = gearNow;
                if (Plugin.Cfg.EnableNavOverlay.Value && Plugin.Cfg.AlwaysShowLandingGuidance.Value)
                {
                    Plugin.Cfg.AlwaysShowLandingGuidance.Value = false;
                    MfdMapShell.RequestImmediateRefresh();
                    RefreshPanelStates();
                }
            }

            if (!Plugin.Cfg.EnableNavOverlay.Value) return;
            if (!Plugin.Cfg.AlwaysShowLandingGuidance.Value && !gearNow) return;
            if (_activeAirbase == null) return;

            Camera cam = SceneSingleton<CameraStateManager>.i != null ? SceneSingleton<CameraStateManager>.i.mainCamera : Camera.main;
            if (cam == null) return;

            EnsureGuiResources();

            Vector3 threshold;
            Vector3 farEnd;
            Vector3 rwyDir;
            float rwyHalfWidth;
            float rwyLength;
            string rwyName;

            if (_isPad && _activePad?.point != null)
            {
                threshold = _activePad.point.position;
                Vector3 fwd = _activePad.point.forward;
                fwd.y = 0f;
                if (fwd.sqrMagnitude < 0.001f) fwd = Vector3.forward;
                rwyDir = fwd.normalized;
                float half = Mathf.Max(12f, _activePad.size * 0.5f);
                farEnd = threshold + rwyDir * half;
                threshold -= rwyDir * half;
                rwyHalfWidth = half;
                rwyLength = _activePad.size;
                rwyName = "PAD";
            }
            else if (_activeRunway != null && _activeRunway.Start != null && _activeRunway.End != null)
            {
                Transform tStart = _activeRunwayReverse ? _activeRunway.End : _activeRunway.Start;
                Transform tEnd = _activeRunwayReverse ? _activeRunway.Start : _activeRunway.End;
                threshold = tStart.position;
                farEnd = tEnd.position;
                Vector3 diff = farEnd - threshold;
                rwyLength = diff.magnitude;
                rwyDir = diff.sqrMagnitude > 0.1f ? diff.normalized : Vector3.forward;
                rwyHalfWidth = 18f;
                rwyName = _activeRunway.GetName(_activeRunwayReverse);
            }
            else
            {
                return;
            }

            Vector3 toThresh = threshold - ac.transform.position;
            float distMeters = toThresh.magnitude;
            if (distMeters > 35000f) return;

            float courseDeg = Mathf.Atan2(rwyDir.x, rwyDir.z) * Mathf.Rad2Deg;
            if (courseDeg < 0f) courseDeg += 360f;
            float headingDeg = ac.transform.eulerAngles.y;

            // Glide slope angle
            float gsDeg = _isPad ? 12.0f : Plugin.Cfg.NavGlideSlopeDegrees.Value;
            float gsRad = gsDeg * Mathf.Deg2Rad;

            // Localizer & glideslope deviation
            Vector3 fromThresh = ac.transform.position - threshold;
            Vector3 rwyRight = Vector3.Cross(Vector3.up, rwyDir).normalized;
            float alongTrack = Vector3.Dot(fromThresh, -rwyDir); // positive on approach side
            float crossTrack = Vector3.Dot(fromThresh, rwyRight); // positive = right of centerline
            float idealAlt = threshold.y + Mathf.Max(0f, alongTrack) * Mathf.Tan(gsRad);
            float altError = ac.transform.position.y - idealAlt; // positive = above glide slope

            float locAngleDeg = alongTrack > 50f ? Mathf.Atan2(crossTrack, alongTrack) * Mathf.Rad2Deg : 0f;
            float gsAngleErrDeg = alongTrack > 50f ? Mathf.Atan2(altError, alongTrack) * Mathf.Rad2Deg : 0f;
            float hdgErr = Mathf.DeltaAngle(headingDeg, courseDeg);
            // Hide approach lining-up lines (glide-slope line, runway box, compass bug) while on the ground / taking off
            bool isOnGround = ac.radarAlt < 3.0f;
            if (isOnGround)
            {
                return;
            }

            bool roughlyLinedUp = alongTrack > 100f && Mathf.Abs(hdgErr) < 42f && Mathf.Abs(locAngleDeg) < 20f && distMeters < 20000f;

            Color green = new Color(0.32f, 1.0f, 0.56f, 0.92f);
            Color warn = new Color(1.0f, 0.34f, 0.24f, 0.98f);
            Color amber = new Color(1.0f, 0.80f, 0.22f, 0.95f);

            Color prev = GUI.color;

            float cx = Screen.width * 0.5f;
            // 1. Compass line-up marker at top center
            float compassY = 38f;
            float compassW = 260f;
            Rect cBar = new Rect(cx - compassW * 0.5f, compassY, compassW, 2f);
            GUI.color = green;
            GUI.DrawTexture(cBar, _whiteTex);
            float bugNorm = Mathf.Clamp(hdgErr / 45f, -1f, 1f);
            float bugX = cx + bugNorm * (compassW * 0.5f);
            GUI.DrawTexture(new Rect(bugX - 4f, compassY - 9f, 8f, 8f), _whiteTex);
            GUI.Label(new Rect(bugX - 24f, compassY - 25f, 48f, 16f), $"{courseDeg:000}°", _smallStyle);

            // 2. Runway / Pad outline + Glide slope line in world space
            Vector3 c0 = threshold - rwyRight * rwyHalfWidth;
            Vector3 c1 = threshold + rwyRight * rwyHalfWidth;
            Vector3 c2 = farEnd + rwyRight * rwyHalfWidth;
            Vector3 c3 = farEnd - rwyRight * rwyHalfWidth;
            DrawWorldLine(cam, c0, c1, green, 2f);
            DrawWorldLine(cam, c1, c2, green, 2f);
            DrawWorldLine(cam, c2, c3, green, 2f);
            DrawWorldLine(cam, c3, c0, green, 2f);

            // Glide slope approach line extending out 3km
            Vector3 gsTop = threshold - rwyDir * 3000f + Vector3.up * (3000f * Mathf.Tan(gsRad));
            DrawWorldLine(cam, threshold, gsTop, new Color(0.32f, 1.0f, 0.56f, 0.55f), 1.5f);

            // 3. Localizer & Glide slope scales with diamonds (styled & spaced to match the 3D HUD without overlapping ladders/readouts)
            float uiScale = Mathf.Clamp(Screen.height / 1080f, 0.75f, 1.6f);
            Color hudGreen = new Color(0.55f, 1.0f, 0.72f, 0.85f);
            float cy = Screen.height * 0.5f;

            if (roughlyLinedUp)
            {
                // Horizontal centreline scale cleanly below the pitch ladder
                float locScaleW = 160f * uiScale;
                float locY = cy + 148f * uiScale;
                GUI.color = hudGreen;
                GUI.DrawTexture(new Rect(cx - locScaleW * 0.5f, locY, locScaleW, 1.5f), _whiteTex);
                GUI.DrawTexture(new Rect(cx - 0.75f, locY - 6f * uiScale, 1.5f, 12f * uiScale), _whiteTex);
                GUI.DrawTexture(new Rect(cx - locScaleW * 0.5f, locY - 4f * uiScale, 1.5f, 8f * uiScale), _whiteTex);
                GUI.DrawTexture(new Rect(cx + locScaleW * 0.5f - 1.5f, locY - 4f * uiScale, 1.5f, 8f * uiScale), _whiteTex);
                float locNorm = Mathf.Clamp(-locAngleDeg / 6f, -1f, 1f);
                DrawDiamond(new Vector2(cx + locNorm * (locScaleW * 0.5f), locY), 6.5f * uiScale, hudGreen);

                // Vertical glide slope scale cleanly outside the right pitch ladder
                float gsScaleH = 136f * uiScale;
                float gsX = cx + 195f * uiScale;
                GUI.color = hudGreen;
                GUI.DrawTexture(new Rect(gsX, cy - gsScaleH * 0.5f, 1.5f, gsScaleH), _whiteTex);
                GUI.DrawTexture(new Rect(gsX - 6f * uiScale, cy - 0.75f, 12f * uiScale, 1.5f), _whiteTex);
                GUI.DrawTexture(new Rect(gsX - 4f * uiScale, cy - gsScaleH * 0.5f, 8f * uiScale, 1.5f), _whiteTex);
                GUI.DrawTexture(new Rect(gsX - 4f * uiScale, cy + gsScaleH * 0.5f - 1.5f, 8f * uiScale, 1.5f), _whiteTex);
                float gsNorm = Mathf.Clamp(gsAngleErrDeg / 2.5f, -1f, 1f);
                DrawDiamond(new Vector2(gsX, cy + gsNorm * (gsScaleH * 0.5f)), 6.5f * uiScale, hudGreen);
            }

            // 4. TGT Speed above the 3D HUD airspeed block (uses active HUD speed unit, warning when >5% slow, NOT shown for pads)
            float curSpd = ac.speed;
            if (!_isPad)
            {
                AircraftParameters param = ac.GetAircraftParameters();
                float baseLanding = param != null && param.landingSpeed > 1f ? param.landingSpeed : 55f;
                float curMass = ac.rb != null && ac.rb.mass > 100f ? ac.rb.mass : 10000f;
                float refMass = (ac.definition != null && ac.definition.mass > 500f) ? ac.definition.mass : curMass;
                float weightFactor = Mathf.Clamp(Mathf.Sqrt(curMass / refMass), 0.85f, 1.35f);
                float tgtSpd = baseLanding * weightFactor;
                bool tooSlow = curSpd < tgtSpd * 0.95f && ac.radarAlt > 15f;

                GUI.color = Color.white;
                var spdStyle = tooSlow ? _warnStyle : _labelStyle;
                float spdX = cx - 235f * uiScale;
                float spdY = cy - 118f * uiScale;
                GUI.Label(new Rect(spdX - 75f * uiScale, spdY, 150f * uiScale, 20f * uiScale), $"TGT {UnitConverter.SpeedReading(tgtSpd)}", spdStyle);
                GUI.Label(new Rect(spdX - 75f * uiScale, spdY + 19f * uiScale, 150f * uiScale, 20f * uiScale), $"IAS {UnitConverter.SpeedReading(curSpd)}", _labelStyle);
            }

            // 5. TGT Sink rate above the 3D HUD V/S block (clear of pitch ladder and vertical speed readout)
            float curVs = ac.rb != null ? ac.rb.linearVelocity.y : 0f;
            float groundSpd = ac.rb != null ? new Vector2(ac.rb.linearVelocity.x, ac.rb.linearVelocity.z).magnitude : curSpd;
            float tgtSink = -Mathf.Max(1.5f, groundSpd * Mathf.Tan(gsRad));
            float vsX = cx + 235f * uiScale;
            float vsY = cy - 118f * uiScale;
            if (HudUnitPatch.AltitudeUnit == HudAltitudeUnit.Feet)
            {
                GUI.Label(new Rect(vsX - 75f * uiScale, vsY, 150f * uiScale, 20f * uiScale), $"TGT {tgtSink * 196.8504f:F0} FPM", _labelStyle);
                GUI.Label(new Rect(vsX - 75f * uiScale, vsY + 19f * uiScale, 150f * uiScale, 20f * uiScale), $"V/S {curVs * 196.8504f:+0;-0;0} FPM", curVs < tgtSink * 1.5f ? _warnStyle : _labelStyle);
            }
            else
            {
                GUI.Label(new Rect(vsX - 75f * uiScale, vsY, 150f * uiScale, 20f * uiScale), $"TGT {tgtSink:F1} M/S", _labelStyle);
                GUI.Label(new Rect(vsX - 75f * uiScale, vsY + 19f * uiScale, 150f * uiScale, 20f * uiScale), $"V/S {curVs:+0.0;-0.0;0.0} M/S", curVs < tgtSink * 1.5f ? _warnStyle : _labelStyle);
            }

            // 6. Field / Runway / Distance / Course following player view + callouts
            Vector3 sp = cam.WorldToScreenPoint(threshold);
            float labelX = cx;
            float labelY = Screen.height - 96f;
            if (sp.z > 0f && sp.x > 60f && sp.x < Screen.width - 60f && sp.y > 60f && sp.y < Screen.height - 60f)
            {
                labelX = Mathf.Clamp(sp.x, 140f, Screen.width - 140f);
                labelY = Mathf.Clamp((Screen.height - sp.y) - 52f, 52f, Screen.height - 80f);
            }

            string header = $"{GetAirbaseName(_activeAirbase)}  RWY {rwyName}";
            string metrics = $"{UnitConverter.DistanceReading(distMeters)}  CRS {courseDeg:000}°";
            DrawShadowLabel(new Rect(labelX - 240f, labelY, 480f, 26f), header, _centerStyle);
            DrawShadowLabel(new Rect(labelX - 240f, labelY + 24f, 480f, 24f), metrics, _smallStyle);

            // Callouts: LINE UP / GEAR UP / SHORT FIELD
            string callout = "";
            if (!ac.gearDeployed && distMeters < 5500f && ac.radarAlt < 450f)
                callout = "GEAR UP";
            else if (distMeters < 10000f && (Mathf.Abs(hdgErr) > 12f || Mathf.Abs(locAngleDeg) > 6f))
                callout = "LINE UP";

            if (!_isPad && _activeRunway != null && _activeRunway.Length < Plugin.Cfg.NavShortFieldLengthMeters.Value)
                callout = string.IsNullOrEmpty(callout) ? "SHORT FIELD" : callout + " | SHORT FIELD";

            if (!string.IsNullOrEmpty(callout))
            {
                Color prevC = GUI.color;
                GUI.color = callout.Contains("GEAR UP") ? warn : amber;
                DrawShadowLabel(new Rect(labelX - 240f, labelY + 48f, 480f, 26f), callout, _warnStyle);
                GUI.color = prevC;
            }

            GUI.color = prev;
        }

        private static void DrawDiamond(Vector2 center, float size, Color color)
        {
            Color prev = GUI.color;
            GUI.color = color;
            Matrix4x4 m = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, center);
            GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), _whiteTex);
            GUI.matrix = m;
            GUI.color = prev;
        }

        private static void DrawWorldLine(Camera cam, Vector3 a, Vector3 b, Color color, float width)
        {
            Vector3 sa = cam.WorldToScreenPoint(a);
            Vector3 sb = cam.WorldToScreenPoint(b);
            if (sa.z <= 0.1f || sb.z <= 0.1f) return;

            Vector2 pa = new Vector2(sa.x, Screen.height - sa.y);
            Vector2 pb = new Vector2(sb.x, Screen.height - sb.y);
            Vector2 d = pb - pa;
            float len = d.magnitude;
            if (len < 1f) return;

            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            if (float.IsNaN(angle) || float.IsInfinity(angle)) return;
            Color prev = GUI.color;
            Matrix4x4 m = GUI.matrix;
            GUI.color = color;
            GUIUtility.RotateAroundPivot(angle, pa);
            GUI.DrawTexture(new Rect(pa.x, pa.y - width * 0.5f, len, width), _whiteTex);
            GUI.matrix = m;
            GUI.color = prev;
        }

        private static void DrawShadowLabel(Rect r, string text, GUIStyle style)
        {
            Color orig = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.Label(new Rect(r.x + 1f, r.y + 1f, r.width, r.height), text, style);
            GUI.color = orig;
            GUI.Label(r, text, style);
        }

        private static void EnsureGuiResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_labelStyle == null)
            {
                _labelStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.45f, 1f, 0.65f, 1f) }
                };
            }
            if (_warnStyle == null)
            {
                _warnStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(1f, 0.36f, 0.24f, 1f) }
                };
            }
            if (_centerStyle == null)
            {
                _centerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 13,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.60f, 1f, 0.72f, 1f) }
                };
            }
            if (_smallStyle == null)
            {
                _smallStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter,
                    wordWrap = false,
                    clipping = TextClipping.Overflow,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.75f, 1f, 0.84f, 0.95f) }
                };
            }
        }

        public static void Cleanup()
        {
            if (_whiteTex != null)
            {
                UnityEngine.Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
        }
    }
}
