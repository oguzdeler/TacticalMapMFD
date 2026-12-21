using UnityEngine;
using UnityEngine.EventSystems;

namespace TacticalMapMFD.UI
{
    /// <summary>
    /// Native-styled delayed hover tooltip (1.0s hover delay, disappears on exit or disable).
    /// Attach to any modded button via <see cref="MfdTooltip.Attach"/>.
    /// </summary>
    internal sealed class MfdTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public string Text;
        private bool _hovering;
        private float _enterTime;

        public void OnPointerEnter(PointerEventData eventData)
        {
            _hovering = true;
            _enterTime = Time.unscaledTime;
            MfdTooltip.SetCandidate(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            _hovering = false;
            MfdTooltip.Clear(this);
        }

        private void OnDisable()
        {
            _hovering = false;
            MfdTooltip.Clear(this);
        }

        public bool IsReadyToShow => _hovering && !string.IsNullOrEmpty(Text) && (Time.unscaledTime - _enterTime >= MfdTooltip.HoverDelaySeconds);
    }

    internal static class MfdTooltip
    {
        public const float HoverDelaySeconds = 1.0f;

        private static MfdTooltipTrigger _active;
        private static Texture2D _whiteTex;
        private static GUIStyle _style;
        private static GUIContent _content = new GUIContent();

        public static void Attach(GameObject go, string text)
        {
            if (go == null || string.IsNullOrEmpty(text)) return;
            var trig = go.GetComponent<MfdTooltipTrigger>() ?? go.AddComponent<MfdTooltipTrigger>();
            trig.Text = text;
        }

        internal static void SetCandidate(MfdTooltipTrigger trigger)
        {
            _active = trigger;
        }

        internal static void Clear(MfdTooltipTrigger trigger)
        {
            if (_active == trigger)
                _active = null;
        }

        public static void DrawOverlay()
        {
            if (_active == null || !_active.IsReadyToShow) return;
            EnsureResources();

            _content.text = _active.Text;
            float padX = 10f;
            float padY = 8f;
            float maxTextW = 320f;
            Vector2 rawSize = _style.CalcSize(_content);
            float textW = Mathf.Min(rawSize.x + 4f, maxTextW);
            float textH = _style.CalcHeight(_content, textW);
            float w = textW + padX * 2f;
            float h = Mathf.Max(26f, textH + padY * 2f);

            Vector2 mouse = Input.mousePosition;
            float x = mouse.x + 14f;
            float y = (Screen.height - mouse.y) + 18f;
            if (x + w > Screen.width - 8f) x = mouse.x - w - 10f;
            if (y + h > Screen.height - 8f) y = (Screen.height - mouse.y) - h - 10f;
            x = Mathf.Max(8f, x);
            y = Mathf.Max(8f, y);

            Rect r = new Rect(x, y, w, h);
            Color prev = GUI.color;

            // Dark navy-charcoal fill matching vanilla panels
            GUI.color = new Color(0.035f, 0.062f, 0.082f, 0.95f);
            GUI.DrawTexture(r, _whiteTex);

            // Crisp green hollow border
            Color border = new Color(0.32f, 0.92f, 0.50f, 0.85f);
            GUI.color = border;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1.5f), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1.5f, r.width, 1.5f), _whiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, 1.5f, r.height), _whiteTex);
            GUI.DrawTexture(new Rect(r.xMax - 1.5f, r.y, 1.5f, r.height), _whiteTex);

            GUI.color = Color.white;
            GUI.Label(new Rect(r.x + padX, r.y + padY, w - padX * 2f, h - padY * 2f), _content, _style);
            GUI.color = prev;
        }

        private static void EnsureResources()
        {
            if (_whiteTex == null)
            {
                _whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _whiteTex.SetPixel(0, 0, Color.white);
                _whiteTex.Apply();
            }
            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Normal,
                    wordWrap = true,
                    alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(0, 0, 0, 0),
                    normal = { textColor = new Color(0.84f, 0.98f, 0.88f, 1f) }
                };
            }
        }

        public static void Cleanup()
        {
            _active = null;
            if (_whiteTex != null)
            {
                Object.Destroy(_whiteTex);
                _whiteTex = null;
            }
        }
    }
}
