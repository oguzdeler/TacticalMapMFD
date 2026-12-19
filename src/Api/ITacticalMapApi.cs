using System;
using System.Collections.Generic;
using UnityEngine;

namespace TacticalMapMFD.Api
{
    /// <summary>
    /// Describes an optional button registered onto the Tactical Map MFD bezel by a third-party mod.
    /// </summary>
    public sealed class MfdButtonRegistration
    {
        /// <summary>Unique ID (recommended format: "mod.guid.button_name").</summary>
        public string Id;

        /// <summary>Short uppercase aviation label displayed on the bezel button (e.g. "AP", "WMC").</summary>
        public string Label;

        /// <summary>Optional tooltip text describing the button's action.</summary>
        public string Tooltip;

        /// <summary>Optional sort priority (lower values appear earlier; built-in tabs use 0–99).</summary>
        public int Priority = 200;

        /// <summary>Callback invoked when the user clicks the bezel button.</summary>
        public Action OnClick;

        /// <summary>Optional predicate returning true when the button should render in an active/lit state.</summary>
        public Func<bool> IsActive;

        /// <summary>Optional predicate returning false to temporarily hide this button.</summary>
        public Func<bool> IsVisible;
    }

    /// <summary>
    /// Describes a full custom MFD page (drawer view) registered by a third-party mod.
    /// Allows external mods such as an Autopilot to host native-feeling cockpit UI pages
    /// inside the Tactical Map MFD without a hard dependency.
    /// </summary>
    public sealed class MfdPageRegistration
    {
        /// <summary>Unique page ID (recommended format: "mod.guid.page_name").</summary>
        public string Id;

        /// <summary>Short bezel tab label (e.g. "AP", "NAV+").</summary>
        public string TabLabel;

        /// <summary>Header title displayed at the top of the drawer when active.</summary>
        public string Title;

        /// <summary>Optional sort priority (lower values appear earlier; built-in tabs use 0–99).</summary>
        public int Priority = 200;

        /// <summary>
        /// Called once when the page container RectTransform is created.
        /// Attach Unity UI elements under the supplied container RectTransform.
        /// </summary>
        public Action<RectTransform> OnBuild;

        /// <summary>Called while this page is visible (throttled ~5 Hz for display refreshes, or on open).</summary>
        public Action OnRefresh;

        /// <summary>Called when the page becomes active/shown.</summary>
        public Action OnShow;

        /// <summary>Called when the page is hidden or closed.</summary>
        public Action OnHide;
    }

    /// <summary>
    /// Optional listener for Tactical Map MFD interaction events.
    /// </summary>
    public interface IMfdMapListener
    {
        void OnBaseSelected(Airbase airbase);
        void OnUnitSelected(Unit unit);
        void OnRegionSelected(IReadOnlyList<Unit> units);
    }

    /// <summary>
    /// Helper for checking which interaction mode currently owns pointer input on the maximized map.
    /// </summary>
    public enum MapInteractionMode
    {
        Normal,
        BaseSelection,
        RegionSelect,
        UiControl
    }
}
