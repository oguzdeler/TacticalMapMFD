using System;
using System.Collections.Generic;
using UnityEngine;

namespace TacticalMapMFD.Api
{
    /// <summary>
    /// Event payload emitted by JSON-driven MFD form elements for onDraw, onClick, and onChange callbacks.
    /// </summary>
    public readonly struct MfdFormEvent
    {
        public readonly string FormId;
        public readonly string ElementId;
        public readonly string EventType;   // "onDraw" | "onClick" | "onChange"
        public readonly string EventName;   // declared inside JSON (e.g. "on_laser_click")
        public readonly string Value;
        public readonly string Payload;

        public MfdFormEvent(string formId, string elementId, string eventType, string eventName, string value, string payload)
        {
            FormId = formId ?? "";
            ElementId = elementId ?? "";
            EventType = eventType ?? "";
            EventName = eventName ?? "";
            Value = value ?? "";
            Payload = payload ?? "";
        }

        public override string ToString()
        {
            return $"{EventType}:{EventName} ({FormId}.{ElementId} = {Value})";
        }
    }

    /// <summary>
    /// Lightweight, versioned registration API for third-party Nuclear Option mods.
    /// External mods may call these static methods via direct soft-reference or reflection
    /// without creating a hard dependency. All third-party callbacks are exception-isolated.
    /// </summary>
    public static class TacticalMapApi
    {
        public const int ApiVersion = 2;

        private static readonly List<MfdButtonRegistration> Buttons = new List<MfdButtonRegistration>();
        private static readonly List<MfdPageRegistration> Pages = new List<MfdPageRegistration>();
        private static readonly List<(string id, Action draw)> Overlays = new List<(string, Action)>();
        private static readonly List<IMfdMapListener> Listeners = new List<IMfdMapListener>();
        private static readonly HashSet<string> FailedIds = new HashSet<string>();

        public static event Action OnRegistrationsChanged;

        /// <summary>
        /// Fired whenever any control on a JSON-driven modular MFD form changes or is pressed.
        /// Parameters: (formId, fieldId, value).
        /// </summary>
        public static event Action<string, string, string> OnFormChanged;

        /// <summary>
        /// Rich JSON form event fired for onDraw, onClick, and onChange declarations inside JSON.
        /// </summary>
        public static event Action<MfdFormEvent> OnFormEvent;

        public static IReadOnlyList<MfdButtonRegistration> RegisteredButtons => Buttons;
        public static IReadOnlyList<MfdPageRegistration> RegisteredPages => Pages;

        /// <summary>
        /// Draws a JSON form definition directly into the specified container (or resolves its
        /// JSON "target" panel if container is null). Returns true if rendering succeeded.
        /// </summary>
        public static bool DrawFormFromJson(string json, RectTransform targetContainer = null)
        {
            if (string.IsNullOrWhiteSpace(json)) return false;
            return UI.MfdMapShell.RenderJsonIntoContainer(targetContainer, json);
        }

        /// <summary>
        /// Register a full MFD page drawn automatically from a JSON form definition.
        /// Watch <see cref="OnFormEvent"/> or <see cref="OnFormChanged"/> for callbacks.
        /// </summary>
        public static bool RegisterJsonPage(string id, string tabLabel, string jsonForm, int priority = 200)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(tabLabel) || string.IsNullOrWhiteSpace(jsonForm))
                return false;

