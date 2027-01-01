using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TacticalMapMFD.Api;
using TacticalMapMFD.Core;
using TacticalMapMFD.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TacticalMapMFD.Features
{
    /// <summary>
    /// Lightweight cleaner attached to detached visual ordnance dummies spawned on jettison.
    /// Handles impact stop and automatic cleanup without any weapon guidance or warhead logic.
    /// </summary>
    internal sealed class DroppedOrdnanceCleaner : MonoBehaviour
    {
        private float _destroyAt;
        private bool _hitGround;

        public void Init(float maxLifetimeSeconds)
        {
            _destroyAt = Time.time + maxLifetimeSeconds;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_hitGround) return;
            _hitGround = true;
            _destroyAt = Mathf.Min(_destroyAt, Time.time + 3f);
        }

        private void Update()
        {
            if (Time.time >= _destroyAt)
                Destroy(gameObject);
        }
    }

    /// <summary>
    /// Native MFD 'WPN' bezel panel showing the player aircraft's loaded WeaponStations:
    ///   - Per-station SAVE / CLEAR target presets (auto-recalled on weapon switch, cleared on respawn/death).
    ///   - Custom weapon cycling order (UP/DOWN arrows) without modifying physical hardpoint order.
    ///   - Physical unguided JETTISON for external weapons (internal bay weapons are blocked; SP/host only).
    ///   - Steady wingtip DUMP FUEL toggle (yellow when active; excludes helicopters) with particle spray trails.
    /// </summary>
    internal static class WpnPanel
    {
        public const string PageId = "wpn";
        public const string TabLabel = "WPN";

        private const float FuelDumpFractionPerSecond = 0.005f; // 0.5% of total tank capacity per second

        private static readonly AccessTools.FieldRef<Weapon, Hardpoint> WeaponHardpointRef =
            AccessTools.FieldRefAccess<Weapon, Hardpoint>("hardpoint");
        private static readonly AccessTools.FieldRef<WeaponStation, int> WeaponIndexRef =
            AccessTools.FieldRefAccess<WeaponStation, int>("weaponIndex");
        private static readonly AccessTools.FieldRef<MountedMissile, BayDoor[]> MissileBayDoorsRef =
            AccessTools.FieldRefAccess<MountedMissile, BayDoor[]>("bayDoors");
        private static readonly FieldInfo OnStationChangedField =
            AccessTools.Field(typeof(WeaponManager), "OnStationChanged");

        private sealed class SavedPreset
        {
            public string WeaponKey;
            public readonly List<Unit> Targets = new List<Unit>();
        }

        private sealed class StationRowUi
        {
            public byte StationNumber;
            public string WeaponKey;
            public GameObject Root;
            public Image BorderImg;
            public TextMeshProUGUI TitleTmp;
            public TextMeshProUGUI MetaTmp;
            public Button UpBtn;
            public Image UpFrame;
            public TextMeshProUGUI UpLabel;
            public Button DownBtn;
            public Image DownFrame;
            public TextMeshProUGUI DownLabel;
            public Button SaveBtn;
            public Image SaveFrame;
            public TextMeshProUGUI SaveLabel;
            public Button ClearBtn;
            public Image ClearFrame;
            public TextMeshProUGUI ClearLabel;
            public Button SkipBtn;
            public Image SkipFrame;
            public TextMeshProUGUI SkipLabel;
            public Button JettisonBtn;
            public Image JettisonFrame;
            public TextMeshProUGUI JettisonLabel;
        }

        private static MFDScreen _screen;
        private static RectTransform _listContent;
        private static TextMeshProUGUI _statusTmp;
        private static TextMeshProUGUI _emptyTmp;

        // Fuel dump UI & runtime state
        private static Button _dumpFuelBtn;
        private static Image _dumpFuelFrame;
        private static TextMeshProUGUI _dumpFuelLabel;
        private static bool _dumpFuelActive;
        private static bool _isHelicopter;
        private static GameObject _fuelDumpFxRoot;
        private static ParticleSystem _leftTipPs;
        private static ParticleSystem _rightTipPs;
        private static Material _fuelMistMat;
        private static Texture2D _fuelMistTex;

        private static Aircraft _trackedAircraft;
        private static WeaponManager _subscribedWm;
        private static int _lastActiveStation = -1;
        private static string _lastSignature = "";
        private static float _nextRefreshTime;

        private static readonly Dictionary<byte, SavedPreset> _savedPresets = new Dictionary<byte, SavedPreset>();
        private static readonly List<byte> _customOrder = new List<byte>();
        private static readonly HashSet<byte> _skippedStations = new HashSet<byte>();
        private static readonly Dictionary<Hardpoint, WeaponMount> _jettisonedPods = new Dictionary<Hardpoint, WeaponMount>();
        private static bool _hasCustomOrder;
        private static readonly List<StationRowUi> _rows = new List<StationRowUi>();

        private static readonly Color ActiveGreen = new Color(0.45f, 0.92f, 0.56f, 1f);
        private static readonly Color PassiveGray = new Color(0.55f, 0.62f, 0.58f, 0.9f);
        private static readonly Color WarnAmber = new Color(0.95f, 0.78f, 0.30f, 1f);
        private static readonly Color FuelYellow = new Color(0.98f, 0.86f, 0.22f, 1f);

        public static void BuildPanel(MFDScreen clonedScreen)
        {
            if (clonedScreen == null || clonedScreen.displayPanel == null) return;
            _screen = clonedScreen;

            var dp = clonedScreen.displayPanel.transform as RectTransform;
            if (dp == null) return;

            Vector2 tgtSize = GetTgtPanelSize();
            dp.localScale = Vector3.one;
            dp.anchorMin = new Vector2(dp.anchorMin.x, 0.5f);
            dp.anchorMax = new Vector2(dp.anchorMax.x, 0.5f);
            dp.pivot = new Vector2(dp.pivot.x, 0.5f);
            dp.anchoredPosition = new Vector2(dp.anchoredPosition.x, 0f);
            dp.sizeDelta = tgtSize;

            foreach (var mb in clonedScreen.displayPanel.GetComponents<MonoBehaviour>())
            {
                if (mb != null && mb != clonedScreen && !(mb is Graphic))
                    mb.enabled = false;
            }

            for (int i = dp.childCount - 1; i >= 0; i--)
                UnityEngine.Object.Destroy(dp.GetChild(i).gameObject);

            MfdTheme.ApplySmoothPanelBackdrop(dp);

            float w = tgtSize.x;
            float h = tgtSize.y;

            // Header title
            var title = CreateText(dp, "WpnTitle", "WEAPONS", 14f, FontStyles.Bold, TextAlignmentOptions.Center, ActiveGreen);
            PlaceTopCentered(title.rectTransform, 0f, -10f, w - 20f, 22f);

            // Subtitle / status line
            _statusTmp = CreateText(dp, "WpnStatus", "NO AIRCRAFT", 10f, FontStyles.Normal, TextAlignmentOptions.Center, PassiveGray);
            PlaceTopCentered(_statusTmp.rectTransform, 0f, -31f, w - 20f, 16f);

            // Thin divider line
            var divGo = new GameObject("WpnDivider", typeof(RectTransform));
            divGo.layer = dp.gameObject.layer;
            divGo.transform.SetParent(dp, false);
            var divImg = divGo.AddComponent<Image>();
            divImg.color = MfdTheme.DividerLine;
            divImg.raycastTarget = false;
            PlaceTopCentered(divImg.rectTransform, 0f, -50f, w - 24f, 1.5f);

            // Bottom DUMP FUEL toggle bar (yellow when enabled, matches vanilla yellow button style)
            float bottomBarH = 42f;
            var bottomDivGo = new GameObject("WpnBottomDivider", typeof(RectTransform));
            bottomDivGo.layer = dp.gameObject.layer;
            bottomDivGo.transform.SetParent(dp, false);
            var bDivImg = bottomDivGo.AddComponent<Image>();
            bDivImg.color = MfdTheme.DividerLine;
            bDivImg.raycastTarget = false;
            var bDivRt = bDivImg.rectTransform;
            bDivRt.anchorMin = new Vector2(0.5f, 0f);
            bDivRt.anchorMax = new Vector2(0.5f, 0f);
            bDivRt.pivot = new Vector2(0.5f, 0f);
            bDivRt.anchoredPosition = new Vector2(0f, bottomBarH + 4f);
            bDivRt.sizeDelta = new Vector2(w - 24f, 1.5f);

            var dumpStyle = MfdTheme.GetControl("reset_filter");
            _dumpFuelBtn = MfdJsonFormRenderer.CreatePresetButton(dp, "DumpFuelBtn", "DUMP FUEL", dumpStyle, false, out _dumpFuelFrame, out _dumpFuelLabel);
            var dfRt = (RectTransform)_dumpFuelBtn.transform;
            dfRt.anchorMin = new Vector2(0.5f, 0f);
            dfRt.anchorMax = new Vector2(0.5f, 0f);
            dfRt.pivot = new Vector2(0.5f, 0f);
            dfRt.anchoredPosition = new Vector2(0f, 10f);
            dfRt.sizeDelta = new Vector2(w - 24f, 28f);
            _dumpFuelBtn.onClick.AddListener(ToggleDumpFuel);

            // ScrollRect container for weapon station rows
            float listTop = 58f;
            float listBottom = bottomBarH + 12f;
            float listH = Mathf.Max(80f, h - listTop - listBottom);

            var scrollGo = new GameObject("WpnScroll", typeof(RectTransform));
            scrollGo.layer = dp.gameObject.layer;
            scrollGo.transform.SetParent(dp, false);
            var scrollRt = (RectTransform)scrollGo.transform;
            scrollRt.anchorMin = new Vector2(0f, 0f);
            scrollRt.anchorMax = new Vector2(1f, 1f);
            scrollRt.offsetMin = new Vector2(8f, listBottom);
            scrollRt.offsetMax = new Vector2(-8f, -listTop);

            var scrollBg = scrollGo.AddComponent<Image>();
            scrollBg.color = new Color(0f, 0f, 0f, 0.01f);
            scrollBg.raycastTarget = true;

            var viewportGo = new GameObject("Viewport", typeof(RectTransform));
            viewportGo.layer = dp.gameObject.layer;
            viewportGo.transform.SetParent(scrollGo.transform, false);
            var vpRt = (RectTransform)viewportGo.transform;
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = Vector2.zero;
            viewportGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content", typeof(RectTransform));
            contentGo.layer = dp.gameObject.layer;
            contentGo.transform.SetParent(viewportGo.transform, false);
            _listContent = (RectTransform)contentGo.transform;
            _listContent.anchorMin = new Vector2(0f, 1f);
            _listContent.anchorMax = new Vector2(1f, 1f);
            _listContent.pivot = new Vector2(0.5f, 1f);
            _listContent.anchoredPosition = Vector2.zero;
            _listContent.sizeDelta = new Vector2(0f, listH);

            var vlg = contentGo.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(2, 2, 2, 4);
            vlg.spacing = 6f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scrollRect = scrollGo.AddComponent<ScrollRect>();
            scrollRect.viewport = vpRt;
            scrollRect.content = _listContent;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 28f;

            _emptyTmp = CreateText(viewportGo.transform, "WpnEmpty", "NO WEAPONS LOADED", 11f, FontStyles.Bold, TextAlignmentOptions.Center, PassiveGray);
            var ert = _emptyTmp.rectTransform;
            ert.anchorMin = Vector2.zero;
            ert.anchorMax = Vector2.one;
            ert.offsetMin = Vector2.zero;
            ert.offsetMax = Vector2.zero;
            _emptyTmp.gameObject.SetActive(false);

            _lastSignature = "";
            _nextRefreshTime = 0f;
            RefreshPanel(forceRebuild: true);

            Plugin.Log?.LogInfo($"[WPN] Built native WPN panel ({tgtSize.x:0}x{tgtSize.y:0}, matching TGT panel).");
        }

        public static void LateUpdate()
        {
            if (MfdMapShell.IsCorePanelOverridden("WPN")) return;
            var hud = SceneSingleton<CombatHUD>.i;
            Aircraft ac = hud != null ? hud.aircraft : null;

            // Detect aircraft change, respawn, or death and clear presets / order / fuel dump cleanly
            if (ac != _trackedAircraft || (ac != null && ac.disabled))
            {
                UnsubscribeWeaponManager();
                StopFuelDumpAndCleanupFx();
                _savedPresets.Clear();
                _customOrder.Clear();
                _skippedStations.Clear();
                _jettisonedPods.Clear();
                _hasCustomOrder = false;
                _lastActiveStation = -1;
                _lastSignature = "";
                _trackedAircraft = (ac != null && !ac.disabled) ? ac : null;
                _isHelicopter = DetectHelicopter(_trackedAircraft);
                SubscribeWeaponManager(_trackedAircraft);
                _nextRefreshTime = 0f;
            }

            // Active steady fuel dumping (runs even when WPN panel is closed)
            UpdateFuelDumping();

            // Detect active weapon station switch even while the WPN panel is closed
            if (_trackedAircraft != null && _trackedAircraft.weaponManager != null)
            {
                var cur = _trackedAircraft.weaponManager.currentWeaponStation;
                int curNum = cur != null ? cur.Number : -1;
                if (curNum != _lastActiveStation)
                {
                    int prev = _lastActiveStation;
                    _lastActiveStation = curNum;
                    if (prev >= 0 && curNum >= 0)
                        RecallTargetsForStation((byte)curNum);
                    _nextRefreshTime = 0f;
                }
            }

            if (_screen == null || _screen.displayPanel == null || !_screen.displayPanel.activeInHierarchy)
                return;

            if (Time.unscaledTime >= _nextRefreshTime)
            {
                _nextRefreshTime = Time.unscaledTime + 0.25f;
                RefreshPanel(forceRebuild: false);
            }
        }

        /// <summary>
        /// Called by WpnCycleOrderPatch on NextWeaponStation (+1) / PreviousWeaponStation (-1).
        /// Returns true if a custom order handled the switch.
        /// </summary>
        internal static bool TryCycleCustomOrder(WeaponManager wm, int direction)
        {
            if ((!_hasCustomOrder && _skippedStations.Count == 0) || wm == null || _trackedAircraft == null || wm != _trackedAircraft.weaponManager)
                return false;

            var stations = _trackedAircraft.weaponStations;
            if (stations == null || stations.Count <= 1)
                return false;

            SyncCustomOrderWithStations(stations);
            if (_customOrder.Count <= 1)
                return false;

            byte curNum = wm.currentWeaponStation != null ? wm.currentWeaponStation.Number : _customOrder[0];
            int idx = _customOrder.IndexOf(curNum);
            if (idx < 0) idx = 0;

            int count = _customOrder.Count;
            byte nextNum = curNum;
            bool found = false;
            for (int step = 1; step <= count; step++)
            {
                int candidateIdx = (idx + direction * step + count * 2) % count;
                byte candidateNum = _customOrder[candidateIdx];
                if (candidateNum >= stations.Count) continue;
                WeaponStation candSt = stations[candidateNum];
                if (candSt != null && candSt.Ammo > 0)
                    _skippedStations.Remove(candidateNum);
                if (!_skippedStations.Contains(candidateNum))
                {
                    nextNum = candidateNum;
                    found = true;
                    break;
                }
            }

            if (!found || nextNum == curNum)
                return true; // All other stations skipped — stay on current station safely

            wm.currentWeaponStation = stations[nextNum];
            _trackedAircraft.SetActiveStation(nextNum);
            if (SceneSingleton<CombatHUD>.i != null)
                SceneSingleton<CombatHUD>.i.ShowWeaponStation(wm.currentWeaponStation);

            try
            {
                var del = OnStationChangedField?.GetValue(wm) as Action;
                del?.Invoke();
            }
            catch { /* non-fatal */ }

            _lastActiveStation = nextNum;
            RecallTargetsForStation(nextNum);
            _nextRefreshTime = 0f;
            return true;
        }

        private static void SyncCustomOrderWithStations(List<WeaponStation> stations)
        {
            var valid = new HashSet<byte>();
            for (int i = 0; i < stations.Count; i++)
            {
                if (stations[i] != null)
                    valid.Add(stations[i].Number);
            }

            _customOrder.RemoveAll(n => !valid.Contains(n));
            for (int i = 0; i < stations.Count; i++)
            {
                if (stations[i] != null && !_customOrder.Contains(stations[i].Number))
                    _customOrder.Add(stations[i].Number);
            }
        }

        private static void MoveStationInOrder(byte stationNum, int delta)
        {
            if (_trackedAircraft == null || _trackedAircraft.weaponStations == null) return;
            SyncCustomOrderWithStations(_trackedAircraft.weaponStations);
            int idx = _customOrder.IndexOf(stationNum);
            if (idx < 0) return;

            int target = idx + delta;
            if (target < 0 || target >= _customOrder.Count) return;

            byte tmp = _customOrder[target];
            _customOrder[target] = _customOrder[idx];
            _customOrder[idx] = tmp;
            _hasCustomOrder = true;
            _lastSignature = "";
            _nextRefreshTime = 0f;
        }

        // ==================== FUEL DUMPING ====================

        private static bool DetectHelicopter(Aircraft ac)
        {
            if (ac == null) return false;
            return ac.GetComponentsInChildren<RotorShaft>(true).Length > 0
                || ac.GetComponentsInChildren<SwashRotor>(true).Length > 0;
        }

        private static void ToggleDumpFuel()
        {
            if (_trackedAircraft == null || _trackedAircraft.disabled) return;
            if (_isHelicopter)
            {
                ReportText("Fuel dump unavailable on helicopters");
                return;
            }
            if (!TacticalMapMFD.Core.MultiplayerGuard.CanUseFuelDump || !_trackedAircraft.IsServer)
            {
                ReportText("Fuel dump disabled in multiplayer");
                return;
            }

            if (!_dumpFuelActive)
            {
                if (_trackedAircraft.GetFuelLevel() <= 0.01f)
                {
                    ReportText("Fuel tanks empty");
                    return;
                }
                _dumpFuelActive = true;
                EnsureFuelDumpFx(_trackedAircraft);
                SetFuelDumpFxPlaying(true);
                ReportText("DUMP FUEL: ON");
            }
            else
            {
                _dumpFuelActive = false;
                SetFuelDumpFxPlaying(false);
                ReportText("DUMP FUEL: OFF");
            }

            _nextRefreshTime = 0f;
        }

        private static void UpdateFuelDumping()
        {
            if (!_dumpFuelActive) return;

            Aircraft ac = _trackedAircraft;
            if (ac == null || ac.disabled || _isHelicopter || !TacticalMapMFD.Core.MultiplayerGuard.CanUseFuelDump || !ac.IsServer)
            {
                StopFuelDumpAndCleanupFx();
                return;
            }

            if (GameplayUI.GameIsPaused)
            {
                SetFuelDumpFxPlaying(false);
                return;
            }

            float fuelRatio = ac.GetFuelLevel();
            if (fuelRatio <= 0.01f)
            {
                _dumpFuelActive = false;
                SetFuelDumpFxPlaying(false);
                ReportText("DUMP FUEL: OFF (reserve reached)");
                _nextRefreshTime = 0f;
                return;
            }

            EnsureFuelDumpFx(ac);
            SetFuelDumpFxPlaying(true);

            var tanks = ac.GetFuelTanks();
            if (tanks == null || tanks.Count == 0) return;

            float totalCap = 0f;
            for (int i = 0; i < tanks.Count; i++)
            {
                if (tanks[i] != null)
                    totalCap += tanks[i].GetCapacity();
            }
            if (totalCap <= 0f) return;

            float dumpAmount = totalCap * FuelDumpFractionPerSecond * Time.deltaTime;
            ac.UseFuel(dumpAmount);
        }

        private static void StopFuelDumpAndCleanupFx()
        {
            _dumpFuelActive = false;
            SetFuelDumpFxPlaying(false);
            if (_fuelDumpFxRoot != null)
            {
                UnityEngine.Object.Destroy(_fuelDumpFxRoot);
                _fuelDumpFxRoot = null;
                _leftTipPs = null;
                _rightTipPs = null;
            }
        }

        private static void EnsureFuelDumpFx(Aircraft ac)
        {
            if (ac == null || _fuelDumpFxRoot != null) return;

            FindWingtipLocalPositions(ac, out Vector3 leftLocal, out Vector3 rightLocal);
            EnsureFuelMistMaterial();

            _fuelDumpFxRoot = new GameObject("TacticalMapMFD_FuelDumpFX");
            _fuelDumpFxRoot.transform.SetParent(ac.transform, false);
            _fuelDumpFxRoot.transform.localPosition = Vector3.zero;
            _fuelDumpFxRoot.transform.localRotation = Quaternion.identity;

            _leftTipPs = CreateWingtipParticleSystem(_fuelDumpFxRoot.transform, "LeftWingtipDump", leftLocal);
            _rightTipPs = CreateWingtipParticleSystem(_fuelDumpFxRoot.transform, "RightWingtipDump", rightLocal);
        }

        private static void SetFuelDumpFxPlaying(bool play)
        {
            if (_leftTipPs != null)
            {
                if (play && !_leftTipPs.isPlaying) _leftTipPs.Play();
                else if (!play && _leftTipPs.isPlaying) _leftTipPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
            if (_rightTipPs != null)
            {
                if (play && !_rightTipPs.isPlaying) _rightTipPs.Play();
                else if (!play && _rightTipPs.isPlaying) _rightTipPs.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static void FindWingtipLocalPositions(Aircraft ac, out Vector3 leftLocal, out Vector3 rightLocal)
        {
            leftLocal = new Vector3(-6f, 0f, -1f);
            rightLocal = new Vector3(6f, 0f, -1f);
            if (ac == null) return;

            Transform root = ac.transform;
            if (TryFindExtentsFromFilters(root, ac.GetComponentsInChildren<AeroPart>(false), out leftLocal, out rightLocal))
                return;

            // Fallback: use structural MeshFilters excluding weapons, turrets, particles, and trails
            var allFilters = ac.GetComponentsInChildren<MeshFilter>(false);
            FindExtents(root, allFilters, filterNonAirframe: true, out leftLocal, out rightLocal, out float span);
            if (span < 3f)
            {
                leftLocal = new Vector3(-6f, 0f, -1f);
                rightLocal = new Vector3(6f, 0f, -1f);
            }
        }

        private static bool TryFindExtentsFromFilters(Transform root, AeroPart[] aeroParts, out Vector3 leftLocal, out Vector3 rightLocal)
        {
            leftLocal = Vector3.zero;
            rightLocal = Vector3.zero;
            if (aeroParts == null || aeroParts.Length == 0) return false;

            var wingFilters = new List<MeshFilter>(32);
            for (int i = 0; i < aeroParts.Length; i++)
            {
                AeroPart ap = aeroParts[i];
                if (ap == null || ap.IsDetached()) continue;
                if (ap.GetComponentInParent<Weapon>() != null) continue;

                // Collect meshes on this aero part (excluding child weapon/turret hierarchies)
                var mfs = ap.GetComponentsInChildren<MeshFilter>(false);
                for (int j = 0; j < mfs.Length; j++)
                {
                    var mf = mfs[j];
                    if (mf != null && mf.sharedMesh != null && mf.GetComponentInParent<Weapon>() == null && mf.GetComponentInParent<Turret>() == null)
                        wingFilters.Add(mf);
                }
            }

            if (wingFilters.Count == 0) return false;
            FindExtents(root, wingFilters, filterNonAirframe: false, out leftLocal, out rightLocal, out float span);
            return span >= 3f;
        }

        private static void FindExtents(Transform root, IList<MeshFilter> filters, bool filterNonAirframe, out Vector3 leftLocal, out Vector3 rightLocal, out float span)
        {
            float minX = float.MaxValue;
            float maxX = float.MinValue;
            leftLocal = Vector3.zero;
            rightLocal = Vector3.zero;

            for (int i = 0; i < filters.Count; i++)
            {
                var mf = filters[i];
                if (mf == null || mf.sharedMesh == null) continue;
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || !mr.enabled) continue;

                if (filterNonAirframe)
                {
                    if (mf.GetComponentInParent<Weapon>() != null) continue;
                    if (mf.GetComponentInParent<Turret>() != null) continue;
                    if (mf.GetComponentInParent<Canvas>() != null) continue;
                    if (mf.GetComponentInParent<ParticleSystem>() != null) continue;
                }

                // Transform mesh-local bounding box corners directly into aircraft-local space.
                // Unlike world-space Renderer.bounds, this stays exact regardless of bank/pitch/roll.
                Bounds mb = mf.sharedMesh.bounds;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                Transform mt = mf.transform;

                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 cornerLocalToMesh = new Vector3(c.x + e.x * sx, c.y + e.y * sy, c.z + e.z * sz);
                    Vector3 lp = root.InverseTransformPoint(mt.TransformPoint(cornerLocalToMesh));
                    if (lp.x < minX) { minX = lp.x; leftLocal = lp; }
                    if (lp.x > maxX) { maxX = lp.x; rightLocal = lp; }
                }
            }

            span = (maxX > minX) ? (maxX - minX) : 0f;
        }

        private static ParticleSystem CreateWingtipParticleSystem(Transform parent, string name, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // Emit aft

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.6f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f, 1.15f);
            main.startColor = new Color(0.90f, 0.94f, 0.98f, 0.42f);
            main.gravityModifier = 0.08f;
            main.maxParticles = 320;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 55f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 7f;
            shape.radius = 0.08f;

            var sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            var sizeCurve = new AnimationCurve();
            sizeCurve.AddKey(0f, 0.45f);
            sizeCurve.AddKey(0.4f, 1.15f);
            sizeCurve.AddKey(1f, 2.4f);
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            var colorOverLife = ps.colorOverLifetime;
            colorOverLife.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.92f, 0.96f, 1.0f), 0f),
                    new GradientColorKey(new Color(0.84f, 0.89f, 0.94f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.45f, 0f),
                    new GradientAlphaKey(0.28f, 0.45f),
                    new GradientAlphaKey(0f, 1f)
                });
            colorOverLife.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && _fuelMistMat != null)
            {
                renderer.material = _fuelMistMat;
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
            }

            return ps;
        }

        private static void EnsureFuelMistMaterial()
        {
            if (_fuelMistMat != null) return;

            if (_fuelMistTex == null)
            {
                const int sz = 64;
                _fuelMistTex = new Texture2D(sz, sz, TextureFormat.RGBA32, false);
                float half = (sz - 1) * 0.5f;
                for (int y = 0; y < sz; y++)
                for (int x = 0; x < sz; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a); // Smoothstep
                    _fuelMistTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
                _fuelMistTex.Apply();
            }

            Shader sh = Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Legacy Shaders/Particles/Alpha Blended")
                ?? Shader.Find("Sprites/Default");
            _fuelMistMat = new Material(sh) { mainTexture = _fuelMistTex };
        }

        // ==================== WEAPON MANAGER EVENTS & UI ====================

        private static void SubscribeWeaponManager(Aircraft ac)
        {
            if (ac == null || ac.weaponManager == null) return;
            _subscribedWm = ac.weaponManager;
            _subscribedWm.OnStationChanged += HandleStationChanged;
            _subscribedWm.OnWeaponsLoaded += HandleWeaponsLoaded;
            _subscribedWm.OnStationFired += HandleStationFired;
        }

        private static void UnsubscribeWeaponManager()
        {
            if (_subscribedWm == null) return;
            _subscribedWm.OnStationChanged -= HandleStationChanged;
            _subscribedWm.OnWeaponsLoaded -= HandleWeaponsLoaded;
            _subscribedWm.OnStationFired -= HandleStationFired;
            _subscribedWm = null;
        }

        private static void HandleStationChanged()
        {
            if (_trackedAircraft == null || _trackedAircraft.weaponManager == null) return;
            var cur = _trackedAircraft.weaponManager.currentWeaponStation;
            if (cur == null) return;
            if (cur.Number != _lastActiveStation)
            {
                _lastActiveStation = cur.Number;
                RecallTargetsForStation(cur.Number);
            }
            _nextRefreshTime = 0f;
        }

        private static void HandleWeaponsLoaded()
        {
            _lastSignature = "";
            _nextRefreshTime = 0f;
        }

        private static void HandleStationFired()
        {
            _nextRefreshTime = 0f;
        }

        private static void RefreshPanel(bool forceRebuild)
        {
            if (_listContent == null) return;

            Aircraft ac = _trackedAircraft;
            UpdateDumpFuelButtonVisual(ac);

            if (ac == null || ac.disabled || ac.weaponManager == null || ac.weaponStations == null)
            {
                if (_statusTmp != null) _statusTmp.text = "NO AIRCRAFT";
                ClearRows();
                if (_emptyTmp != null)
                {
                    _emptyTmp.text = "NO AIRCRAFT";
                    _emptyTmp.gameObject.SetActive(true);
                }
                _lastSignature = "NONE";
                return;
            }

            var stations = ac.weaponStations;
            SyncCustomOrderWithStations(stations);

            string roleNote = ac.IsServer ? "SP/HOST" : "MP CLIENT — JETTISON LOCKED";
            if (_statusTmp != null)
                _statusTmp.text = $"{stations.Count} STATIONS  |  {roleNote}";

            string sig = BuildSignature(stations);
            if (forceRebuild || !string.Equals(sig, _lastSignature, StringComparison.Ordinal))
            {
                _lastSignature = sig;
                RebuildRows(ac, stations);
            }
            else
            {
                UpdateRowStates(ac, stations);
            }
        }

        private static void UpdateDumpFuelButtonVisual(Aircraft ac)
        {
            if (_dumpFuelBtn == null || _dumpFuelFrame == null || _dumpFuelLabel == null) return;

            if (ac == null || ac.disabled)
            {
                _dumpFuelBtn.interactable = false;
                _dumpFuelLabel.text = "DUMP FUEL";
                _dumpFuelFrame.color = MfdTheme.SoftenBorder(PassiveGray, 0.45f);
                _dumpFuelLabel.color = PassiveGray;
                return;
            }

            if (_isHelicopter)
            {
                _dumpFuelBtn.interactable = false;
                _dumpFuelLabel.text = "DUMP FUEL (N/A HELI)";
                _dumpFuelFrame.color = MfdTheme.SoftenBorder(PassiveGray, 0.45f);
                _dumpFuelLabel.color = PassiveGray;
                return;
            }

            if (!ac.IsServer)
            {
                _dumpFuelBtn.interactable = false;
                _dumpFuelLabel.text = "DUMP FUEL (SP ONLY)";
                _dumpFuelFrame.color = MfdTheme.SoftenBorder(PassiveGray, 0.45f);
                _dumpFuelLabel.color = PassiveGray;
                return;
            }

            _dumpFuelBtn.interactable = true;
            int pct = Mathf.RoundToInt(Mathf.Clamp01(ac.GetFuelLevel()) * 100f);
            _dumpFuelLabel.text = _dumpFuelActive ? $"DUMPING FUEL ({pct}%)" : $"DUMP FUEL ({pct}%)";

            Color stateColor = _dumpFuelActive ? FuelYellow : PassiveGray;
            _dumpFuelFrame.color = MfdTheme.SoftenBorder(stateColor, _dumpFuelActive ? 0.92f : 0.58f);
            _dumpFuelLabel.color = stateColor;
        }

        private static string BuildSignature(List<WeaponStation> stations)
        {
            if (stations == null || stations.Count == 0) return "EMPTY";
            return string.Join("|", _customOrder.Select(num =>
            {
                var st = stations.FirstOrDefault(s => s != null && s.Number == num);
                return st != null ? $"{num}:{GetStationDisplayName(st)}" : $"{num}:?";
            }));
        }

        private static void ClearRows()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Root != null)
                    UnityEngine.Object.Destroy(_rows[i].Root);
            }
            _rows.Clear();
        }

        private static void RebuildRows(Aircraft ac, List<WeaponStation> stations)
        {
            ClearRows();

            if (stations == null || stations.Count == 0)
            {
                if (_emptyTmp != null)
                {
                    _emptyTmp.text = "NO WEAPONS LOADED";
                    _emptyTmp.gameObject.SetActive(true);
                }
                return;
            }

            if (_emptyTmp != null) _emptyTmp.gameObject.SetActive(false);

            var saveStyle = MfdTheme.GetControl("laser");
            var clearStyle = MfdTheme.GetControl("reset_filter");
            var jettStyle = MfdTheme.GetControl("clear_targets");
            var orderStyle = MfdTheme.GetControl("default");

            for (int orderIdx = 0; orderIdx < _customOrder.Count; orderIdx++)
            {
                byte stationNum = _customOrder[orderIdx];
                WeaponStation st = stations.FirstOrDefault(s => s != null && s.Number == stationNum);
                if (st == null) continue;

                string weaponKey = GetWeaponKey(st);

                var rowGo = new GameObject($"WpnRow_{stationNum}", typeof(RectTransform));
                rowGo.layer = _listContent.gameObject.layer;
                rowGo.transform.SetParent(_listContent, false);
                var rowRt = (RectTransform)rowGo.transform;
                rowRt.sizeDelta = new Vector2(0f, 62f);

                var le = rowGo.AddComponent<LayoutElement>();
                le.preferredHeight = 62f;
                le.minHeight = 62f;

                var bg = rowGo.AddComponent<Image>();
                bg.sprite = MfdTheme.ButtonFillSprite;
                bg.type = Image.Type.Sliced;
                bg.color = Color.white;
                bg.raycastTarget = true;

                // Clicking the row selects that weapon station
                var rowBtn = rowGo.AddComponent<Button>();
                rowBtn.targetGraphic = bg;
                rowBtn.transition = Selectable.Transition.None;
                rowBtn.onClick.AddListener(() => SelectStation(stationNum));

                var borderGo = new GameObject("Border", typeof(RectTransform));
                borderGo.layer = rowGo.layer;
                borderGo.transform.SetParent(rowGo.transform, false);
                var brt = (RectTransform)borderGo.transform;
                brt.anchorMin = Vector2.zero;
                brt.anchorMax = Vector2.one;
                brt.offsetMin = Vector2.zero;
                brt.offsetMax = Vector2.zero;
                var borderImg = borderGo.AddComponent<Image>();
                borderImg.sprite = MfdTheme.ButtonFrameSprite;
                borderImg.type = Image.Type.Sliced;
                borderImg.color = MfdTheme.SectionBorder;
                borderImg.raycastTarget = false;

                var titleTmp = CreateText(rowGo.transform, "Title", GetStationDisplayName(st), 11f, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, ActiveGreen);
                titleTmp.enableAutoSizing = true;
                titleTmp.fontSizeMin = 8f;
                titleTmp.fontSizeMax = 12f;
                titleTmp.overflowMode = TextOverflowModes.Ellipsis;
                var trt = titleTmp.rectTransform;
                trt.anchorMin = new Vector2(0f, 1f);
                trt.anchorMax = new Vector2(0.65f, 1f);
                trt.pivot = new Vector2(0f, 1f);
                trt.offsetMin = new Vector2(8f, -24f);
                trt.offsetMax = new Vector2(-4f, -4f);

                var metaTmp = CreateText(rowGo.transform, "Meta", "", 10f, FontStyles.Normal, TextAlignmentOptions.MidlineRight, PassiveGray);
                metaTmp.enableAutoSizing = true;
                metaTmp.fontSizeMin = 8f;
                metaTmp.fontSizeMax = 10f;
                var mrt = metaTmp.rectTransform;
                mrt.anchorMin = new Vector2(0.65f, 1f);
                mrt.anchorMax = new Vector2(1f, 1f);
                mrt.pivot = new Vector2(1f, 1f);
                mrt.offsetMin = new Vector2(0f, -24f);
                mrt.offsetMax = new Vector2(-8f, -4f);

                // Horizontal row for UP / DOWN / SAVE / CLEAR / JETTISON buttons
                var btnRow = new GameObject("Buttons", typeof(RectTransform));
                btnRow.layer = rowGo.layer;
                btnRow.transform.SetParent(rowGo.transform, false);
                var btnRt = (RectTransform)btnRow.transform;
                btnRt.anchorMin = new Vector2(0f, 0f);
                btnRt.anchorMax = new Vector2(1f, 0f);
                btnRt.pivot = new Vector2(0.5f, 0f);
                btnRt.offsetMin = new Vector2(6f, 6f);
                btnRt.offsetMax = new Vector2(-6f, 32f);

                var hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 4f;
                hlg.childAlignment = TextAnchor.MiddleCenter;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = false;
                hlg.childForceExpandHeight = true;

                Button upBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "UpBtn", "▲", orderStyle, false, out Image upFrame, out TextMeshProUGUI upLbl);
                var upLe = upBtn.gameObject.AddComponent<LayoutElement>();
                upLe.preferredWidth = 26f;
                upLe.minWidth = 26f;

                Button downBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "DownBtn", "▼", orderStyle, false, out Image downFrame, out TextMeshProUGUI downLbl);
                var dnLe = downBtn.gameObject.AddComponent<LayoutElement>();
                dnLe.preferredWidth = 26f;
                dnLe.minWidth = 26f;

                Button saveBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "SaveBtn", "SAVE", saveStyle, false, out Image saveFrame, out TextMeshProUGUI saveLbl);
                saveBtn.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.95f;

                Button clearBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "ClearBtn", "CLEAR", clearStyle, false, out Image clearFrame, out TextMeshProUGUI clearLbl);
                clearBtn.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.8f;

                Button skipBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "SkipBtn", "SKIP", clearStyle, false, out Image skipFrame, out TextMeshProUGUI skipLbl);
                skipBtn.gameObject.AddComponent<LayoutElement>().flexibleWidth = 0.78f;

                Button jettBtn = MfdJsonFormRenderer.CreatePresetButton(btnRow.transform, "JettBtn", "JETTISON", jettStyle, false, out Image jettFrame, out TextMeshProUGUI jettLbl);
                jettBtn.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1.05f;

                upBtn.onClick.AddListener(() => MoveStationInOrder(stationNum, -1));
                downBtn.onClick.AddListener(() => MoveStationInOrder(stationNum, +1));
                saveBtn.onClick.AddListener(() => SaveTargetsForStation(stationNum, weaponKey));
                clearBtn.onClick.AddListener(() => ClearTargetsForStation(stationNum));
                skipBtn.onClick.AddListener(() => ToggleSkipStation(stationNum));
                jettBtn.onClick.AddListener(() => JettisonStation(stationNum));

                _rows.Add(new StationRowUi
                {
                    StationNumber = stationNum,
                    WeaponKey = weaponKey,
                    Root = rowGo,
                    BorderImg = borderImg,
                    TitleTmp = titleTmp,
                    MetaTmp = metaTmp,
                    UpBtn = upBtn,
                    UpFrame = upFrame,
                    UpLabel = upLbl,
                    DownBtn = downBtn,
                    DownFrame = downFrame,
                    DownLabel = downLbl,
                    SaveBtn = saveBtn,
                    SaveFrame = saveFrame,
                    SaveLabel = saveLbl,
                    ClearBtn = clearBtn,
                    ClearFrame = clearFrame,
                    ClearLabel = clearLbl,
                    SkipBtn = skipBtn,
                    SkipFrame = skipFrame,
                    SkipLabel = skipLbl,
                    JettisonBtn = jettBtn,
                    JettisonFrame = jettFrame,
                    JettisonLabel = jettLbl
                });
            }

            UpdateRowStates(ac, stations);
        }

        private static void UpdateRowStates(Aircraft ac, List<WeaponStation> stations)
        {
            var wm = ac.weaponManager;
            WeaponStation current = wm != null ? wm.currentWeaponStation : null;

            var orderStyle = MfdTheme.GetControl("default");
            var saveStyle = MfdTheme.GetControl("laser");
            var clearStyle = MfdTheme.GetControl("reset_filter");
            var jettStyle = MfdTheme.GetControl("clear_targets");

            for (int i = 0; i < _rows.Count; i++)
            {
                var row = _rows[i];
                WeaponStation st = stations.FirstOrDefault(s => s != null && s.Number == row.StationNumber);
                if (st == null) continue;

                bool isActive = current != null && current.Number == st.Number;
                string name = GetStationDisplayName(st);
                row.TitleTmp.text = isActive ? $"> {name}" : name;
                row.TitleTmp.color = isActive ? ActiveGreen : MfdTheme.Ink;
                row.BorderImg.color = isActive
                    ? MfdTheme.SoftenBorder(ActiveGreen, 0.85f)
                    : MfdTheme.SectionBorder;

                int savedCount = PruneAndCountSavedTargets(st.Number);
                string ammoText = st.GetAmmoReadout();
                row.MetaTmp.text = $"x{ammoText} | TGT:{savedCount}";
                row.MetaTmp.color = savedCount > 0 ? WarnAmber : PassiveGray;

                bool canUp = i > 0;
                bool canDown = i < _rows.Count - 1;
                row.UpBtn.interactable = canUp;
                row.DownBtn.interactable = canDown;
                ApplyButtonVisual(row.UpFrame, row.UpLabel, orderStyle, canUp, "▲");
                ApplyButtonVisual(row.DownFrame, row.DownLabel, orderStyle, canDown, "▼");

                bool hasSaved = savedCount > 0;
                ApplyButtonVisual(row.SaveFrame, row.SaveLabel, saveStyle, hasSaved, hasSaved ? $"SAVE ({savedCount})" : "SAVE");
                row.ClearBtn.interactable = hasSaved;
                ApplyButtonVisual(row.ClearFrame, row.ClearLabel, clearStyle, hasSaved, "CLEAR");

                // Both SKIP and JETTISON are always visible side by side
                bool isSkipped = _skippedStations.Contains(st.Number);
                row.SkipBtn.interactable = true;
                ApplyButtonVisual(row.SkipFrame, row.SkipLabel, clearStyle, isSkipped, isSkipped ? "SKIP: ON" : "SKIP");

                bool canJettison = CanJettisonStation(ac, st, out string jettLabel);
                row.JettisonBtn.interactable = canJettison;
                ApplyButtonVisual(row.JettisonFrame, row.JettisonLabel, jettStyle, canJettison, jettLabel);
            }
        }

        private static bool IsWeaponInternal(Weapon w)
        {
            if (w == null) return false;

            try
            {
                Hardpoint hp = WeaponHardpointRef(w);
                if (hp != null && hp.bayDoors != null && hp.bayDoors.Length > 0)
                    return true;
            }
            catch { /* ignore reflection edge cases */ }

            if (w is MountedMissile mm)
            {
                try
                {
                    BayDoor[] doors = MissileBayDoorsRef(mm);
                    if (doors != null && doors.Length > 0)
                        return true;
                }
                catch { /* ignore reflection edge cases */ }
            }

            return false;
        }

        private static bool IsStationAllInternal(WeaponStation st)
        {
            if (st == null || st.Weapons == null || st.Weapons.Count == 0) return false;
            bool sawActive = false;
            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w == null || !w.gameObject.activeInHierarchy || w.GetAmmoLoaded() <= 0) continue;
                sawActive = true;
                if (!IsWeaponInternal(w)) return false;
            }
            return sawActive;
        }

        private static bool IsWeaponLaser(Weapon w, WeaponStation st)
        {
            if (st?.WeaponInfo != null && st.WeaponInfo.energy)
                return true;
            if (w == null) return false;
            if (w.info != null && w.info.energy)
                return true;
            if (w is Laser)
                return true;
            if (w.GetComponentInChildren<Laser>(true) != null)
                return true;
            return false;
        }

        private static bool IsStationAllLasers(WeaponStation st)
        {
            if (st == null) return false;
            if (st.WeaponInfo != null && st.WeaponInfo.energy) return true;
            if (st.Weapons == null || st.Weapons.Count == 0) return false;
            bool sawAny = false;
            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w == null) continue;
                sawAny = true;
                if (!IsWeaponLaser(w, st)) return false;
            }
            return sawAny;
        }

        private static bool HasNonWeaponMesh(GameObject pod)
        {
            if (pod == null) return false;
            var renderers = pod.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null || !mr.enabled) continue;
                // Any mesh sitting directly on the mount prefab or outside a child Weapon object
                // indicates a reusable pod / tube / capsule (AGR-18, AGR-24, jammer pods, modded pods).
                if (mr.GetComponent<Weapon>() == null && mr.GetComponentInParent<Weapon>() == null)
                    return true;
            }
            return false;
        }

        private static bool IsPoddedOrTubedHardpoint(Hardpoint hp, Weapon w)
        {
            if (hp == null) return false;
            GameObject pod = hp.GetSpawnedPrefab();
            if (pod == null) return false;
            if (w is MissileLauncher) return true;
            return HasNonWeaponMesh(pod);
        }

        private static Hardpoint GetHardpointSafe(Weapon w)
        {
            if (w == null) return null;
            try { return WeaponHardpointRef(w); }
            catch { return null; }
        }

        private static bool CanJettisonStation(Aircraft ac, WeaponStation st, out string label)
        {
            label = "JETTISON";
            if (ac == null || st == null) return false;
            if (!ac.IsServer)
            {
                label = "SP ONLY";
                return false;
            }
            if (IsStationAllLasers(st))
            {
                label = "LASER";
                return false;
            }
            if (st.WeaponInfo != null && (st.WeaponInfo.gun || st.WeaponInfo.jato)) return false;
            if (st.Cargo) return false;

            bool hasExternal = false;
            bool hasActivePod = false;
            if (st.Weapons != null)
            {
                for (int i = 0; i < st.Weapons.Count; i++)
                {
                    Weapon w = st.Weapons[i];
                    if (w == null || IsWeaponInternal(w) || IsWeaponLaser(w, st)) continue;

                    Hardpoint hp = GetHardpointSafe(w);
                    if (hp != null && IsPoddedOrTubedHardpoint(hp, w) && !_jettisonedPods.ContainsKey(hp))
                    {
                        GameObject pod = hp.GetSpawnedPrefab();
                        if (pod != null && pod.activeInHierarchy)
                        {
                            hasActivePod = true;
                            break;
                        }
                    }

                    if (w.gameObject.activeInHierarchy && w.GetAmmoLoaded() > 0)
                    {
                        hasExternal = true;
                        break;
                    }
                }
            }

            if (!hasExternal && !hasActivePod)
            {
                if (IsStationAllInternal(st))
                    label = "INTERNAL";
                else if (st.Ammo <= 0)
                    label = "EMPTY";
                return false;
            }
            return true;
        }

        internal static void RestoreJettisonedPodsForStation(WeaponStation st)
        {
            if (st == null || st.Weapons == null || _jettisonedPods.Count == 0) return;

            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w == null) continue;

                Hardpoint hp = GetHardpointSafe(w);
                if (hp != null && _jettisonedPods.TryGetValue(hp, out WeaponMount wm))
                {
                    GameObject pod = hp.GetSpawnedPrefab();
                    if (pod != null)
                        pod.SetActive(true);

                    if (wm != null)
                    {
                        hp.ModifyMass(wm.emptyMass);
                        hp.ModifyDrag(wm.emptyDrag);
                        hp.ModifyRCS(wm.emptyRCS);
                    }

                    _jettisonedPods.Remove(hp);
                }

                // MountedMissile.Rearm activates only the specific missile GameObject being reloaded;
                // avoid showing still-empty missile meshes on partially rearmed pylons.
                if (!(w is MountedMissile) && !w.gameObject.activeSelf)
                    w.gameObject.SetActive(true);
                if (!(w is JammingPod) && !w.enabled)
                    w.enabled = true;
            }
        }

        /// <summary>
        /// Keeps WeaponStation.weaponIndex pointed at the first loaded, attached mount (or Weapons.Count
        /// when empty). Prevents negative/stale indices when jettisoned stations are reloaded by vanilla
        /// or mods such as Ace Combat Style Reloads / Airborne Resupply.
        /// </summary>
        internal static void SyncWeaponIndex(WeaponStation st)
        {
            if (st == null || st.Weapons == null || st.Weapons.Count == 0)
                return;

            Weapon first = st.Weapons[0];
            if (!(first is MountedMissile) && !(first is MountedUnit) && !(first is MountedJATO))
                return;

            int idx = st.Weapons.Count;
            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w != null && w.GetAmmoLoaded() > 0 && w.IsAttached())
                {
                    idx = i;
                    break;
                }
            }

            try { WeaponIndexRef(st) = idx; }
            catch { }
        }

        private static void SelectStation(byte stationNum)
        {
            Aircraft ac = _trackedAircraft;
            if (ac == null || ac.disabled || ac.weaponStations == null) return;
            WeaponStation st = ac.weaponStations.FirstOrDefault(s => s != null && s.Number == stationNum);
            if (st == null) return;

            ac.SetActiveStation(stationNum);
            if (SceneSingleton<CombatHUD>.i != null)
                SceneSingleton<CombatHUD>.i.ShowWeaponStation(st);

            _lastActiveStation = stationNum;
            RecallTargetsForStation(stationNum);
            _nextRefreshTime = 0f;
        }

        private static void SaveTargetsForStation(byte stationNum, string weaponKey)
        {
            var targets = CollectCurrentlySelectedTargets();
            if (targets.Count == 0)
            {
                _savedPresets.Remove(stationNum);
                ReportText($"WPN {stationNum + 1}: no targets selected");
                _nextRefreshTime = 0f;
                return;
            }

            if (!_savedPresets.TryGetValue(stationNum, out var preset))
            {
                preset = new SavedPreset { WeaponKey = weaponKey };
                _savedPresets[stationNum] = preset;
            }
            preset.WeaponKey = weaponKey;
            preset.Targets.Clear();
            preset.Targets.AddRange(targets);

            ReportText($"WPN {stationNum + 1}: saved {targets.Count} target(s)");
            _nextRefreshTime = 0f;
        }

        private static void ClearTargetsForStation(byte stationNum)
        {
            if (_savedPresets.Remove(stationNum))
                ReportText($"WPN {stationNum + 1}: cleared saved targets");
            _nextRefreshTime = 0f;
        }

        private static void ToggleSkipStation(byte stationNum)
        {
            Aircraft ac = _trackedAircraft;
            if (ac == null || ac.disabled || ac.weaponStations == null) return;
            WeaponStation st = ac.weaponStations.FirstOrDefault(s => s != null && s.Number == stationNum);
            if (st == null) return;

            if (_skippedStations.Contains(stationNum))
            {
                _skippedStations.Remove(stationNum);
                ReportText($"{GetStationDisplayName(st)}: included in cycle");
            }
            else
            {
                _skippedStations.Add(stationNum);
                ReportText($"{GetStationDisplayName(st)}: skipped in cycle");
            }
            _nextRefreshTime = 0f;
        }

        private static void JettisonStation(byte stationNum)
        {
            Aircraft ac = _trackedAircraft;
            if (ac == null || ac.disabled || ac.weaponStations == null) return;
            WeaponStation st = ac.weaponStations.FirstOrDefault(s => s != null && s.Number == stationNum);
            if (st == null) return;

            if (!TacticalMapMFD.Core.MultiplayerGuard.CanUseJettison || !ac.IsServer)
            {
                ReportText("Jettison disabled in multiplayer");
                return;
            }

            if (!CanJettisonStation(ac, st, out _))
            {
                if (IsStationAllLasers(st))
                    ReportText($"{GetStationDisplayName(st)} is a laser and cannot be jettisoned");
                else if (IsStationAllInternal(st))
                    ReportText($"{GetStationDisplayName(st)} is internal and cannot be jettisoned");
                return;
            }

            int removed = 0;
            int podsDropped = 0;
            int skippedInternal = 0;
            var droppedPodsThisCall = new HashSet<Hardpoint>();

            // First pass: drop entire pod/tube capsules (AGR-18, AGR-24, jammer pods, modded pods)
            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w == null || IsWeaponLaser(w, st)) continue;
                if (IsWeaponInternal(w))
                {
                    skippedInternal++;
                    continue;
                }

                Hardpoint hp = GetHardpointSafe(w);
                if (hp != null && IsPoddedOrTubedHardpoint(hp, w) && !_jettisonedPods.ContainsKey(hp) && droppedPodsThisCall.Add(hp))
                {
                    GameObject pod = hp.GetSpawnedPrefab();
                    if (pod != null && pod.activeInHierarchy)
                    {
                        float estMass = Mathf.Max(15f, (hp.mount.WeaponMount != null ? hp.mount.WeaponMount.emptyMass : 40f));
                        SpawnDroppedOrdnance(ac, pod, estMass);
                        podsDropped++;
                    }
                }
            }

            // Second pass: remove individual weapons (and drop standalone non-podded stores)
            for (int i = 0; i < st.Weapons.Count; i++)
            {
                Weapon w = st.Weapons[i];
                if (w == null || IsWeaponLaser(w, st) || IsWeaponInternal(w)) continue;

                Hardpoint hp = GetHardpointSafe(w);
                bool partOfDroppedPod = hp != null && droppedPodsThisCall.Contains(hp);

                if (!partOfDroppedPod)
                {
                    if (!w.gameObject.activeInHierarchy || w.GetAmmoLoaded() <= 0) continue;
                    SpawnDroppedOrdnance(ac, w.gameObject, w.info != null ? w.info.massPerRound : 50f);
                }

                w.ForceRemoval();
                if (w is JammingPod || w.gameObject.activeInHierarchy)
                {
                    w.enabled = false;
                    w.ammo = 0;
                    w.gameObject.SetActive(false);
                }
                removed++;
            }

            // Hide dropped pod GameObjects WITHOUT destroying them so WeaponStation.Rearm restores them cleanly
            foreach (Hardpoint hp in droppedPodsThisCall)
            {
                WeaponMount wm = hp.mount.MountType != NuclearOption.SavedMission.MountType.Empty ? hp.mount.WeaponMount : null;
                if (wm != null)
                {
                    hp.ModifyMass(-wm.emptyMass);
                    hp.ModifyDrag(-wm.emptyDrag);
                    hp.ModifyRCS(-wm.emptyRCS);
                }
                _jettisonedPods[hp] = wm;
                GameObject pod = hp.GetSpawnedPrefab();
                if (pod != null)
                    pod.SetActive(false);
            }

            st.AccountAmmo();
            SyncWeaponIndex(st);
            st.Updated();
            if (st.Ammo <= 0)
                _savedPresets.Remove(stationNum);

            string detail = podsDropped > 0 ? $"{podsDropped} pod(s)" : $"{removed}";
            string suffix = skippedInternal > 0 ? $" ({skippedInternal} internal kept)" : "";
            ReportText($"Jettisoned {GetStationDisplayName(st)} ({detail}){suffix}");
            _nextRefreshTime = 0f;
        }

        private static void SpawnDroppedOrdnance(Aircraft ac, GameObject sourceObj, float massKg)
        {
            if (sourceObj == null) return;

            var root = new GameObject($"Jettisoned_{sourceObj.name}");
            root.transform.position = sourceObj.transform.position;
            root.transform.rotation = sourceObj.transform.rotation;

            // Copy only visual meshes/materials — zero Weapon/Missile/guidance/warhead scripts
            var filters = sourceObj.GetComponentsInChildren<MeshFilter>(false);
            Bounds localBounds = default;
            bool hasBounds = false;

            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter srcMf = filters[i];
                if (srcMf == null || srcMf.sharedMesh == null) continue;
                MeshRenderer srcMr = srcMf.GetComponent<MeshRenderer>();
                if (srcMr == null || !srcMr.enabled) continue;

                var part = new GameObject(srcMf.name);
                part.transform.SetParent(root.transform, false);
                part.transform.localPosition = sourceObj.transform.InverseTransformPoint(srcMf.transform.position);
                part.transform.localRotation = Quaternion.Inverse(sourceObj.transform.rotation) * srcMf.transform.rotation;
                part.transform.localScale = srcMf.transform.lossyScale;

                var dstMf = part.AddComponent<MeshFilter>();
                dstMf.sharedMesh = srcMf.sharedMesh;
                var dstMr = part.AddComponent<MeshRenderer>();
                dstMr.sharedMaterials = srcMr.sharedMaterials;
                dstMr.shadowCastingMode = srcMr.shadowCastingMode;
                dstMr.receiveShadows = srcMr.receiveShadows;

                Bounds mb = srcMf.sharedMesh.bounds;
                Vector3 lc = part.transform.localPosition + Vector3.Scale(mb.center, part.transform.localScale);
                Vector3 ls = Vector3.Scale(mb.size, new Vector3(
                    Mathf.Abs(part.transform.localScale.x),
                    Mathf.Abs(part.transform.localScale.y),
                    Mathf.Abs(part.transform.localScale.z)));
                Bounds partLocal = new Bounds(lc, ls);
                if (!hasBounds)
                {
                    localBounds = partLocal;
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(partLocal);
                }
            }

            Collider droppedCol;
            if (hasBounds)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = localBounds.center;
                box.size = new Vector3(
                    Mathf.Max(0.15f, localBounds.size.x),
                    Mathf.Max(0.15f, localBounds.size.y),
                    Mathf.Max(0.15f, localBounds.size.z));
                droppedCol = box;
            }
            else
            {
                var sphere = root.AddComponent<SphereCollider>();
                sphere.radius = 0.25f;
                droppedCol = sphere;
            }

            // Prevent dropped ordnance from colliding with the aircraft's own hardpoints/wings
            // while keeping full gravity, velocity, tumble, and ground collision physics intact.
            if (ac != null && droppedCol != null)
            {
                var acColliders = ac.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < acColliders.Length; i++)
                {
                    Collider acCol = acColliders[i];
                    if (acCol != null && acCol != droppedCol)
                        Physics.IgnoreCollision(droppedCol, acCol, true);
                }
            }

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(5f, massKg);
            rb.useGravity = true;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 0.35f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            Vector3 inheritVel = (ac != null && ac.rb != null)
                ? ac.rb.GetPointVelocity(sourceObj.transform.position)
                : Vector3.zero;
            Vector3 ejectVel = ac != null ? (-ac.transform.up * 2.5f) : (Vector3.down * 2.5f);
            rb.linearVelocity = inheritVel + ejectVel;
            rb.angularVelocity = new Vector3(
                UnityEngine.Random.Range(-0.8f, 0.8f),
                UnityEngine.Random.Range(-0.3f, 0.3f),
                UnityEngine.Random.Range(-0.4f, 0.4f));

            var cleaner = root.AddComponent<DroppedOrdnanceCleaner>();
            cleaner.Init(40f);
        }

        private static void RecallTargetsForStation(byte stationNum)
        {
            if (!_savedPresets.TryGetValue(stationNum, out var preset))
                return;

            var hud = SceneSingleton<CombatHUD>.i;
            var map = SceneSingleton<DynamicMap>.i;
            if (hud == null || hud.aircraft == null || map == null)
                return;

            var targetSelector = SceneSingleton<TargetListSelector>.i;
            var valid = new List<Unit>(preset.Targets.Count);

            for (int i = preset.Targets.Count - 1; i >= 0; i--)
            {
                Unit u = preset.Targets[i];
                if (u == null || u.disabled)
                {
                    preset.Targets.RemoveAt(i);
                    continue;
                }
                if (targetSelector != null && targetSelector.CheckExclusions(u))
                    continue;
                valid.Add(u);
            }

            if (preset.Targets.Count == 0)
            {
                _savedPresets.Remove(stationNum);
                return;
            }

            hud.DeselectAll();
            map.UnselectAll();

            Dictionary<Unit, UnitMapIcon> icons = null;
            try { icons = MapAccess.UnitIcons(map); }
            catch { icons = null; }

            for (int i = 0; i < valid.Count; i++)
            {
                Unit u = valid[i];
                hud.SelectUnit(u);
                if (icons != null && icons.TryGetValue(u, out UnitMapIcon icon) && icon != null && !map.selectedIcons.Contains(icon))
                    map.SelectIcon(u);
            }
        }

        private static List<Unit> CollectCurrentlySelectedTargets()
        {
            var result = new List<Unit>();
            var seen = new HashSet<Unit>();

            var hud = SceneSingleton<CombatHUD>.i;
            var hudTargets = hud != null ? hud.GetTargetList() : null;
            if (hudTargets != null)
            {
                for (int i = 0; i < hudTargets.Count; i++)
                {
                    Unit u = hudTargets[i];
                    if (u != null && !u.disabled && seen.Add(u))
                        result.Add(u);
                }
            }

            var map = SceneSingleton<DynamicMap>.i;
            if (map != null && map.selectedIcons != null)
            {
                for (int i = 0; i < map.selectedIcons.Count; i++)
                {
                    UnitMapIcon icon = map.selectedIcons[i] as UnitMapIcon;
                    Unit u = icon != null ? icon.unit : null;
                    if (u != null && !u.disabled && seen.Add(u))
                        result.Add(u);
                }
            }

            return result;
        }

        private static int PruneAndCountSavedTargets(byte stationNum)
        {
            if (!_savedPresets.TryGetValue(stationNum, out var preset)) return 0;
            for (int i = preset.Targets.Count - 1; i >= 0; i--)
            {
                Unit u = preset.Targets[i];
                if (u == null || u.disabled)
                    preset.Targets.RemoveAt(i);
            }
            if (preset.Targets.Count == 0)
            {
                _savedPresets.Remove(stationNum);
                return 0;
            }
            return preset.Targets.Count;
        }

        private static string GetStationDisplayName(WeaponStation st)
        {
            if (st == null) return "UNKNOWN";
            if (st.WeaponInfo != null && !string.IsNullOrEmpty(st.WeaponInfo.weaponName))
                return st.WeaponInfo.weaponName.ToUpperInvariant();
            if (st.Cargo) return "CARGO";
            return $"STATION {st.Number + 1}";
        }

        private static string GetWeaponKey(WeaponStation st)
        {
            return st?.WeaponInfo != null ? st.WeaponInfo.weaponName ?? "" : "";
        }

        private static void ApplyButtonVisual(Image frame, TextMeshProUGUI label, MfdControlStyleSpec style, bool active, string text)
        {
            if (label != null) label.text = text;
            Color stateColor = active ? style.ColorEnabled : style.ColorDisabled;
            if (frame != null)
                frame.color = MfdTheme.SoftenBorder(stateColor, active ? 0.88f : 0.58f);
            if (label != null)
                label.color = stateColor;
        }

        private static void ReportText(string message)
        {
            if (SceneSingleton<AircraftActionsReport>.i != null)
                SceneSingleton<AircraftActionsReport>.i.ReportText(message, 3f);
            Plugin.Log?.LogInfo($"[WPN] {message}");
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

        private static TextMeshProUGUI CreateText(Transform parent, string name, string text, float fontSize, FontStyles style, TextAlignmentOptions align, Color color)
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
            return tmp;
        }

        private static Texture2D _hudWhiteTex;
        private static GUIStyle _hudLabelStyle;

        /// <summary>
        /// Draws a compact native-style yellow-bordered HUD badge while fuel dumping is active.
        /// Called from Plugin.OnGUI() so it remains visible even when the tactical map is closed.
        /// </summary>
        public static void DrawHudOverlay()
        {
            if (MfdMapShell.IsCorePanelOverridden("WPN")) return;
            if (!_dumpFuelActive) return;
            Aircraft ac = _trackedAircraft;
            if (ac == null || ac.disabled || _isHelicopter || !ac.IsServer || GameplayUI.GameIsPaused)
                return;

            if (_hudWhiteTex == null)
            {
                _hudWhiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _hudWhiteTex.SetPixel(0, 0, Color.white);
                _hudWhiteTex.Apply();
            }

            if (_hudLabelStyle == null)
            {
                _hudLabelStyle = new GUIStyle(GUI.skin.label)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = FuelYellow }
                };
            }

            int pct = Mathf.RoundToInt(Mathf.Clamp01(ac.GetFuelLevel()) * 100f);
            string text = $"DUMPING FUEL  {pct}%";

            float bw = 176f;
            float bh = 24f;
            Rect r = new Rect((Screen.width - bw) * 0.5f, 44f, bw, bh);

            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.06f, 0.05f, 0.82f);
            GUI.DrawTexture(r, _hudWhiteTex);

            GUI.color = new Color(FuelYellow.r, FuelYellow.g, FuelYellow.b, 0.90f);
            const float t = 1.5f;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width, t), _hudWhiteTex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, r.width, t), _hudWhiteTex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, r.height), _hudWhiteTex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, r.height), _hudWhiteTex);

            GUI.color = Color.white;
            GUI.Label(r, text, _hudLabelStyle);
            GUI.color = prev;
        }

        private static void PlaceTopCentered(RectTransform rt, float x, float y, float w, float h)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
