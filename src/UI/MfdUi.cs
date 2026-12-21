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

        /// <summary>
        /// Configures a cloned PALA MFDScreen displayPanel identically to the live TGT/WPN panels:
        /// matches TGT size, vertically centers, disables leftover PALA scripts, clears children,
        /// applies frosted backdrop, and attaches MfdPointerShield to block map click-through.
        /// </summary>
        public static bool PrepareNativePanel(MFDScreen clonedScreen, out RectTransform dp, out Vector2 size)
        {
            dp = null;
            size = new Vector2(340f, 380f);
            if (clonedScreen == null || clonedScreen.displayPanel == null) return false;
            dp = clonedScreen.displayPanel.transform as RectTransform;
            if (dp == null) return false;

            var tgt = SceneSingleton<TargetListSelector>.i;
            if (tgt != null && tgt.screen != null && tgt.screen.displayPanel != null)
            {
                var rt = tgt.screen.displayPanel.transform as RectTransform;
                if (rt != null && rt.rect.width > 120f && rt.rect.height > 120f)
                    size = new Vector2(rt.rect.width, rt.rect.height);
            }

            dp.localScale = Vector3.one;
            dp.anchorMin = new Vector2(dp.anchorMin.x, 0.5f);
            dp.anchorMax = new Vector2(dp.anchorMax.x, 0.5f);
            dp.pivot = new Vector2(dp.pivot.x, 0.5f);
            dp.anchoredPosition = new Vector2(dp.anchoredPosition.x, 0f);
            dp.sizeDelta = size;

            foreach (var mb in clonedScreen.displayPanel.GetComponents<MonoBehaviour>())
            {
                if (mb != null && mb != clonedScreen && !(mb is Graphic))
                    mb.enabled = false;
            }

            for (int i = dp.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(dp.GetChild(i).gameObject);

            MfdTheme.ApplySmoothPanelBackdrop(dp);
            if (dp.GetComponent<MfdPointerShield>() == null)
                dp.gameObject.AddComponent<MfdPointerShield>();
            return true;
        }

        public static void AddDivider(RectTransform dp, string name, float yTopOffset, float width)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = dp.gameObject.layer;
            go.transform.SetParent(dp, false);
            var img = go.AddComponent<Image>();
            img.color = MfdTheme.DividerLine;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, yTopOffset);
            rt.sizeDelta = new Vector2(width, 1.5f);
        }

        /// <summary>
        /// Draws a vanilla-style green hollow rectangular section box (matching MAP OPTIONS / TGT).
        /// </summary>
        public static RectTransform AddSectionBox(RectTransform parent, string name, float x, float yTop, float width, float height)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, yTop);
            rt.sizeDelta = new Vector2(width, height);

            var bg = go.AddComponent<Image>();
            bg.sprite = MfdTheme.ButtonFillSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color(0.04f, 0.07f, 0.09f, 0.35f);
            bg.raycastTarget = false;

            var frameGo = new GameObject("Border", typeof(RectTransform));
            frameGo.layer = go.layer;
            frameGo.transform.SetParent(go.transform, false);
            var frt = (RectTransform)frameGo.transform;
            frt.anchorMin = Vector2.zero;
            frt.anchorMax = Vector2.one;
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            var fImg = frameGo.AddComponent<Image>();
            fImg.sprite = MfdTheme.ButtonFrameSprite;
            fImg.type = Image.Type.Sliced;
            fImg.color = MfdTheme.SoftenBorder(new Color(0.28f, 0.90f, 0.45f, 1f), 0.72f);
            fImg.raycastTarget = false;
            return rt;
        }

        public static TextMeshProUGUI NativeLabel(Transform parent, string name, string text, float fontSize, FontStyles style, TextAlignmentOptions align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            var spec = MfdTheme.Panel.SectionLabelText;
            if (spec?.Font != null) tmp.font = spec.Font;
            if (spec?.FontMaterial != null) tmp.fontSharedMaterial = spec.FontMaterial;
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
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
