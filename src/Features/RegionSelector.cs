using System.Collections.Generic;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using UnityEngine;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// ALT + Drag rectangular region selection for the maximized tactical map.
    /// Uses the game's own TargetListSelector.CheckExclusions(unit) filter exclusively —
    /// no custom friendly/enemy/category filtering.
    /// Reuses Nuclear Option's native multi-selection (DynamicMap.SelectIcon).
    /// </summary>
    internal static class RegionSelector
    {
        private const float DragThresholdPx = 6f;

        private static bool _pressed;
        private static bool _dragging;
        private static Vector2 _startScreen;
        private static Vector2 _currentScreen;
        private static readonly List<Unit> _candidates = new List<Unit>(64);

        private static Texture2D _whiteTex;
        private static GUIStyle _labelStyle;

        public static bool IsDragging => _dragging;

        public static bool ModifierHeld()
        {
            KeyCode mod = Plugin.Cfg.RegionSelectModifier.Value;
            if (mod == KeyCode.LeftAlt)
                return Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);
            return Input.GetKey(mod);
        }

        public static void Update()
        {
            if (!Plugin.Cfg.EnableRegionSelect.Value || !DynamicMap.mapMaximized || GameplayUI.GameIsPaused || TgpPanel.IsActive)
            {
                Cancel();
                return;
            }

            if (Input.GetMouseButtonDown(0))
            {
                if (ModifierHeld() && !MapInputRouter.PointerOverMfdUi)
                {
                    _pressed = true;
                    _dragging = false;
                    _startScreen = Input.mousePosition;
                    _currentScreen = _startScreen;
                    _candidates.Clear();
                }
            }

            if (_pressed && Input.GetMouseButton(0))
            {
                _currentScreen = Input.mousePosition;
                if (!_dragging && Vector2.Distance(_startScreen, _currentScreen) >= DragThresholdPx)
                    _dragging = true;

                if (_dragging)
                    CollectCandidates(GetScreenRect(_startScreen, _currentScreen));
            }

            if (_pressed && Input.GetMouseButtonUp(0))
            {
                if (_dragging)
                    CommitSelection();
                Cancel();
            }

            if (_dragging && Input.GetKeyDown(KeyCode.Escape))
                Cancel();
        }

        private static void Cancel()
        {
            _pressed = false;
            _dragging = false;
            _candidates.Clear();
        }

        private static Rect GetScreenRect(Vector2 a, Vector2 b)
        {
            float xMin = Mathf.Min(a.x, b.x);
            float yMin = Mathf.Min(a.y, b.y);
            float width = Mathf.Abs(a.x - b.x);
            float height = Mathf.Abs(a.y - b.y);
            return new Rect(xMin, yMin, width, height);
        }

        private static void CollectCandidates(Rect screenRect)
        {
            _candidates.Clear();
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;

            Dictionary<Unit, UnitMapIcon> icons;
            try { icons = MapAccess.UnitIcons(map); }
            catch { return; }
            if (icons == null) return;

            // Obey the game's own TargetListSelector filter (FRIENDLY/ENEMY/AIR/MSL/GND/BLD/SHP/unit types)
            var targetSelector = SceneSingleton<TargetListSelector>.i;

            foreach (var kv in icons)
            {
                Unit unit = kv.Key;
                UnitMapIcon icon = kv.Value;
                if (unit == null || unit.disabled || icon == null || !icon.gameObject.activeInHierarchy)
                    continue;

                Vector3 pos = icon.transform.position;
                if (!screenRect.Contains(new Vector2(pos.x, pos.y)))
                    continue;

                if (targetSelector != null && targetSelector.CheckExclusions(unit))
                    continue;

                _candidates.Add(unit);
            }
        }

        private static void CommitSelection()
        {
            var map = SceneSingleton<DynamicMap>.i;
            if (map == null) return;

            var hud = SceneSingleton<CombatHUD>.i;
            bool inAircraft = hud != null && hud.aircraft != null;

            bool additive = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!additive)
            {
                if (inAircraft)
                    hud.DeselectAll();

                // Use UnselectAll() instead of DeselectAllIcons() so onAllDeselected fires
                // and TargetListSelector clears its list rows cleanly.
                map.UnselectAll();
            }

            Dictionary<Unit, UnitMapIcon> icons = null;
            if (inAircraft)
            {
                try { icons = MapAccess.UnitIcons(map); }
                catch { icons = null; }
            }

            for (int i = 0; i < _candidates.Count; i++)
            {
                Unit u = _candidates[i];
                if (u == null || u.disabled) continue;

                if (inAircraft)
                {
                    // Route through CombatHUD so CombatHUD.targetList and weaponManager stay in sync.
                    // Without this, CLEAR TARGETS and TGT faction/unit filters silently no-op
                    // when CombatHUD.targetList.Count == 0.
                    hud.SelectUnit(u);

                    // CombatHUD.SelectUnit skips DynamicMap.SelectIcon when a HUD marker already exists.
                    if (icons != null && icons.TryGetValue(u, out UnitMapIcon icon) && icon != null && !map.selectedIcons.Contains(icon))
                        map.SelectIcon(u);
                }
                else
                {
                    map.SelectIcon(u);
                }
            }

            if (_candidates.Count > 0)
                TacticalMapApi.NotifyRegionSelected(_candidates.ToArray());
        }

        public static void DrawOverlay()
        {
            if (!_dragging || !DynamicMap.mapMaximized) return;
            EnsureResources();

            float x1 = _startScreen.x;
            float y1 = Screen.height - _startScreen.y;
            float x2 = _currentScreen.x;
            float y2 = Screen.height - _currentScreen.y;

            Rect guiRect = new Rect(
                Mathf.Min(x1, x2),
                Mathf.Min(y1, y2),
                Mathf.Abs(x2 - x1),
                Mathf.Abs(y2 - y1));

            Color prev = GUI.color;
            GUI.color = new Color(0.28f, 0.85f, 0.56f, 0.14f);
            GUI.DrawTexture(guiRect, _whiteTex);

            Color border = new Color(0.45f, 0.98f, 0.68f, 0.95f);
            DrawBorder(guiRect, 1.5f, border);

            float bl = Mathf.Min(14f, Mathf.Min(guiRect.width, guiRect.height) * 0.35f);
            if (bl > 3f)
                DrawCornerBrackets(guiRect, bl, 2.5f, new Color(0.85f, 1.0f, 0.88f, 1.0f));

            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                Dictionary<Unit, UnitMapIcon> icons = MapAccess.UnitIcons(map);
                if (icons != null)
                {
                    for (int i = 0; i < _candidates.Count; i++)
                    {
                        if (icons.TryGetValue(_candidates[i], out UnitMapIcon icon) && icon != null)
                        {
                            Vector3 p = icon.transform.position;
                            Rect marker = new Rect(p.x - 10f, (Screen.height - p.y) - 10f, 20f, 20f);
                            DrawBorder(marker, 1.5f, new Color(0.98f, 0.86f, 0.25f, 0.95f));
                        }
                    }
                }
            }

            string text = $"SEL: {_candidates.Count}";
            Rect badge = new Rect(guiRect.x, Mathf.Max(4f, guiRect.y - 22f), 84f, 19f);
            GUI.color = new Color(0.05f, 0.08f, 0.07f, 0.88f);
            GUI.DrawTexture(badge, _whiteTex);
            DrawBorder(badge, 1f, border);
            GUI.color = Color.white;
            GUI.Label(badge, text, _labelStyle);

            GUI.color = prev;
        }

        private static void DrawBorder(Rect r, float thickness, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, thickness), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thickness, r.width, thickness), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, r.height), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.y, thickness, r.height), _whiteTex);
        }

        private static void DrawCornerBrackets(Rect r, float len, float t, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x - 1, r.y - 1, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - len + 1, r.y - 1, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t + 1, r.y - 1, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.x - 1, r.yMax - t + 1, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.x - 1, r.yMax - len + 1, t, len), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - len + 1, r.yMax - t + 1, len, t), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t + 1, r.yMax - len + 1, t, len), _whiteTex);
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
            Cancel();
            if (_whiteTex != null)
            {
                Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
        }
    }
}
