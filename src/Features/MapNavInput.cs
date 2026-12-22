using System;
using System.Collections.Generic;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Keyboard + HOTAS directional navigation and area-box selection for the maximized tactical map.
    /// Supports configurable arrow keys, analog/POV-hat HOTAS axes (including diagonal angles),
    /// and a held key/button to expand and commit a rectangular region selection box.
    /// </summary>
    internal static class MapNavInput
    {
        private sealed class FocusCandidate
        {
            public Unit Unit;
            public Airbase Airbase;
            public Vector2 ScreenPos;
            public bool IsAirbase;
        }

        private static readonly List<FocusCandidate> _candidates = new List<FocusCandidate>(128);
        private static bool _hasFocus;
        private static Vector2 _focusPos;
        private static Unit _focusedUnit;
        private static Airbase _focusedAirbase;
        private static float _nextStepTime;
        private static bool _wasInputHeld;

        // HOTAS area-select box state
        private static bool _boxActive;
        private static bool _boxCancelledUntilRelease;
        private static Vector2 _boxStart;
        private static Vector2 _boxCurrent;
        private static readonly List<Unit> _boxUnits = new List<Unit>(64);

        private static Texture2D _whiteTex;
        private static GUIStyle _labelStyle;

        public static bool HasFocus => _hasFocus && DynamicMap.mapMaximized;
        public static bool IsBoxSelecting => _boxActive;

        public static Vector2 ReadNavVector()
        {
            if (Plugin.Cfg == null) return Vector2.zero;
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null
                && EventSystem.current.currentSelectedGameObject.GetComponent<TMP_InputField>() != null)
                return Vector2.zero;

            Vector2 v = Vector2.zero;
            if (Input.GetKey(Plugin.Cfg.NavUpKey.Value)) v.y += 1f;
            if (Input.GetKey(Plugin.Cfg.NavDownKey.Value)) v.y -= 1f;
            if (Input.GetKey(Plugin.Cfg.NavRightKey.Value)) v.x += 1f;
            if (Input.GetKey(Plugin.Cfg.NavLeftKey.Value)) v.x -= 1f;

            float hx = ReadAxisSafe(Plugin.Cfg.HotasNavHorizontalAxis.Value);
            float hy = ReadAxisSafe(Plugin.Cfg.HotasNavVerticalAxis.Value);
            float dz = Plugin.Cfg.HotasNavDeadzone.Value;

            if (Mathf.Abs(hx) >= dz) v.x += hx;
            if (Mathf.Abs(hy) >= dz) v.y += hy;

            if (v.sqrMagnitude > 1f) v.Normalize();
            return v;
        }

        public static float ReadAxisSafe(string axisName)
        {
            if (string.IsNullOrWhiteSpace(axisName)) return 0f;
            try
            {
                if (GameManager.playerInput != null)
                {
                    float rw = GameManager.playerInput.GetAxis(axisName);
                    if (Mathf.Abs(rw) > 0.001f) return rw;
                }
            }
            catch { }

            try { return Input.GetAxisRaw(axisName); }
            catch { return 0f; }
        }

        public static bool ReadButtonHeldSafe(KeyCode key, string rewiredButton)
        {
            if (key != KeyCode.None && Input.GetKey(key))
                return true;
            if (!string.IsNullOrWhiteSpace(rewiredButton))
            {
                try
                {
                    if (GameManager.playerInput != null && GameManager.playerInput.GetButton(rewiredButton))
                        return true;
                }
                catch { }
            }
            return false;
        }

        public static bool ReadButtonDownSafe(KeyCode key, string rewiredButton)
        {
            if (key != KeyCode.None && Input.GetKeyDown(key))
                return true;
            if (!string.IsNullOrWhiteSpace(rewiredButton))
            {
                try
                {
                    if (GameManager.playerInput != null && GameManager.playerInput.GetButtonDown(rewiredButton))
                        return true;
                }
                catch { }
            }
            return false;
        }

        public static void Update()
        {
            if (Plugin.Cfg == null || !Plugin.Cfg.EnableMapKeyboardHotasNav.Value || !DynamicMap.mapMaximized || GameplayUI.GameIsPaused || TgpPanel.IsActive || GpsPanel.IsRenaming)
            {
                CancelBox();
                _wasInputHeld = false;
                return;
            }

            var map = SceneSingleton<DynamicMap>.i;
            if (map == null)
            {
                CancelBox();
                return;
            }

            Vector2 dir = ReadNavVector();
            bool boxHeld = ReadButtonHeldSafe(Plugin.Cfg.HotasAreaSelectKey.Value, Plugin.Cfg.HotasAreaSelectButton.Value);

            if (!boxHeld)
                _boxCancelledUntilRelease = false;

            if (boxHeld && !_boxCancelledUntilRelease)
            {
                if (!_boxActive)
                {
                    _boxActive = true;
                    _boxStart = _hasFocus ? _focusPos : (Vector2)Input.mousePosition;
                    _boxCurrent = _boxStart;
                }

                if (dir.sqrMagnitude > 0.01f)
                {
                    float speed = 420f * Time.unscaledDeltaTime;
                    _boxCurrent.x = Mathf.Clamp(_boxCurrent.x + dir.x * speed, 0f, Screen.width);
                    _boxCurrent.y = Mathf.Clamp(_boxCurrent.y + dir.y * speed, 0f, Screen.height);
                    _focusPos = _boxCurrent;
                    _hasFocus = true;
                }

                CollectBoxUnits(map, GetScreenRect(_boxStart, _boxCurrent));
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    _boxCancelledUntilRelease = true;
                    CancelBox();
                }
                return;
            }
            else if (_boxActive)
            {
                CommitBoxSelection(map);
                CancelBox();
            }

            // Directional focus switching (supports diagonals/angles)
            if (dir.sqrMagnitude >= 0.05f)
            {
                bool stepNow = !_wasInputHeld || Time.unscaledTime >= _nextStepTime;
                _wasInputHeld = true;

                if (stepNow)
                {
                    _nextStepTime = Time.unscaledTime + Plugin.Cfg.HotasNavRepeatDelay.Value;
                    StepFocus(map, dir.normalized);
                }
            }
            else
            {
                _wasInputHeld = false;
            }

            // Keep focused position synced with moving unit
            if (_hasFocus)
            {
                try
                {
                    if (_focusedUnit != null && !_focusedUnit.disabled)
                    {
                        var icons = MapAccess.UnitIcons(map);
                        if (icons != null && icons.TryGetValue(_focusedUnit, out UnitMapIcon icon) && icon != null)
                            _focusPos = icon.transform.position;
                    }
                    else if (_focusedAirbase != null)
                    {
                        var abIcons = MapAccess.AirbaseIcons(map);
                        if (abIcons != null && abIcons.TryGetValue(_focusedAirbase, out AirbaseMapIcon icon) && icon != null)
                            _focusPos = icon.transform.position;
                    }
                }
                catch { }
            }

            // Select focused item with keyboard
            if (_hasFocus && Input.GetKeyDown(Plugin.Cfg.NavSelectKey.Value))
            {
                SelectFocused(map);
            }
        }

        private static void BuildCandidates(DynamicMap map)
        {
            _candidates.Clear();
            var targetSelector = SceneSingleton<TargetListSelector>.i;

            try
            {
                var unitIcons = MapAccess.UnitIcons(map);
                if (unitIcons != null)
                {
                    foreach (var kv in unitIcons)
                    {
                        Unit u = kv.Key;
                        UnitMapIcon icon = kv.Value;
                        if (u == null || u.disabled || icon == null || !icon.gameObject.activeInHierarchy) continue;
                        if (targetSelector != null && targetSelector.CheckExclusions(u)) continue;

                        Vector3 p = icon.transform.position;
                        if (p.x < 0f || p.x > Screen.width || p.y < 0f || p.y > Screen.height) continue;
                        _candidates.Add(new FocusCandidate { Unit = u, ScreenPos = new Vector2(p.x, p.y), IsAirbase = false });
                    }
                }
            }
            catch { }

            try
            {
                var abIcons = MapAccess.AirbaseIcons(map);
                if (abIcons != null)
                {
                    foreach (var kv in abIcons)
                    {
                        Airbase ab = kv.Key;
                        AirbaseMapIcon icon = kv.Value;
                        if (ab == null || icon == null || !icon.gameObject.activeInHierarchy) continue;

                        Vector3 p = icon.transform.position;
                        if (p.x < 0f || p.x > Screen.width || p.y < 0f || p.y > Screen.height) continue;
                        _candidates.Add(new FocusCandidate { Airbase = ab, ScreenPos = new Vector2(p.x, p.y), IsAirbase = true });
                    }
                }
            }
            catch { }
        }

        private static void StepFocus(DynamicMap map, Vector2 dir)
        {
            BuildCandidates(map);
            if (_candidates.Count == 0) return;

            if (!_hasFocus)
            {
                Vector2 anchor = Input.mousePosition;
                FocusCandidate closest = null;
                float bestDistSq = float.MaxValue;
                for (int i = 0; i < _candidates.Count; i++)
                {
                    float d = (_candidates[i].ScreenPos - anchor).sqrMagnitude;
                    if (d < bestDistSq)
                    {
                        bestDistSq = d;
                        closest = _candidates[i];
                    }
                }
                if (closest != null) SetFocus(closest);
                return;
            }

            FocusCandidate best = null;
            float bestScore = float.MaxValue;
            const float minCosAngle = 0.25f; // ~75 deg cone around input angle

            for (int i = 0; i < _candidates.Count; i++)
            {
                var c = _candidates[i];
                if (!c.IsAirbase && c.Unit == _focusedUnit) continue;
                if (c.IsAirbase && c.Airbase == _focusedAirbase) continue;

                Vector2 delta = c.ScreenPos - _focusPos;
                float dist = delta.magnitude;
                if (dist < 4f) continue;

                float dot = Vector2.Dot(delta / dist, dir);
                if (dot < minCosAngle) continue;

                // Favor items closer to the ray angle and closer in screen distance
                float perp = dist * Mathf.Sqrt(Mathf.Max(0f, 1f - dot * dot));
                float score = dist * (1.35f - dot) + perp * 0.85f;
                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            if (best != null)
                SetFocus(best);
        }

        private static void SetFocus(FocusCandidate c)
        {
            _hasFocus = true;
            _focusPos = c.ScreenPos;
            _focusedUnit = c.Unit;
            _focusedAirbase = c.Airbase;
        }

        private static void SelectFocused(DynamicMap map)
        {
            if (_focusedAirbase != null)
            {
                var abIcons = MapAccess.AirbaseIcons(map);
                if (abIcons != null && abIcons.TryGetValue(_focusedAirbase, out AirbaseMapIcon abIcon) && abIcon != null)
                    abIcon.ClickIcon(MapIcon.ClickSource.Controller);
                return;
            }

            if (_focusedUnit != null && !_focusedUnit.disabled)
            {
                var hud = SceneSingleton<CombatHUD>.i;
                if (hud != null && hud.aircraft != null)
                    hud.SelectUnit(_focusedUnit);
                map.SelectIcon(_focusedUnit);
                TacticalMapApi.NotifyUnitSelected(_focusedUnit);
            }
        }

        private static Rect GetScreenRect(Vector2 a, Vector2 b)
        {
            return new Rect(
                Mathf.Min(a.x, b.x),
                Mathf.Min(a.y, b.y),
                Mathf.Abs(a.x - b.x),
                Mathf.Abs(a.y - b.y));
        }

        private static void CollectBoxUnits(DynamicMap map, Rect screenRect)
        {
            _boxUnits.Clear();
            var targetSelector = SceneSingleton<TargetListSelector>.i;
            Dictionary<Unit, UnitMapIcon> icons;
            try { icons = MapAccess.UnitIcons(map); }
            catch { return; }
            if (icons == null) return;

            foreach (var kv in icons)
            {
                Unit u = kv.Key;
                UnitMapIcon icon = kv.Value;
                if (u == null || u.disabled || icon == null || !icon.gameObject.activeInHierarchy) continue;
                Vector3 pos = icon.transform.position;
                if (!screenRect.Contains(new Vector2(pos.x, pos.y))) continue;
                if (targetSelector != null && targetSelector.CheckExclusions(u)) continue;
                _boxUnits.Add(u);
            }
        }

        private static void CommitBoxSelection(DynamicMap map)
        {
            if (_boxUnits.Count == 0) return;

            var hud = SceneSingleton<CombatHUD>.i;
            bool inAircraft = hud != null && hud.aircraft != null;
            bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!additive)
            {
                if (inAircraft) hud.DeselectAll();
                map.UnselectAll();
            }

            Dictionary<Unit, UnitMapIcon> icons = null;
            if (inAircraft)
            {
                try { icons = MapAccess.UnitIcons(map); }
                catch { icons = null; }
            }

            for (int i = 0; i < _boxUnits.Count; i++)
            {
                Unit u = _boxUnits[i];
                if (u == null || u.disabled) continue;
                if (inAircraft)
                {
                    hud.SelectUnit(u);
                    if (icons != null && icons.TryGetValue(u, out UnitMapIcon icon) && icon != null && !map.selectedIcons.Contains(icon))
                        map.SelectIcon(u);
                }
                else
                {
                    map.SelectIcon(u);
                }
            }

            TacticalMapApi.NotifyRegionSelected(_boxUnits.ToArray());
        }

        private static void CancelBox()
        {
            _boxActive = false;
            _boxUnits.Clear();
        }

        public static void DrawOverlay()
        {
            if (!DynamicMap.mapMaximized || TgpPanel.IsActive) return;
            if (!_hasFocus && !_boxActive) return;

            EnsureResources();
            Color prev = GUI.color;

            if (_hasFocus)
            {
                float s = 18f;
                Rect r = new Rect(_focusPos.x - s, (Screen.height - _focusPos.y) - s, s * 2f, s * 2f);
                DrawCornerBrackets(r, 8f, 2f, new Color(0.45f, 1.0f, 0.72f, 0.95f));
            }

            if (_boxActive)
            {
                float x1 = _boxStart.x;
                float y1 = Screen.height - _boxStart.y;
                float x2 = _boxCurrent.x;
                float y2 = Screen.height - _boxCurrent.y;
                Rect guiRect = new Rect(Mathf.Min(x1, x2), Mathf.Min(y1, y2), Mathf.Abs(x2 - x1), Mathf.Abs(y2 - y1));

                GUI.color = new Color(0.28f, 0.85f, 0.56f, 0.14f);
                GUI.DrawTexture(guiRect, _whiteTex);
                DrawBorder(guiRect, 1.5f, new Color(0.45f, 0.98f, 0.68f, 0.95f));

                Rect badge = new Rect(guiRect.x, Mathf.Max(4f, guiRect.y - 22f), 96f, 19f);
                GUI.color = new Color(0.05f, 0.08f, 0.07f, 0.88f);
                GUI.DrawTexture(badge, _whiteTex);
                DrawBorder(badge, 1f, new Color(0.45f, 0.98f, 0.68f, 0.95f));
                GUI.color = Color.white;
                GUI.Label(badge, $"BOX: {_boxUnits.Count}", _labelStyle);
            }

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

        private static void DrawCornerBrackets(Rect r, float len, float t, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - len, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - t, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.yMax - len, t, len), _whiteTex);
        }

        private static void EnsureResources()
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
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.75f, 1.0f, 0.82f, 1f) }
                };
            }
        }

        public static void Cleanup()
        {
            CancelBox();
            _hasFocus = false;
            _focusedUnit = null;
            _focusedAirbase = null;
            if (_whiteTex != null)
            {
                UnityEngine.Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
        }
    }
}