            return RegisterPage(new MfdPageRegistration
            {
                Id = id,
                TabLabel = tabLabel,
                Title = tabLabel,
                Priority = priority,
                OnBuild = root => UI.MfdMapShell.RenderJsonIntoContainer(root, jsonForm)
            });
        }

        public static bool RegisterButton(MfdButtonRegistration registration)
        {
            if (registration == null || string.IsNullOrWhiteSpace(registration.Id) || string.IsNullOrWhiteSpace(registration.Label))
                return false;

            UnregisterButton(registration.Id);
            Buttons.Add(registration);
            Buttons.Sort((a, b) => a.Priority.CompareTo(b.Priority));
            FailedIds.Remove(registration.Id);
            NotifyChanged();
            return true;
        }

        public static bool UnregisterButton(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            int removed = Buttons.RemoveAll(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) { FailedIds.Remove(id); NotifyChanged(); return true; }
            return false;
        }

        public static bool RegisterPage(MfdPageRegistration registration)
        {
            if (registration == null || string.IsNullOrWhiteSpace(registration.Id) || string.IsNullOrWhiteSpace(registration.TabLabel))
                return false;

            UnregisterPage(registration.Id);
            Pages.Add(registration);
            Pages.Sort((a, b) => a.Priority.CompareTo(b.Priority));
            FailedIds.Remove(registration.Id);
            NotifyChanged();
            return true;
        }

        public static bool UnregisterPage(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            int removed = Pages.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0) { FailedIds.Remove(id); NotifyChanged(); return true; }
            return false;
        }

        public static bool RegisterOverlay(string id, Action drawCallback)
        {
            if (string.IsNullOrWhiteSpace(id) || drawCallback == null) return false;
            UnregisterOverlay(id);
            Overlays.Add((id, drawCallback));
            FailedIds.Remove(id);
            return true;
        }

        public static bool UnregisterOverlay(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return false;
            return Overlays.RemoveAll(o => string.Equals(o.id, id, StringComparison.OrdinalIgnoreCase)) > 0;
        }

        public static void RegisterListener(IMfdMapListener listener)
        {
            if (listener == null || Listeners.Contains(listener)) return;
            Listeners.Add(listener);
        }

        public static void UnregisterListener(IMfdMapListener listener)
        {
            if (listener == null) return;
            Listeners.Remove(listener);
        }

        public static bool HasPage(string id) => Pages.Exists(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        public static bool HasButton(string id) => Buttons.Exists(b => string.Equals(b.Id, id, StringComparison.OrdinalIgnoreCase));
        public static void OpenPage(string pageId) => UI.MfdMapShell.OpenPageById(pageId);

        internal static void NotifyFormEvent(string formId, string elementId, string eventType, string eventName, string value, string payload = "")
        {
            var evt = new MfdFormEvent(formId, elementId, eventType, eventName, value, payload);
            if (eventType != "onDraw")
                Plugin.Log?.LogInfo($"[FORM] {evt}");

            try { OnFormEvent?.Invoke(evt); }
            catch (Exception ex) { Plugin.Log?.LogError($"[API] OnFormEvent listener threw: {ex.Message}"); }

            if (eventType == "onClick" || eventType == "onChange")
                NotifyFormChanged(formId, elementId, value);
        }

        internal static void NotifyFormChanged(string formId, string fieldId, string value)
        {
            try { OnFormChanged?.Invoke(formId, fieldId, value); }
            catch (Exception ex) { Plugin.Log?.LogError($"[API] OnFormChanged listener threw: {ex.Message}"); }
        }

        internal static void InvokeOverlayDraw()
        {
            if (!DynamicMap.mapMaximized || Overlays.Count == 0) return;
            for (int i = 0; i < Overlays.Count; i++)
            {
                var (id, draw) = Overlays[i];
                if (FailedIds.Contains("ov:" + id)) continue;
                try { draw?.Invoke(); }
                catch (Exception ex)
                {
                    FailedIds.Add("ov:" + id);
                    Plugin.Log?.LogError($"[API] Overlay '{id}' threw and was isolated: {ex.Message}");
                }
            }
        }

        internal static void NotifyBaseSelected(Airbase airbase)
        {
            for (int i = 0; i < Listeners.Count; i++)
            {
                try { Listeners[i]?.OnBaseSelected(airbase); }
                catch (Exception ex) { LogOnce("lst_base:" + i, ex); }
            }
        }

        internal static void NotifyUnitSelected(Unit unit)
        {
            for (int i = 0; i < Listeners.Count; i++)
            {
                try { Listeners[i]?.OnUnitSelected(unit); }
                catch (Exception ex) { LogOnce("lst_unit:" + i, ex); }
            }
        }

        internal static void NotifyRegionSelected(IReadOnlyList<Unit> units)
        {
            for (int i = 0; i < Listeners.Count; i++)
            {
                try { Listeners[i]?.OnRegionSelected(units); }
                catch (Exception ex) { LogOnce("lst_reg:" + i, ex); }
            }
        }

        internal static void SafeCall(string tag, Action action)
        {
            if (action == null || FailedIds.Contains(tag)) return;
            try { action(); }
            catch (Exception ex)
            {
                FailedIds.Add(tag);
                Plugin.Log?.LogError($"[API] Callback '{tag}' threw and was isolated: {ex.Message}");
            }
        }

        private static void NotifyChanged()
        {
            try { OnRegistrationsChanged?.Invoke(); }
            catch (Exception ex) { Plugin.Log?.LogError($"[API] OnRegistrationsChanged error: {ex.Message}"); }
        }

        private static void LogOnce(string key, Exception ex)
        {
            if (!FailedIds.Add(key)) return;
            Plugin.Log?.LogError($"[API] Listener threw ({key}): {ex.Message}");
        }
    }
}
