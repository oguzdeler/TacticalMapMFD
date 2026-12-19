using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using TacticalMapMFD.Api;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Compat
{
    /// <summary>
    /// Soft compatibility patch for NOAutopilot (com.qwerty1423.NOAutopilot).
    /// Renders NOAutopilot's complete F8 Autopilot Controls menu inside a native MFD 'AP' panel
    /// using standardized MfdTheme presets (dark translucent fill + crisp hollow borders),
    /// matching NOAutopilot's exact row layout and logic with zero BepInEx IMGUI window required.
    /// Zero hard DLL dependency: safely inactive if NOAutopilot is not installed.
    /// </summary>
    internal static class NoAutopilotCompat
    {
        public const string TargetPluginGuid = "com.qwerty1423.NOAutopilot";
        public const string PageId = "autopilot";
        public const string TabLabel = "AP";
        private const string FormId = "com.qwerty1423.NOAutopilot.f8menu";

        private static bool _probed;
        private static bool _available;
        public static bool IsAvailable
        {
            get
            {
                if (!_probed) Probe();
                return _available;
            }
        }

        // Reflection handles
        private static Type _apDataType;
        private static Type _pluginType;
        private static Type _modUtilsType;
        private static Type _announceKindType;

        private static MethodInfo _miToggleLevelChange;
        private static MethodInfo _miToggleAutoland;
        private static MethodInfo _miSyncMenuValues;
        private static MethodInfo _miRefreshNavVisuals;
        private static MethodInfo _miAnnounce;

        private static MethodInfo _miAltToDisplay;
        private static MethodInfo _miAltFromDisplay;
        private static MethodInfo _miVsToDisplay;
        private static MethodInfo _miVsFromDisplay;
        private static MethodInfo _miSpdToDisplay;
        private static MethodInfo _miSpdFromDisplay;
        private static MethodInfo _miProcessGameString;

        private const BindingFlags SFlags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // UI handles for live refresh while the AP panel is active
        private static MFDScreen _apScreen;
        private static float _nextRefresh;

        private static MfdRenderedControl _btnAltCur, _btnLc;
        private static MfdRenderedControl _btnVsCur;
        private static MfdRenderedControl _btnRollCur;
        private static MfdRenderedControl _btnSpdCur, _btnMach, _btnAb;
        private static MfdRenderedControl _btnTrkCur;
        private static MfdRenderedControl _btnEngage;
        private static MfdRenderedControl _btnAj, _btnGcas, _btnAls;
        private static MfdRenderedControl _btnLp, _btnLz;
        private static MfdRenderedControl _btnNavMode, _btnNavCycle;

        private static TMP_InputField _inAlt, _inVs, _inRoll, _inSpd, _inTrk;
        private static TextMeshProUGUI _lblNavNext, _lblNavTotal, _lblHint;
        private static GameObject _rowNavInfo, _rowNavActions;

        // Cached strings mirroring NOAutopilot's s_buf* when inputs change
        private static string _lastBufAlt, _lastBufVs, _lastBufRoll, _lastBufSpd, _lastBufTrk;

        private static void Probe()
        {
            _probed = true;
            try
            {
                bool guidPresent = Chainloader.PluginInfos != null && Chainloader.PluginInfos.ContainsKey(TargetPluginGuid);
                Assembly asm = null;
                if (guidPresent)
                    asm = Chainloader.PluginInfos[TargetPluginGuid].Instance?.GetType().Assembly;

                if (asm == null)
                {
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        if (a.GetType("NOAutopilot.Core.APData", false) != null)
                        {
                            asm = a;
                            break;
                        }
                    }
                }

                if (asm == null) return;

                _apDataType = asm.GetType("NOAutopilot.Core.APData", false);
                _pluginType = asm.GetType("NOAutopilot.Core.Plugin", false);
                _modUtilsType = asm.GetType("NOAutopilot.Core.ModUtils", false);
                _announceKindType = asm.GetType("NOAutopilot.Core.Plugin+AnnouncementKind", false);

                if (_apDataType == null || _pluginType == null) return;

                _miToggleLevelChange = _pluginType.GetMethod("ToggleLevelChange", SFlags);
                _miToggleAutoland = _pluginType.GetMethod("ToggleAutoland", SFlags);
                _miSyncMenuValues = _pluginType.GetMethod("SyncMenuValues", SFlags);
                _miRefreshNavVisuals = _pluginType.GetMethod("RefreshNavVisuals", SFlags);
                _miAnnounce = _pluginType.GetMethod("Announce", SFlags);

                if (_modUtilsType != null)
                {
                    _miAltToDisplay = _modUtilsType.GetMethod("ConvertAlt_ToDisplay", SFlags);
                    _miAltFromDisplay = _modUtilsType.GetMethod("ConvertAlt_FromDisplay", SFlags);
                    _miVsToDisplay = _modUtilsType.GetMethod("ConvertVS_ToDisplay", SFlags);
                    _miVsFromDisplay = _modUtilsType.GetMethod("ConvertVS_FromDisplay", SFlags);
                    _miSpdToDisplay = _modUtilsType.GetMethod("ConvertSpeed_ToDisplay", SFlags);
                    _miSpdFromDisplay = _modUtilsType.GetMethod("ConvertSpeed_FromDisplay", SFlags);
                    _miProcessGameString = _modUtilsType.GetMethod("ProcessGameString", SFlags);
                }

                _available = true;
                Plugin.Log?.LogInfo("[Compat] Detected NOAutopilot — native MFD 'AP' panel compatibility patch enabled.");
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[Compat] Failed probing NOAutopilot: {ex.Message}");
            }
        }

        public static void BuildApPanel(MFDScreen clonedScreen)
        {
            if (!IsAvailable || clonedScreen == null || clonedScreen.displayPanel == null) return;
            _apScreen = clonedScreen;

            // Load companion JSON metadata if present (keeps JSON compatibility contract intact)
            string title = "AUTOPILOT CONTROLS";
            try
            {
                string jsonPath = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location) ?? "", "tacticalmap_mfd_autopilot.json");
                if (File.Exists(jsonPath))
                {
                    var def = MfdJsonFormParser.Parse(File.ReadAllText(jsonPath));
                    if (def != null && !string.IsNullOrEmpty(def.title))
                        title = def.title.ToUpperInvariant();
                }
            }
            catch { }

            var dp = clonedScreen.displayPanel.transform as RectTransform;
            if (dp == null) return;

            Vector2 tgtSize = GetTgtPanelSize();
            float panelW = tgtSize.x;
            float panelH = tgtSize.y;
            dp.localScale = Vector3.one;
            dp.anchorMin = new Vector2(dp.anchorMin.x, 0.5f);
            dp.anchorMax = new Vector2(dp.anchorMax.x, 0.5f);
            dp.pivot = new Vector2(dp.pivot.x, 0.5f);
            dp.anchoredPosition = new Vector2(dp.anchoredPosition.x, 0f);
            dp.sizeDelta = new Vector2(panelW, panelH);

            foreach (var mb in clonedScreen.displayPanel.GetComponents<MonoBehaviour>())
            {
                if (mb != null && mb != clonedScreen && !(mb is Graphic))
                    mb.enabled = false;
            }
            for (int i = dp.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(dp.GetChild(i).gameObject);

            // Smooth frosted vertical-gradient backdrop & subtle muted bevel border matching native panels
            MfdTheme.ApplySmoothPanelBackdrop(dp);

            // Scale header, row heights, spacing, and input/button widths to fit the TGT panel cleanly
            const float padX = 10f;
            float innerW = panelW - padX * 2f;
            float titleH = Mathf.Clamp(panelH * 0.06f, 20f, 26f);
            float headerBottom = 6f + titleH + 6f;
            float bottomPad = 8f;
            float availH = Mathf.Max(220f, panelH - headerBottom - bottomPad);
            float rowGap = Mathf.Clamp(availH * 0.012f, 3f, 6f);
            float rowsTotal = availH - 10f * rowGap;
            float rowH = Mathf.Clamp(rowsTotal / 11.33f, 20f, 30f);
            float masterH = rowH * 1.08f;
            float infoH = rowH * 1.25f;

            float readoutW = Mathf.Clamp(innerW * 0.22f, 58f, 74f);
            float smBtnW = Mathf.Clamp(innerW * 0.14f, 38f, 46f);
            float ctlGap = 4f;

            // Header title & subtle divider
            var titleTmp = CreateText(dp, "ApTitle", title, MfdTheme.Panel.TitleText, TextAlignmentOptions.Center, MfdTheme.Ink);
            titleTmp.enableAutoSizing = true;
            titleTmp.fontSizeMin = 9f;
            titleTmp.fontSizeMax = Mathf.Clamp(titleH * 0.62f, 11f, 15f);
            PlaceTop(titleTmp.rectTransform, 0f, -6f, innerW, titleH);

            var lineGo = new GameObject("TitleLine", typeof(RectTransform));
            lineGo.layer = dp.gameObject.layer;
            lineGo.transform.SetParent(dp, false);
            var lineImg = lineGo.AddComponent<Image>();
            lineImg.color = MfdTheme.DividerLine;
            lineImg.raycastTarget = false;
            PlaceTop(lineImg.rectTransform, 0f, -(6f + titleH + 1f), innerW, 1f);

            // Layout container directly mirrors DrawAPWindow rows top-to-bottom
            float y = -headerBottom;

            // --- ROW 1: Altitude ([curAlt] [input] [LC] [CLR]) ---
            {
                var row = MakeRow(dp, "Row_Alt", y, innerW, rowH);
                float rightW = smBtnW * 2f + ctlGap;
                float inputW = Mathf.Max(40f, innerW - readoutW - ctlGap - rightW - ctlGap);
                _btnAltCur = MakeRowButton(row, "alt_readout", "---", "default", 0f, readoutW, rowH, OnCopyAlt);
                _inAlt = MakeInput(row, "in_alt", readoutW + ctlGap, inputW, rowH, val => SetBuf("s_bufAlt", val));
                _btnLc = MakeRowButton(row, "lvl_chg", "LC", "map_toggle", innerW - rightW, smBtnW, rowH, OnToggleLvlChg);
                MakeRowButton(row, "alt_clear", "CLR", "reset_filter", innerW - smBtnW, smBtnW, rowH, OnClearAlt);
                y -= (rowH + rowGap);
            }

            // --- ROW 2: Vertical Speed ([curVS] [input] [RST]) ---
            {
                var row = MakeRow(dp, "Row_VS", y, innerW, rowH);
                float inputW = Mathf.Max(40f, innerW - readoutW - ctlGap - smBtnW - ctlGap);
                _btnVsCur = MakeRowButton(row, "vs_readout", "---", "default", 0f, readoutW, rowH, OnCopyVs);
                _inVs = MakeInput(row, "in_vs", readoutW + ctlGap, inputW, rowH, val => SetBuf("s_bufClimb", val));
                MakeRowButton(row, "vs_reset", "RST", "reset_filter", innerW - smBtnW, smBtnW, rowH, OnResetVs);
                y -= (rowH + rowGap);
            }

            // --- ROW 3: Bank Angle ([curRoll] [input] [CLR]) ---
            {
                var row = MakeRow(dp, "Row_Roll", y, innerW, rowH);
                float inputW = Mathf.Max(40f, innerW - readoutW - ctlGap - smBtnW - ctlGap);
                _btnRollCur = MakeRowButton(row, "roll_readout", "---", "default", 0f, readoutW, rowH, OnCopyRoll);
                _inRoll = MakeInput(row, "in_roll", readoutW + ctlGap, inputW, rowH, val => SetBuf("s_bufRoll", val));
                MakeRowButton(row, "roll_clear", "CLR", "reset_filter", innerW - smBtnW, smBtnW, rowH, OnClearRoll);
                y -= (rowH + rowGap);
            }

            // --- ROW 4: Speed ([curSpd] [input] [Spd/M] [AB0/AB1]) ---
            {
                var row = MakeRow(dp, "Row_Speed", y, innerW, rowH);
                float rightW = smBtnW * 2f + ctlGap;
                float inputW = Mathf.Max(40f, innerW - readoutW - ctlGap - rightW - ctlGap);
                _btnSpdCur = MakeRowButton(row, "speed_readout", "---", "default", 0f, readoutW, rowH, OnCopySpd);
                _inSpd = MakeInput(row, "in_spd", readoutW + ctlGap, inputW, rowH, val => SetBuf("s_bufSpeed", val));
                _btnMach = MakeRowButton(row, "speed_ref", "Spd", "default", innerW - rightW, smBtnW, rowH, OnToggleMach);
                _btnAb = MakeRowButton(row, "ab_toggle", "AB0", "laser", innerW - smBtnW, smBtnW, rowH, OnToggleAb);
                y -= (rowH + rowGap);
            }

            // --- ROW 5: Track ([curTrk] [input] [CLR]) ---
            {
                var row = MakeRow(dp, "Row_Track", y, innerW, rowH);
                float inputW = Mathf.Max(40f, innerW - readoutW - ctlGap - smBtnW - ctlGap);
                _btnTrkCur = MakeRowButton(row, "track_readout", "---", "default", 0f, readoutW, rowH, OnCopyTrack);
                _inTrk = MakeInput(row, "in_trk", readoutW + ctlGap, inputW, rowH, val => SetBuf("s_bufTrack", val));
                MakeRowButton(row, "track_clear", "CLR", "reset_filter", innerW - smBtnW, smBtnW, rowH, OnClearTrack);
                y -= (rowH + rowGap);
            }

            // --- ROW 6: Master ([APPLY] [ENGAGE/DISENGAGE]) ---
            {
                var row = MakeRow(dp, "Row_Master", y, innerW, masterH);
                float half = (innerW - 6f) * 0.5f;
                MakeRowButton(row, "ap_apply", "APPLY", "friendly", 0f, half, masterH, OnApply);
                _btnEngage = MakeRowButton(row, "ap_toggle", "ENGAGE", "laser", half + 6f, half, masterH, OnToggleEngage);
                y -= (masterH + rowGap);
            }

            // --- ROW 7: Assists ([AJ] [GCAS] [ALS]) ---
            {
                var row = MakeRow(dp, "Row_Assists", y, innerW, rowH);
                float third = (innerW - 10f) / 3f;
                _btnAj = MakeRowButton(row, "aj_toggle", "AJ-", "map_toggle", 0f, third, rowH, OnToggleAj);
                _btnGcas = MakeRowButton(row, "gcas_toggle", "GCAS-", "map_toggle", third + 5f, third, rowH, OnToggleGcas);
                _btnAls = MakeRowButton(row, "als_toggle", "ALS-", "hud_toggle", (third + 5f) * 2f, third, rowH, OnToggleAls);
                y -= (rowH + rowGap);
            }

            // --- ROW 8: Map ([LP] [LZ] [CENTER] [AIRCRAFT]) ---
            {
                var row = MakeRow(dp, "Row_Map", y, innerW, rowH);
                float q1 = Mathf.Clamp(innerW * 0.16f, 42f, 56f);
                float q2 = q1;
                float rem = innerW - q1 - q2 - 12f;
                float q3 = rem * 0.48f, q4 = rem - q3;
                _btnLp = MakeRowButton(row, "save_map_pos", "LP", "checkbox", 0f, q1, rowH, OnToggleLp);
                _btnLz = MakeRowButton(row, "save_map_zoom", "LZ", "checkbox", q1 + 4f, q2, rowH, OnToggleLz);
                MakeRowButton(row, "map_center", "CENTER", "default", q1 + q2 + 8f, q3, rowH, OnMapCenter);
                MakeRowButton(row, "map_aircraft", "AIRCRAFT", "default", q1 + q2 + 8f + q3 + 4f, q4, rowH, OnMapAircraft);
                y -= (rowH + rowGap);
            }

            // --- ROW 9: Navigation ([NAV MODE] [CYCLE WP]) ---
            {
                var row = MakeRow(dp, "Row_Nav", y, innerW, rowH);
                float half = (innerW - 6f) * 0.5f;
                _btnNavMode = MakeRowButton(row, "nav_mode", "NAV MODE", "checkbox", 0f, half, rowH, OnToggleNavMode);
                _btnNavCycle = MakeRowButton(row, "nav_cycle", "CYCLE WP", "checkbox", half + 6f, half, rowH, OnToggleNavCycle);
                y -= (rowH + rowGap);
            }

            // --- ROW 10: Waypoint Info (shown when NavQueue.Count > 0) ---
            {
                var infoRow = MakeRow(dp, "Row_NavInfo", y, innerW, infoH);
                _rowNavInfo = infoRow.gameObject;
                float lineH = infoH * 0.48f;
                _lblNavNext = CreateText(infoRow, "NextLbl", "NEXT: -- | ETA: --:--", MfdTheme.GetControl("default").Text, TextAlignmentOptions.MidlineLeft, MfdTheme.Ink);
                _lblNavNext.enableAutoSizing = true;
                _lblNavNext.fontSizeMin = 8f;
                _lblNavNext.fontSizeMax = 11f;
                PlaceLeft(_lblNavNext.rectTransform, 4f, lineH * 0.48f, innerW - 8f, lineH);

                _lblNavTotal = CreateText(infoRow, "TotalLbl", "", MfdTheme.GetControl("default").Text, TextAlignmentOptions.MidlineLeft, MfdTheme.Ink);
                _lblNavTotal.enableAutoSizing = true;
                _lblNavTotal.fontSizeMin = 8f;
                _lblNavTotal.fontSizeMax = 11f;
                PlaceLeft(_lblNavTotal.rectTransform, 4f, -lineH * 0.48f, innerW - 8f, lineH);

                _lblHint = CreateText(dp, "NavHint", "RMB THE MAP TO SET WP. SHIFT+RMB FOR MULTIPLE.", MfdTheme.GetControl("default").Text, TextAlignmentOptions.Center, MfdTheme.InkDim);
                _lblHint.enableAutoSizing = true;
                _lblHint.fontSizeMin = 7.5f;
                _lblHint.fontSizeMax = 10f;
                PlaceTop(_lblHint.rectTransform, 0f, y, innerW, infoH - 2f);

                y -= (infoH + rowGap);
            }

            // --- ROW 11: Waypoint Actions ([SKIP WP] [UNDO WP] [CLEAR ALL]) ---
            {
                var actRow = MakeRow(dp, "Row_NavActions", y, innerW, rowH);
                _rowNavActions = actRow.gameObject;
                float third = (innerW - 10f) / 3f;
                MakeRowButton(actRow, "nav_skip", "SKIP WP", "default", 0f, third, rowH, OnSkipWp);
                MakeRowButton(actRow, "nav_undo", "UNDO WP", "default", third + 5f, third, rowH, OnUndoWp);
                MakeRowButton(actRow, "nav_clear", "CLEAR ALL", "clear_targets", (third + 5f) * 2f, third, rowH, OnClearWp);
            }

            SyncInputsFromBuffers();
            RefreshLive();
            Plugin.Log?.LogInfo($"[Compat] Built native MFD 'AP' panel ({panelW:0}x{panelH:0}, matching TGT panel).");
        }

        private static Vector2 GetTgtPanelSize()
        {
            var tgt = SceneSingleton<TargetListSelector>.i;
            if (tgt != null && tgt.screen != null && tgt.screen.displayPanel != null)
            {
                var rt = tgt.screen.displayPanel.transform as RectTransform;
                if (rt != null && rt.rect.width > 120f && rt.rect.height > 120f)
                    return new Vector2(rt.rect.width, rt.rect.height);
            }
            return new Vector2(340f, 380f);
        }

        public static void LateUpdate()
        {
            if (!_available || _apScreen == null || !_apScreen.isActive) return;
            if (Time.unscaledTime < _nextRefresh) return;
            _nextRefresh = Time.unscaledTime + 0.2f;
            RefreshLive();
        }

        private static void RefreshLive()
        {
            if (!_available) return;
            try
            {
                bool enabled = GetApBool("Enabled");
                bool lvlChg = GetApBool("LvlChgEnabled");
                bool isMach = GetApBool("SpeedHoldIsMach");
                bool ab = GetApBool("AllowExtremeThrottle");
                bool nav = GetApBool("NavEnabled");
                bool aj = GetApBool("AutoJammerActive");
                bool gcas = GetApBool("GCASEnabled");
                bool als = GetApBool("ALSActive");
                bool savePos = GetApBool("SaveMapPosition");
                bool saveZoom = GetApBool("SaveMapZoom");

                float targetAlt = GetApFloat("TargetAlt");
                float targetRoll = GetApFloat("TargetRoll");
                float targetSpeed = GetApFloat("TargetSpeed");
                float targetTrack = GetApFloat("TargetTrack");
                float curAlt = GetApFloat("CurrentAlt");
                float curRoll = GetApFloat("CurrentRoll");
                float curMaxVs = GetApFloat("CurrentMaxClimbRate");
                float defMaxVs = GetCfgFloat("DefaultMaxClimbRate", 10f);

                Rigidbody rb = GetApObj<Rigidbody>("PlayerRB");
                Aircraft ac = GetApObj<Aircraft>("LocalAircraft");
                float curVs = rb != null ? rb.linearVelocity.y : 0f;
                float curSpdMs = rb != null ? rb.linearVelocity.magnitude : 0f;
                float curTrack = 0f;
                if (rb != null && rb.linearVelocity.sqrMagnitude > 1f)
                {
                    Vector3 flat = Vector3.ProjectOnPlane(rb.linearVelocity, Vector3.up);
                    curTrack = Quaternion.LookRotation(flat).eulerAngles.y;
                }

                float altY = ac != null ? ac.GlobalPosition().y : curAlt;
                float sos = Mathf.Max(LevelInfo.GetSpeedOfSound(altY), 1f);

                string sAlt = SafeProcess(UnitConverter.AltitudeReading(curAlt), true);
                string sVs = SafeProcess(UnitConverter.ClimbRateReading(curVs), true);
                string sRoll = $"{curRoll:F0}°";
                string sSpd = isMach ? $"M{curSpdMs / sos:F2}" : SafeProcess(UnitConverter.SpeedReading(curSpdMs), true);
                string sTrk = $"{curTrack:F0}°";

                _btnAltCur?.SetState(sAlt, enabled && targetAlt > 0f);
                _btnLc?.SetState("LC", lvlChg);
                _btnVsCur?.SetState(sVs, Mathf.Abs(curMaxVs - defMaxVs) >= 0.1f);
                _btnRollCur?.SetState(sRoll, enabled && (nav || targetRoll != -999f));
                _btnSpdCur?.SetState(sSpd, targetSpeed >= 0f);
                _btnMach?.SetState(isMach ? "M" : "Spd", isMach);
                _btnAb?.SetState(ab ? "AB1" : "AB0", ab);
                _btnTrkCur?.SetState(sTrk, enabled && (nav || targetTrack >= 0f));

                _btnEngage?.SetState(enabled ? "DISENGAGE" : "ENGAGE", enabled);
                _btnAj?.SetState(aj ? "AJ" : "AJ-", aj);
                _btnGcas?.SetState(gcas ? "GCAS" : "GCAS-", gcas);
                _btnAls?.SetState(als ? "ALS" : "ALS-", als);
                _btnLp?.SetState("LP", savePos);
                _btnLz?.SetState("LZ", saveZoom);
                _btnNavMode?.SetState("NAV MODE", nav);
                _btnNavCycle?.SetState("CYCLE WP", GetCfgBool("NavCycle", true));

                // Mirror NOAutopilot's live nav track buffer update when unfocused
                SyncInputsFromBuffers();

                // Waypoint queue info
                IList navQueue = GetApObj<IList>("NavQueue");
                int qCount = navQueue != null ? navQueue.Count : 0;
                bool hasWp = qCount > 0;
                if (_rowNavInfo != null) _rowNavInfo.SetActive(hasWp);
                if (_rowNavActions != null) _rowNavActions.SetActive(hasWp);
                if (_lblHint != null) _lblHint.gameObject.SetActive(!hasWp);

                if (hasWp && _lblNavNext != null)
                {
                    Vector3 pPos = rb != null ? rb.position.ToGlobalPosition().AsVector3() : Vector3.zero;
                    Vector3 wp0 = (Vector3)navQueue[0];
                    float distNext = Vector2.Distance(new Vector2(pPos.x, pPos.z), new Vector2(wp0.x, wp0.z));
                    float spdEma = Mathf.Max(GetApFloat("SpeedEma"), 1f);
                    bool showUnit = GetCfgBool("DistShowUnit", true);
                    string dNext = SafeProcess(UnitConverter.DistanceReading(distNext), showUnit);
                    _lblNavNext.text = $"NEXT: {dNext}   ETA: {FmtEta(distNext / spdEma)}";

                    if (qCount > 1 && _lblNavTotal != null)
                    {
                        float distTotal = distNext;
                        for (int i = 0; i < qCount - 1; i++)
                            distTotal += Vector3.Distance((Vector3)navQueue[i], (Vector3)navQueue[i + 1]);
                        string dTotal = SafeProcess(UnitConverter.DistanceReading(distTotal), showUnit);
                        _lblNavTotal.text = $"TOTAL: {dTotal}   ETA: {FmtEta(distTotal / spdEma)}";
                    }
                    else if (_lblNavTotal != null)
                    {
                        _lblNavTotal.text = "";
                    }
                }
            }
            catch { }
        }

        private static string FmtEta(float sec)
        {
            if (float.IsNaN(sec) || float.IsInfinity(sec) || sec < 0f) return "--:--";
            var ts = TimeSpan.FromSeconds(sec);
            return sec > 3599f ? ts.ToString(@"h\:mm\:ss") : ts.ToString(@"mm\:ss");
        }

        private static void SyncInputsFromBuffers()
        {
            SyncInput(_inAlt, "s_bufAlt", ref _lastBufAlt);
            SyncInput(_inVs, "s_bufClimb", ref _lastBufVs);
            SyncInput(_inRoll, "s_bufRoll", ref _lastBufRoll);
            SyncInput(_inSpd, "s_bufSpeed", ref _lastBufSpd);
            SyncInput(_inTrk, "s_bufTrack", ref _lastBufTrk);
        }

        private static void SyncInput(TMP_InputField field, string bufName, ref string last)
        {
            if (field == null || field.isFocused) return;
            string cur = GetBuf(bufName);
            if (cur == last) return;
            last = cur;
            field.SetTextWithoutNotify(cur ?? "");
        }

        // ==================== BUTTON HANDLERS (EXACT NOAutopilot LOGIC) ====================

        private static void OnCopyAlt()
        {
            string s = ConvertFloat(_miAltToDisplay, GetApFloat("CurrentAlt")).ToString("F0");
            SetBuf("s_bufAlt", s);
            if (_inAlt != null) _inAlt.SetTextWithoutNotify(s);
            Emit("alt_readout", "ap_copy_current_alt", s);
        }

        private static void OnToggleLvlChg()
        {
            float alt = float.TryParse(GetBuf("s_bufAlt"), out float a) ? ConvertFloat(_miAltFromDisplay, a) : -1f;
            SetAp("TargetAlt", alt);
            _miToggleLevelChange?.Invoke(null, null);
            _miSyncMenuValues?.Invoke(null, null);
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("lvl_chg", "ap_toggle_lvl_chg", GetApBool("LvlChgEnabled").ToString());
        }

        private static void OnClearAlt()
        {
            SetAp("TargetAlt", -1f);
            SetBuf("s_bufAlt", "");
            if (_inAlt != null) _inAlt.SetTextWithoutNotify("");
            RefreshLive();
            Emit("alt_clear", "ap_clear_alt", "");
        }

        private static void OnCopyVs()
        {
            Rigidbody rb = GetApObj<Rigidbody>("PlayerRB");
            float curVs = rb != null ? Mathf.Abs(rb.linearVelocity.y) : 0f;
            string s = ConvertFloat(_miVsToDisplay, curVs).ToString("F0");
            SetBuf("s_bufClimb", s);
            if (_inVs != null) _inVs.SetTextWithoutNotify(s);
            Emit("vs_readout", "ap_copy_current_vs", s);
        }

        private static void OnResetVs()
        {
            float def = GetCfgFloat("DefaultMaxClimbRate", 10f);
            SetAp("CurrentMaxClimbRate", def);
            string s = ConvertFloat(_miVsToDisplay, def).ToString("F0");
            SetBuf("s_bufClimb", s);
            if (_inVs != null) _inVs.SetTextWithoutNotify(s);
            RefreshLive();
            Emit("vs_reset", "ap_reset_vs", s);
        }

        private static void OnCopyRoll()
        {
            bool navOrTrk = GetApBool("NavEnabled") || GetApFloat("TargetTrack") >= 0f;
            float r = GetApFloat("CurrentRoll");
            string s = (navOrTrk ? Mathf.Abs(r) : r).ToString("F0");
            SetBuf("s_bufRoll", s);
            if (_inRoll != null) _inRoll.SetTextWithoutNotify(s);
            Emit("roll_readout", "ap_copy_current_roll", s);
        }

        private static void OnClearRoll()
        {
            SetAp("TargetRoll", -999f);
            SetBuf("s_bufRoll", "");
            if (_inRoll != null) _inRoll.SetTextWithoutNotify("");
            RefreshLive();
            Emit("roll_clear", "ap_clear_roll", "");
        }

        private static void OnCopySpd()
        {
            Rigidbody rb = GetApObj<Rigidbody>("PlayerRB");
            Aircraft ac = GetApObj<Aircraft>("LocalAircraft");
            float curSpdMs = rb != null ? rb.linearVelocity.magnitude : 0f;
            float altY = ac != null ? ac.GlobalPosition().y : GetApFloat("CurrentAlt");
            float sos = Mathf.Max(LevelInfo.GetSpeedOfSound(altY), 1f);
            string s = GetApBool("SpeedHoldIsMach")
                ? (curSpdMs / sos).ToString("F2")
                : ConvertFloat(_miSpdToDisplay, curSpdMs).ToString("F0");
            SetBuf("s_bufSpeed", s);
            if (_inSpd != null) _inSpd.SetTextWithoutNotify(s);
            Emit("speed_readout", "ap_copy_current_speed", s);
        }

        private static void OnToggleMach()
        {
            Aircraft ac = GetApObj<Aircraft>("LocalAircraft");
            float altY = ac != null ? ac.GlobalPosition().y : GetApFloat("CurrentAlt");
            float sos = Mathf.Max(LevelInfo.GetSpeedOfSound(altY), 1f);
            bool isMach = GetApBool("SpeedHoldIsMach");

            if (float.TryParse(GetBuf("s_bufSpeed"), out float val))
            {
                if (!isMach)
                {
                    float ms = ConvertFloat(_miSpdFromDisplay, val);
                    float mach = Mathf.Max(0f, ms / sos);
                    SetBuf("s_bufSpeed", mach.ToString("F2"));
                    if (GetApFloat("TargetSpeed") >= 0f) SetAp("TargetSpeed", mach);
                }
                else
                {
                    float ms = Mathf.Max(0f, val * sos);
                    float disp = ConvertFloat(_miSpdToDisplay, ms);
                    SetBuf("s_bufSpeed", disp.ToString("F0"));
                    if (GetApFloat("TargetSpeed") >= 0f) SetAp("TargetSpeed", ms);
                }
            }

            SetAp("SpeedHoldIsMach", !isMach);
            Announce(5, !isMach ? "Speed Reference <b>Mach</b>" : "Speed Reference <b>TAS</b>");
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("speed_ref", "ap_set_speed_ref", (!isMach ? "Mach" : "TAS"));
        }

        private static void OnToggleAb()
        {
            bool next = !GetApBool("AllowExtremeThrottle");
            SetAp("AllowExtremeThrottle", next);
            Announce(6, next ? "Afterburner/Airbrake <b>Enabled</b>" : "Afterburner/Airbrake <b>Disabled</b>");
            RefreshLive();
            Emit("ab_toggle", "ap_toggle_afterburner", next.ToString());
        }

        private static void OnCopyTrack()
        {
            Rigidbody rb = GetApObj<Rigidbody>("PlayerRB");
            float trk = 0f;
            if (rb != null && rb.linearVelocity.sqrMagnitude > 1f)
            {
                Vector3 flat = Vector3.ProjectOnPlane(rb.linearVelocity, Vector3.up);
                trk = Quaternion.LookRotation(flat).eulerAngles.y;
            }
            string s = trk.ToString("F0");
            SetBuf("s_bufTrack", s);
            if (_inTrk != null) _inTrk.SetTextWithoutNotify(s);
            Emit("track_readout", "ap_copy_current_track", s);
        }

        private static void OnClearTrack()
        {
            SetAp("TargetTrack", -1f);
            SetBuf("s_bufTrack", "");
            SetAp("NavEnabled", false);
            SetAp("TargetRoll", 0f);
            SetBuf("s_bufRoll", "0");
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("track_clear", "ap_clear_track", "");
        }

        private static void OnApply()
        {
            SetAp("TargetAlt", float.TryParse(GetBuf("s_bufAlt"), out float a) ? ConvertFloat(_miAltFromDisplay, a) : -1f);
            if (float.TryParse(GetBuf("s_bufClimb"), out float c))
                SetAp("CurrentMaxClimbRate", Mathf.Max(0.5f, ConvertFloat(_miVsFromDisplay, c)));

            bool isMach = GetApBool("SpeedHoldIsMach");
            float applySpeed = float.TryParse(GetBuf("s_bufSpeed"), out float s)
                ? (isMach ? s : ConvertFloat(_miSpdFromDisplay, s))
                : -1f;
            SetAp("TargetSpeed", GetApBool("IsOnGround") ? -1f : applySpeed);
            SetAp("TargetTrack", float.TryParse(GetBuf("s_bufTrack"), out float trk) ? trk : -1f);

            float defRoll = GetCfgFloat("DefaultTrkRollLimit", 10f);
            bool navOrTrk = GetApBool("NavEnabled") || GetApFloat("TargetTrack") >= 0f;
            if (float.TryParse(GetBuf("s_bufRoll"), out float r))
            {
                SetAp("TargetRoll", (navOrTrk && GetApFloat("TargetRoll") == 0f) ? defRoll : r);
            }
            else if (navOrTrk)
            {
                SetAp("TargetRoll", defRoll);
                SetBuf("s_bufRoll", defRoll.ToString("F0"));
            }
            else
            {
                SetAp("TargetRoll", -999f);
                SetBuf("s_bufRoll", "");
            }

            bool wasEnabled = GetApBool("Enabled");
            SetAp("Enabled", true);
            SetAp("UseSetValues", true);
            if (!wasEnabled) Announce(0, "Autopilot <b>Engaged</b>");
            _miSyncMenuValues?.Invoke(null, null);
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("ap_apply", "ap_apply_values", "true");
        }

        private static void OnToggleEngage()
        {
            bool next = !GetApBool("Enabled");
            SetAp("Enabled", next);
            if (next)
            {
                if (string.IsNullOrEmpty(GetBuf("s_bufAlt")))
                {
                    float curAlt = GetApFloat("CurrentAlt");
                    SetAp("TargetAlt", curAlt);
                    SetBuf("s_bufAlt", ConvertFloat(_miAltToDisplay, curAlt).ToString("F0"));
                }
                if (string.IsNullOrEmpty(GetBuf("s_bufTrack")) && string.IsNullOrEmpty(GetBuf("s_bufRoll")))
                {
                    if (GetApBool("NavEnabled") || GetApFloat("TargetTrack") >= 0f)
                    {
                        float defRoll = GetCfgFloat("DefaultTrkRollLimit", 10f);
                        SetAp("TargetRoll", defRoll);
                        SetBuf("s_bufRoll", defRoll.ToString("F0"));
                    }
                    else
                    {
                        SetAp("TargetRoll", 0f);
                        SetBuf("s_bufRoll", "0");
                    }
                }
                _miSyncMenuValues?.Invoke(null, null);
                SetAp("UseSetValues", true);
            }
            else if (GetCfgBool("DisableATAPGUI", false))
            {
                SetAp("TargetSpeed", -1f);
                _miSyncMenuValues?.Invoke(null, null);
            }

            Announce(0, next ? "Autopilot <b>Engaged</b>" : "Autopilot <b>Disengaged</b>");
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("ap_toggle", "ap_toggle_enabled", next.ToString());
        }

        private static void OnToggleAj()
        {
            bool next = !GetApBool("AutoJammerActive");
            SetAp("AutoJammerActive", next);
            Announce(10, next ? "Auto Jammer <b>Enabled</b>" : "Auto Jammer <b>Disabled</b>");
            RefreshLive();
            Emit("aj_toggle", "ap_toggle_auto_jammer", next.ToString());
        }

        private static void OnToggleGcas()
        {
            bool next = !GetApBool("GCASEnabled");
            SetAp("GCASEnabled", next);
            if (!next) SetAp("GCASActive", false);
            Announce(7, next ? "GCAS <b>Enabled</b>" : "GCAS <b>Disabled</b>");
            RefreshLive();
            Emit("gcas_toggle", "ap_toggle_gcas", next.ToString());
        }

        private static void OnToggleAls()
        {
            _miToggleAutoland?.Invoke(null, null);
            RefreshLive();
            Emit("als_toggle", "ap_toggle_als", GetApBool("ALSActive").ToString());
        }

        private static void OnToggleLp()
        {
            bool next = !GetApBool("SaveMapPosition");
            SetAp("SaveMapPosition", next);
            if (!next) SetAp("MapPositionStored", false);
            RefreshLive();
            Emit("save_map_pos", "ap_toggle_save_map_pos", next.ToString());
        }

        private static void OnToggleLz()
        {
            bool next = !GetApBool("SaveMapZoom");
            SetAp("SaveMapZoom", next);
            SetCfgBool("SaveMapZoom", next);
            if (!next) SetAp("MapZoomStored", false);
            RefreshLive();
            Emit("save_map_zoom", "ap_toggle_save_map_zoom", next.ToString());
        }

        private static void OnMapCenter()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                const BindingFlags pFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var stationaryField = typeof(DynamicMap).GetField("stationaryOffset", pFlags);
                var posField = typeof(DynamicMap).GetField("positionOffset", pFlags);
                var followField = typeof(DynamicMap).GetField("followingCamera", pFlags);
                Vector2 stationary = stationaryField?.GetValue(map) is Vector2 sv ? sv : Vector2.zero;
                posField?.SetValue(map, -stationary);
                followField?.SetValue(map, false);
            }
            Emit("map_center", "ap_map_center", "true");
        }

        private static void OnMapAircraft()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                const BindingFlags pFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
                var posField = typeof(DynamicMap).GetField("positionOffset", pFlags);
                posField?.SetValue(map, Vector2.zero);
                map.CenterMap();
            }
            Emit("map_aircraft", "ap_map_aircraft", "true");
        }

        private static void OnToggleNavMode()
        {
            bool next = !GetApBool("NavEnabled");
            SetAp("NavEnabled", next);
            if (next && (GetApFloat("TargetRoll") == -999f || GetApFloat("TargetRoll") == 0f))
                SetAp("TargetRoll", GetCfgFloat("DefaultTrkRollLimit", 10f));
            _miSyncMenuValues?.Invoke(null, null);
            SyncInputsFromBuffers();
            RefreshLive();
            Emit("nav_mode", "ap_toggle_nav_mode", next.ToString());
        }

        private static void OnToggleNavCycle()
        {
            bool next = !GetCfgBool("NavCycle", true);
            SetCfgBool("NavCycle", next);
            RefreshLive();
            Emit("nav_cycle", "ap_toggle_nav_cycle", next.ToString());
        }

        private static void OnSkipWp()
        {
            IList q = GetApObj<IList>("NavQueue");
            if (q != null && q.Count > 0)
            {
                q.RemoveAt(0);
                if (q.Count == 0) SetAp("NavEnabled", false);
                _miRefreshNavVisuals?.Invoke(null, null);
            }
            RefreshLive();
            Emit("nav_skip", "ap_nav_skip_wp", "true");
        }

        private static void OnUndoWp()
        {
            IList q = GetApObj<IList>("NavQueue");
            if (q != null && q.Count > 0)
            {
                q.RemoveAt(q.Count - 1);
                if (q.Count == 0) SetAp("NavEnabled", false);
                _miRefreshNavVisuals?.Invoke(null, null);
            }
            RefreshLive();
            Emit("nav_undo", "ap_nav_undo_wp", "true");
        }

        private static void OnClearWp()
        {
            IList q = GetApObj<IList>("NavQueue");
            if (q != null)
            {
                q.Clear();
                SetAp("NavEnabled", false);
                _miRefreshNavVisuals?.Invoke(null, null);
            }
            RefreshLive();
            Emit("nav_clear", "ap_nav_clear_all", "true");
        }

        private static void Emit(string elementId, string eventName, string value)
            => TacticalMapApi.NotifyFormEvent(FormId, elementId, "onClick", eventName, value ?? "");

        // ==================== REFLECTION HELPERS ====================

        private static bool GetApBool(string f) => _apDataType?.GetField(f, SFlags)?.GetValue(null) is bool b && b;
        private static float GetApFloat(string f) => _apDataType?.GetField(f, SFlags)?.GetValue(null) is float fl ? fl : 0f;
        private static T GetApObj<T>(string f) where T : class => _apDataType?.GetField(f, SFlags)?.GetValue(null) as T;
        private static void SetAp(string f, object v) => _apDataType?.GetField(f, SFlags)?.SetValue(null, v);

        private static string GetBuf(string f) => _pluginType?.GetField(f, SFlags)?.GetValue(null) as string ?? "";
        private static void SetBuf(string f, string v) => _pluginType?.GetField(f, SFlags)?.SetValue(null, v ?? "");

        private static float GetCfgFloat(string f, float fallback)
        {
            var entry = _pluginType?.GetField(f, SFlags)?.GetValue(null) as ConfigEntry<float>;
            return entry != null ? entry.Value : fallback;
        }

        private static bool GetCfgBool(string f, bool fallback)
        {
            var entry = _pluginType?.GetField(f, SFlags)?.GetValue(null) as ConfigEntry<bool>;
            return entry != null ? entry.Value : fallback;
        }

        private static void SetCfgBool(string f, bool val)
        {
            var entry = _pluginType?.GetField(f, SFlags)?.GetValue(null) as ConfigEntry<bool>;
            if (entry != null) entry.Value = val;
        }

        private static float ConvertFloat(MethodInfo mi, float val)
        {
            if (mi == null) return val;
            object res = mi.Invoke(null, new object[] { val });
            return res is float fl ? fl : val;
        }

        private static string SafeProcess(string raw, bool keepUnit)
        {
            if (_miProcessGameString == null) return raw ?? "";
            return _miProcessGameString.Invoke(null, new object[] { raw ?? "", keepUnit }) as string ?? raw ?? "";
        }

        private static void Announce(int kindIndex, string msg)
        {
            if (_miAnnounce == null || _announceKindType == null) return;
            try
            {
                object enumVal = Enum.ToObject(_announceKindType, kindIndex);
                _miAnnounce.Invoke(null, new[] { enumVal, msg });
            }
            catch { }
        }

        // ==================== UI BUILD HELPERS ====================

        private static RectTransform MakeRow(Transform parent, string name, float topY, float w, float h)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            PlaceTop(rt, 0f, topY, w, h);
            return rt;
        }

        private static MfdRenderedControl MakeRowButton(RectTransform row, string id, string text, string preset,
            float leftX, float w, float h, Action onClick)
        {
            var style = MfdTheme.GetControl(preset);
            var btn = MfdJsonFormRenderer.CreatePresetButton(row, "Btn_" + id, text, style, true, out Image frameImg, out TextMeshProUGUI tmp);
            PlaceLeft((RectTransform)btn.transform, leftX, 0f, w, h);
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return new MfdRenderedControl { Id = id, StylePreset = preset, FrameImage = frameImg, Label = tmp, Style = style };
        }

        private static TMP_InputField MakeInput(RectTransform row, string name, float leftX, float w, float h, Action<string> onChanged)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = row.gameObject.layer;
            go.transform.SetParent(row, false);
            var rt = (RectTransform)go.transform;
            PlaceLeft(rt, leftX, 0f, w, h);

            var bg = go.AddComponent<Image>();
            bg.sprite = MfdTheme.ButtonFillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = true;

            // Smooth muted border frame matching native inactive controls (keeps active toggles readable)
            var fGo = new GameObject("Frame", typeof(RectTransform));
            fGo.layer = go.layer;
            fGo.transform.SetParent(rt, false);
            var frt = (RectTransform)fGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fImg = fGo.AddComponent<Image>();
            fImg.sprite = MfdTheme.ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = MfdTheme.InputBorder;
            fImg.raycastTarget = false;

            var vp = new GameObject("TextArea", typeof(RectTransform), typeof(RectMask2D));
            vp.layer = go.layer;
            vp.transform.SetParent(rt, false);
            var vprt = (RectTransform)vp.transform;
            vprt.anchorMin = Vector2.zero;
            vprt.anchorMax = Vector2.one;
            vprt.offsetMin = new Vector2(6f, 2f);
            vprt.offsetMax = new Vector2(-6f, -2f);

            var txt = CreateText(vp.transform, "Text", "", MfdTheme.GetControl("default").Text, TextAlignmentOptions.MidlineLeft, MfdTheme.InkBright);
            txt.enableAutoSizing = false;
            txt.fontSize = 12f;
            var trt = txt.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;

            var input = go.AddComponent<TMP_InputField>();
            input.textViewport = vprt;
            input.textComponent = txt;
            input.contentType = TMP_InputField.ContentType.DecimalNumber;
            input.lineType = TMP_InputField.LineType.SingleLine;
            input.onValueChanged.AddListener(v => onChanged?.Invoke(v));
            return input;
        }

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, MfdTextStyleSpec style,
            TextAlignmentOptions align, Color color)
        {
            var g = new GameObject(name, typeof(RectTransform));
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            var tmp = g.AddComponent<TextMeshProUGUI>();
            style.ApplyTo(tmp, color);
            tmp.text = text;
            tmp.alignment = align;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static void PlaceTop(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void PlaceLeft(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0f, 0.5f);
            rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
