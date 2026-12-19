using System;
using TacticalMapMFD.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TacticalMapMFD.UI
{
    /// <summary>
    /// Tracks pointer presence over MFD UI elements so clicks and drags do not bleed through
    /// into DynamicMap unit targeting or map panning.
    /// </summary>
    internal sealed class MfdPointerShield : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private static int _hoverCount;

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hoverCount++;
            MapInputRouter.PointerOverMfdUi = _hoverCount > 0;
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hoverCount = Mathf.Max(0, _hoverCount - 1);
            MapInputRouter.PointerOverMfdUi = _hoverCount > 0;
        }

        private void OnDisable()
        {
            if (_hoverCount > 0)
            {
                _hoverCount = 0;
                MapInputRouter.PointerOverMfdUi = false;
            }
        }

        public static void Reset()
        {
            _hoverCount = 0;
            MapInputRouter.PointerOverMfdUi = false;
        }
    }

    internal static class MfdUi
    {
        private static TMP_FontAsset _cachedFont;

        public static TMP_FontAsset GetFont()
        {
            if (_cachedFont != null) return _cachedFont;
            var map = SceneSingleton<DynamicMap>.i;
            if (map != null)
            {
                var tmp = map.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null && tmp.font != null)
                {
                    _cachedFont = tmp.font;
                    return _cachedFont;
                }
            }
            return TMP_Settings.defaultFontAsset;
        }

        public static RectTransform Rect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        public static RectTransform Place(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        public static void Fill(RectTransform rt, float margin = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(margin, margin);
            rt.offsetMax = new Vector2(-margin, -margin);
        }

        public static Image Panel(string name, Transform parent, Color bg, bool addBorder = true, bool shieldPointer = false)
        {
            RectTransform rt = Rect(name, parent);
            Image img = rt.gameObject.AddComponent<Image>();
            img.color = bg;
            img.raycastTarget = shieldPointer;
            if (shieldPointer)
                rt.gameObject.AddComponent<MfdPointerShield>();
            if (addBorder)
            {
                var outline = rt.gameObject.AddComponent<Outline>();
                outline.effectColor = MfdTheme.BorderDim;
                outline.effectDistance = new Vector2(1f, -1f);
            }
            return img;
        }

        public static TextMeshProUGUI Label(string name, Transform parent, string text, float fontSize, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, FontStyles style = FontStyles.Normal)
        {
            RectTransform rt = Rect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            var font = GetFont();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.raycastTarget = false;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            return tmp;
        }

        public static void SetText(TextMeshProUGUI tmp, string value)
        {
            if (tmp != null && tmp.text != value)
                tmp.text = value;
        }

        public sealed class BezelButton
        {
            public RectTransform Rect;
            public Image Bg;
            public Outline Border;
            public TextMeshProUGUI Label;
            public Button Button;

            public void SetActive(bool active)
            {
                if (Bg != null) Bg.color = active ? MfdTheme.ButtonOnBg : MfdTheme.ButtonOffBg;
                if (Border != null) Border.effectColor = active ? MfdTheme.BorderActive : MfdTheme.BorderDim;
                if (Label != null) Label.color = active ? MfdTheme.InkBright : MfdTheme.Ink;
            }

            public void SetState(string text, bool active, Color? activeColor = null)
            {
                SetText(Label, text);
                if (Bg != null) Bg.color = active ? (activeColor ?? MfdTheme.ButtonOnBg) : MfdTheme.ButtonOffBg;
                if (Border != null) Border.effectColor = active ? MfdTheme.BorderActive : MfdTheme.BorderDim;
                if (Label != null) Label.color = active ? MfdTheme.InkBright : MfdTheme.InkDim;
            }
        }

        public static BezelButton CreateButton(string name, Transform parent, string text, float fontSize, Action onClick)
        {
            Image bg = Panel(name, parent, MfdTheme.ButtonOffBg, addBorder: true, shieldPointer: false);
            bg.raycastTarget = true;
            var btn = bg.gameObject.AddComponent<Button>();
            btn.targetGraphic = bg;
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.25f, 1.35f, 1.28f, 1f);
            colors.pressedColor = new Color(0.85f, 1.0f, 0.90f, 1f);
            colors.fadeDuration = 0.06f;
            btn.colors = colors;
            if (onClick != null) btn.onClick.AddListener(() => onClick());

            var txt = Label("Label", bg.transform, text, fontSize, MfdTheme.Ink, TextAlignmentOptions.Center, FontStyles.Bold);
            Fill(txt.rectTransform, 4f);

            return new BezelButton
            {
                Rect = bg.rectTransform,
                Bg = bg,
                Border = bg.GetComponent<Outline>(),
                Label = txt,
                Button = btn
            };
        }

        public static void AddVerticalLayout(GameObject go, float spacing = 4f, RectOffset padding = null)
        {
            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding ?? new RectOffset(8, 8, 8, 8);
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
        }

        public static void AddHorizontalLayout(GameObject go, float spacing = 6f, RectOffset padding = null)
        {
            var layout = go.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.padding = padding ?? new RectOffset(8, 8, 4, 4);
            layout.childAlignment = TextAnchor.MiddleLeft;
            layout.childControlWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
        }

        public static LayoutElement EnsureHeight(GameObject go, float height)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            le.minHeight = height;
            return le;
        }

        public static LayoutElement EnsureWidth(GameObject go, float width)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.preferredWidth = width;
            le.minWidth = width;
            return le;
        }
    }
}
