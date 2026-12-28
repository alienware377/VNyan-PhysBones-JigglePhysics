using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace PhysBones
{
    // VNyan plugin entry point. Attach this MonoBehaviour to the plugin's Custom Object
    // (via the VNyan SDK). It registers a plugin button, loads physbones.json, binds to
    // the active avatar, runs the PhysBone simulation in LateUpdate, and shows an in-VNyan
    // window of sliders for live tuning.
    public partial class PhysBonePlugin : MonoBehaviour, VNyanInterface.IButtonClickedHandler
    {
        const string BUTTON_NAME = "VRChat PhysBones";
        const string CONFIG_FILE = "physbones.json";

        // Release this build belongs to, and the GitHub repo the update check reads
        // (one release covers PhysBones and Jiggle Physics).
        public const string VERSION = "v2.9.0";
        public const string REPO = "alienware377/VNyan-PhysBones-JigglePhysics";

        // Slider keys -> ChainConfig fields. Order also defines the UI layout order.
        static readonly string[] SLIDER_KEYS =
        {
            "pull", "spring", "stiffness", "gravity", "gravityFalloff",
            "immobile", "maxAngle", "radius", "maxStretch"
        };

        // Component-type-name substrings (lower-case) treated as native bone physics to disable.
        // "magica", not "magicacloth": MagicaCloth V1's components are named MagicaBoneCloth /
        // MagicaBoneSpring / MagicaMeshCloth and so on. "magicacloth" is only the namespace there,
        // and matching runs against the type name, so V1 setups slipped through the override.
        static readonly string[] DEFAULT_NATIVE_TOKENS =
        {
            "springbone", "dynamicbone", "magica", "spcrjointdynamics"
        };

        // The UI window prefab is assigned by the AssetBundle build (PhysBoneBuild.cs).
        public GameObject windowPrefab;

        // The bone-browser prefab (scrollable tree picker), also assigned by the build.
        public GameObject boneBrowserPrefab;

        PhysBoneConfig config;
        string configPath;   // where we loaded from (may be a read-only shipped copy)
        string savePath;     // always-writable target for Save (VNyan's AppData folder)

        GameObject boundAvatar;
        Animator boundAnimator;

        readonly List<PhysBoneChain> chains = new List<PhysBoneChain>();
        readonly List<PhysBoneCollider> runtimeColliders = new List<PhysBoneCollider>();
        readonly Dictionary<string, PhysBoneCollider> colliderMap =
            new Dictionary<string, PhysBoneCollider>();

        // Native bone-physics components we have switched off (so we can restore them).
        readonly List<Behaviour> disabledNative = new List<Behaviour>();
        bool nativeDisabled;

        // Root transforms of successfully-bound chains (used to scope the native override).
        readonly List<Transform> chainRoots = new List<Transform>();

        // ----- collider visualization -----
        bool showColliders = false;
        Material glMat;
        Text showCollidersText;

        // ----- UI state -----
        GameObject window;
        // title sections, scroll cap and "?" chips of the main window (SetupChrome)
        PluginChrome.TitleTree sections;
        PluginChrome.HelpChips mainHelp;
        Dropdown chainDropdown;
        Toggle enabledToggle;
        Toggle limitToggle;
        Toggle disableNativeToggle;
        Toggle scopeNativeToggle;
        readonly Dictionary<string, Slider> sliders = new Dictionary<string, Slider>();
        readonly Dictionary<string, Text> valueLabels = new Dictionary<string, Text>();
        Text statusLabel;
        ChainConfig selectedChain;
        bool suppressCallbacks;

        // ----- bone-browser state -----
        GameObject boneWindow;
        RectTransform boneContent;
        Text boneStatus;
        // Which subtrees are expanded in the tree view (keyed by bone Transform).
        readonly Dictionary<Transform, bool> boneExpanded = new Dictionary<Transform, bool>();
        // The avatar whose hierarchy is currently shown (to detect avatar changes).
        GameObject boneTreeAvatar;
        // Cached builtin font for runtime-generated rows.
        Font uiFont;

        void Awake()
        {
            try { VNyanInterface.VNyanInterface.VNyanUI.registerPluginButton(BUTTON_NAME, this); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] registerPluginButton failed: " + e.Message); }

            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateGLMat();

            // A backup chosen with Restore is put back before anything reads the config.
            PluginChrome.ApplyPendingRestore("PhysBones", BackupPaths());
            ResolveConfigPath();
            LoadConfig();
            SetupPoseFollow();
            SetupWindow();
            SetupBoneBrowser();
            FinishHelp();
            // "Update vX" button left of the window's X when a newer release is out; the title
            // moves to the left to make room for it.
            if (window != null)
                PluginChrome.CheckForUpdate(this, window.GetComponent<RectTransform>(), REPO, VERSION, "[PhysBones] ",
                    uiFont, 0f, OnUpdateBadge);
            Debug.Log("[PhysBones] initialized. Config: " + configPath);
        }

        // VNyan plugin button: toggle the tuning window.
        public void pluginButtonClicked()
        {
            if (window == null)
            {
                // No window (prefab missing): fall back to hot-reload behavior.
                LoadConfig();
                RebindAll();
                return;
            }

            bool show = !window.activeSelf;
            window.SetActive(show);
            if (show)
            {
                window.transform.SetAsLastSibling();
                RefreshChainList();
            }
        }

        void LateUpdate()
        {
            if (config == null || config.settings == null || !config.settings.enabled) return;

            EnsureAvatar();
            if (boundAvatar == null) return;

            float dt = Mathf.Min(Time.deltaTime, 1f / 30f); // clamp lag spikes
            if (dt <= 0f) return;

            CheckEarlyPass();

            for (int i = 0; i < runtimeColliders.Count; i++) runtimeColliders[i].BeginFrame();

            // One soft push for every chain this frame, worked out once. Guarded: a problem here
            // must never stop the physics or the plugins after this one.
            Vector3 wind = Vector3.zero;
            try { wind = UpdateWind(dt); }
            catch (Exception e)
            {
                windBlend = 0f;
                if (!windErrorLogged) { windErrorLogged = true; Debug.LogWarning("[PhysBones] wind skipped (" + e.Message + ")"); }
            }

            for (int i = 0; i < chains.Count; i++)
            {
                chains[i].wind = wind;
                chains[i].Solve(dt);
                if (chains[i].Runaway && !chains[i].RunawayLogged)
                {
                    chains[i].RunawayLogged = true;
                    Debug.Log("[PhysBones] fast motion on chain '" + chains[i].name + "' was limited");
                }
                // The status line only speaks up when it keeps happening, never for a one-off
                // jump such as the avatar loading.
                if (chains[i].RunawayPersistent(Time.unscaledTime) && !chains[i].RunawayReported)
                {
                    chains[i].RunawayReported = true;
                    SetStatus("motion on chain '" + chains[i].name + "' keeps getting held back (too fast). Calm down resets it");
                }
            }
        }

        // ----- UI -----

        void SetupWindow()
        {
            if (windowPrefab == null) return;
            try
            {
                window = (GameObject)VNyanInterface.VNyanInterface.VNyanUI.instantiateUIPrefab(windowPrefab);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhysBones] instantiateUIPrefab failed: " + e.Message);
                window = null;
            }
            if (window == null) return;

            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt != null) wrt.anchoredPosition = new Vector2(0f, 0f);

            // Discover controls by name.
            chainDropdown = FindControl<Dropdown>("Dropdown_Chain");
            enabledToggle = FindControl<Toggle>("Toggle_Enabled");
            limitToggle = FindControl<Toggle>("Toggle_Limit");
            disableNativeToggle = FindControl<Toggle>("Toggle_DisableNative");
            scopeNativeToggle = FindControl<Toggle>("Toggle_ScopeNative");
            statusLabel = FindControl<Text>("Label_Status");

            sliders.Clear();
            valueLabels.Clear();
            for (int i = 0; i < SLIDER_KEYS.Length; i++)
            {
                string key = SLIDER_KEYS[i];
                Slider s = FindControl<Slider>("Slider_" + key);
                if (s != null) sliders[key] = s;
                Text vl = FindControl<Text>("Value_" + key);
                if (vl != null) valueLabels[key] = vl;
            }

            // Wire callbacks.
            if (chainDropdown != null)
                chainDropdown.onValueChanged.AddListener(OnChainSelected);

            if (enabledToggle != null)
                enabledToggle.onValueChanged.AddListener(OnEnabledToggled);

            if (limitToggle != null)
                limitToggle.onValueChanged.AddListener(OnLimitToggled);

            if (disableNativeToggle != null)
                disableNativeToggle.onValueChanged.AddListener(OnDisableNativeToggled);

            if (scopeNativeToggle != null)
                scopeNativeToggle.onValueChanged.AddListener(OnScopeNativeToggled);

            foreach (KeyValuePair<string, Slider> kv in sliders)
            {
                string key = kv.Key; // capture
                kv.Value.onValueChanged.AddListener(delegate(float v) { OnSliderChanged(key, v); });
            }

            WireButton("Button_Bones", OnBonesClicked);
            WireButton("Button_Remove", OnRemoveClicked);
            WireButton("Button_Reload", OnReloadClicked);
            WireButton("Button_Save", OnSaveClicked);
            WireButton("Button_Close", OnCloseClicked);
            WireButton("Button_ImportColliders", OnImportColliders);
            WireButton("Button_ClearColliders", OnClearColliders);

            Button scBtn = FindControl<Button>("Button_ShowColliders");
            if (scBtn != null)
            {
                scBtn.onClick.AddListener(OnToggleColliders);
                showCollidersText = scBtn.GetComponentInChildren<Text>();
            }

            // The prefab's own words for the native-physics boxes are hard to follow.
            SetToggleLabel(disableNativeToggle, "Turn off my model's own physics (use only these chains)");
            SetToggleLabel(scopeNativeToggle, "    \u2514 only where I made chains");

            // Before the sections below, so they are placed under it.
            try { SetupStartHere(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] start-here strip failed: " + e); }
            RefreshChainList();
            try { SetupWindUI(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] wind section failed: " + e); }
            try { SetupGroupsUI(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] copy/paste + groups section failed: " + e); }
            try { SetupFinderPanel(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] find chains panel failed: " + e); }
            try { SetupTree(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] chain tree failed: " + e); }
            // Last, so the X sits above the runtime-built UI.
            try { SetupCloseX(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] close button failed: " + e); }
            // After everything is built: the height cap with its scroll bar, the fold-out sections, the "?" chips.
            try { SetupChrome(); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] window sections failed: " + e); }

            // Hidden until the plugin button is clicked.
            window.SetActive(false);
        }

        static void SetToggleLabel(Toggle t, string text)
        {
            if (t == null) return;
            Text lt = t.GetComponentInChildren<Text>(true);
            if (lt != null) lt.text = text;
        }

        // The shared X at the top-right closes the window (PluginChrome.cs). The baked bottom
        // Close is hidden and Bones / Remove / Reload / Save spread over its space.
        void SetupCloseX()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            ClearOfCloseX(wrt, window.transform.Find("Title") as RectTransform, true);
            PluginChrome.EnsureCloseX(wrt, OnCloseClicked, uiFont);
            PluginChrome.HideOtherClose(wrt, "Button_Close");
            PluginChrome.AddBackupButtons(window, "PhysBones", BackupPaths(), SaveConfig, SetStatus);
        }

        // Everything below the title bar and the status line scrolls when the window would be taller than the
        // screen; the rows are folded into sections (see PluginChrome.cs: CapWindow, TitleTree, HelpChips).
        void SetupChrome()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            PluginChrome.CapOptions o = new PluginChrome.CapOptions();
            o.HeaderHeight = SH_TOP;
            o.Pinned = new string[] { "Title", "Label_Status" };
            o.Keep = new string[] { "Tree_Panel", "Tree_Blocker", "Find_Panel", "Grp_Picker" };
            PluginChrome.CapWindow(wrt, o);

            sections = new PluginChrome.TitleTree(wrt, "[PhysBones] ", SECTIONS_FILE, uiFont);
            sections.Add("start", "Start here", "SH_Find", true)
                .Add("chain", "Chain settings", "Lbl_Chain", false)
                .Add("save", "Chains and saving", "Button_Bones", false)
                .Add("colliders", "Colliders", "Button_ImportColliders", false)
                .Add("wind", "Gentle wind", "Wind_Hint", false)
                .Add("groups", "Copy / paste and groups", "Grp_Clip", false)
                .Hide("SH_Toggle", "Wind_Divider", "Grp_Divider", "Grp_Title");
            sections.Build();
            UpdateWindHeader();

            Dictionary<string, string> tips = BuildTips();
            mainHelp = PluginChrome.HelpChips.Attach(wrt, "[PhysBones] ", uiFont, tips);
            mainHelp.AddAll();
            Transform wb = PluginChrome.FindDeep(wrt, "SH_WarnBtn");
            if (wb != null) mainHelp.Add((RectTransform)wb, "SH_WarnBtn");
            sideHelp.Clear();
            RectTransform fp = finderPanel != null ? finderPanel.GetComponent<RectTransform>() : null;
            if (fp != null) { findHelp = PluginChrome.HelpChips.Attach(fp, "[PhysBones] ", uiFont, tips); findHelp.AddAll(); sideHelp.Add(findHelp); }
            RectTransform pk = picker != null ? picker.GetComponent<RectTransform>() : null;
            if (pk != null) { PluginChrome.HelpChips ph = PluginChrome.HelpChips.Attach(pk, "[PhysBones] ", uiFont, tips); ph.AddAll(); sideHelp.Add(ph); }
            mainHelp.Report();
        }

        // After the bone browser exists (it is made after the main window): its "?" chips, then the one summary of
        // texts that no control used.
        void FinishHelp()
        {
            try
            {
                Dictionary<string, string> tips = BuildTips();
                if (boneWindow != null)
                {
                    PluginChrome.HelpChips bh = PluginChrome.HelpChips.Attach(boneWindow.GetComponent<RectTransform>(), "[PhysBones] ", uiFont, tips);
                    bh.AddAll();
                    sideHelp.Add(bh);
                }
                if (mainHelp == null) return;
                List<PluginChrome.HelpChips> all = new List<PluginChrome.HelpChips>(sideHelp);
                all.Add(mainHelp);
                // the list in the Find panel is rebuilt each time, so its headings get their chips then
                PluginChrome.LogUnusedTips("[PhysBones] ", tips, all, new string[] { "Find_Found", "Find_Done", "Find_Kind" });
            }
            catch (Exception e) { Debug.LogWarning("[PhysBones] help summary failed: " + e.Message); }
        }

        readonly List<PluginChrome.HelpChips> sideHelp = new List<PluginChrome.HelpChips>();

        // The file Save writes: what Back up copies and Restore puts back.
        static string[] BackupPaths()
        {
            return new string[] { Path.Combine(Application.persistentDataPath, CONFIG_FILE) };
        }

        // The update badge sits at x (W-156)..(W-44) of the header, over the right half of the
        // centred title: the title goes left-aligned into the space left of the badge.
        void OnUpdateBadge(RectTransform badge)
        {
            if (window == null || badge == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            RectTransform title = window.transform.Find("Title") as RectTransform;
            if (wrt == null || title == null) return;
            float badgeLeft, top, right, bottom;
            BoxInPanel(wrt, badge, out badgeLeft, out top, out right, out bottom);
            const float left = 12f;   // the window's content padding
            title.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, left, Mathf.Max(0f, badgeLeft - 6f - left));
            Text tt = title.GetComponent<Text>();
            if (tt == null) return;
            tt.alignment = TextAnchor.MiddleLeft;
            // Same text, smaller if it would run under the badge (the badge is wider while it
            // says "Restart VNyan to finish").
            float avail = Mathf.Max(0f, badgeLeft - 6f - left);
            if (titleBaseSize <= 0) titleBaseSize = tt.fontSize;
            tt.resizeTextForBestFit = false;
            tt.horizontalOverflow = HorizontalWrapMode.Overflow;
            int size = titleBaseSize;
            tt.fontSize = size;
            while (size > 8 && tt.preferredWidth > avail)
            {
                size--;
                tt.fontSize = size;
            }
        }

        int titleBaseSize;

        // Narrows a header control that reaches under the X (x W-38..W-12, y 8..32) so it ends
        // 4 px left of it. keepCentre trims the left side by the same amount, so centred text
        // stays centred. Only for direct children of the panel.
        static void ClearOfCloseX(RectTransform panel, RectTransform rt, bool keepCentre)
        {
            if (panel == null || rt == null || rt.parent != panel) return;
            float left, top, right, bottom;
            BoxInPanel(panel, rt, out left, out top, out right, out bottom);
            float xLeft = panel.rect.width - PluginChrome.XInset - PluginChrome.XSize - 4f;
            if (right <= xLeft || bottom <= PluginChrome.XTop || top >= PluginChrome.XTop + PluginChrome.XHeight) return;
            if (keepCentre) left += right - xLeft;
            if (xLeft - left < 20f) return;
            rt.SetInsetAndSizeFromParentEdge(RectTransform.Edge.Left, left, xLeft - left);
        }

        // A control's box in the panel, measured from the panel's top-left corner (y down).
        static void BoxInPanel(RectTransform panel, RectTransform rt, out float left, out float top, out float right, out float bottom)
        {
            Vector3[] c = new Vector3[4];
            rt.GetWorldCorners(c);
            Rect pr = panel.rect;
            Vector3 bl = panel.InverseTransformPoint(c[0]);
            Vector3 tr = panel.InverseTransformPoint(c[2]);
            left = bl.x - pr.xMin;
            right = tr.x - pr.xMin;
            top = pr.yMax - tr.y;
            bottom = pr.yMax - bl.y;
        }

        T FindControl<T>(string name) where T : Component
        {
            return FindIn<T>(window, name);
        }

        T FindIn<T>(GameObject root, string name) where T : Component
        {
            if (root == null) return null;
            Transform t = FindDeep(root.transform, name);
            if (t == null) return null;
            return t.GetComponent<T>();
        }

        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        void WireButton(string name, UnityEngine.Events.UnityAction action)
        {
            Button b = FindControl<Button>(name);
            if (b != null) b.onClick.AddListener(action);
        }

        // Rebuild the chain dropdown options from the current config and reselect.
        void RefreshChainList()
        {
            if (config == null) return;

            if (enabledToggle != null || disableNativeToggle != null || scopeNativeToggle != null)
            {
                suppressCallbacks = true;
                if (enabledToggle != null)
                    enabledToggle.isOn = config.settings != null && config.settings.enabled;
                if (disableNativeToggle != null)
                    disableNativeToggle.isOn = config.settings != null && config.settings.disableNativePhysics;
                if (scopeNativeToggle != null)
                    scopeNativeToggle.isOn = config.settings != null && config.settings.nativePhysicsScoped;
                suppressCallbacks = false;
            }

            RefreshWindUI();

            // The picker at the top is a folder tree (PhysBoneTree.cs); keep what was shown when the
            // window is reopened, as long as it still exists.
            if (editGroup != null && (config.groups == null || !config.groups.Contains(editGroup))) editGroup = null;
            if (editGroup != null) { SyncEditGroup(); if (selectedChain != null) PushChainToUI(); else UpdateTreeCaption(); }
            else if (selectedChain != null && config.chains != null && config.chains.Contains(selectedChain))
                SelectChain(config.chains.IndexOf(selectedChain));
            else if (config.chains != null && config.chains.Count > 0) SelectChain(FirstWorkingChainIndex());
            else { selectedChain = null; UpdateTreeCaption(); }
        }

        // True once the user picked a chain or group; before that the shown chain follows what the model really has.
        bool userPickedChain;

        // The first chain of the file that is running on this model; the first in the file when none is (or no model yet).
        int FirstWorkingChainIndex()
        {
            if (config == null || config.chains == null) return 0;
            for (int i = 0; i < config.chains.Count; i++)
                for (int k = 0; k < chains.Count; k++)
                    if (config.chains[i] != null && chains[k].name == config.chains[i].name) return i;
            return 0;
        }

        bool ChainIsRunning(ChainConfig c)
        {
            if (c == null) return false;
            for (int k = 0; k < chains.Count; k++) if (chains[k].name == c.name) return true;
            return false;
        }

        void OnChainSelected(int index)
        {
            if (suppressCallbacks) return;
            SelectChain(index);
        }

        void SelectChain(int index)
        {
            editGroup = null;
            if (config == null || config.chains == null ||
                index < 0 || index >= config.chains.Count)
            {
                selectedChain = null;
                return;
            }
            selectedChain = config.chains[index];
            PushChainToUI();
        }

        // Set every slider/toggle to match the selected chain (without firing callbacks).
        void PushChainToUI()
        {
            if (selectedChain == null) return;
            suppressCallbacks = true;

            SetSlider("pull", selectedChain.pull);
            SetSlider("spring", selectedChain.spring);
            SetSlider("stiffness", selectedChain.stiffness);
            SetSlider("gravity", selectedChain.gravity);
            SetSlider("gravityFalloff", selectedChain.gravityFalloff);
            SetSlider("immobile", selectedChain.immobile);
            SetSlider("maxAngle", selectedChain.maxAngle);
            SetSlider("radius", selectedChain.radius);
            SetSlider("maxStretch", selectedChain.maxStretch);

            if (limitToggle != null)
                limitToggle.isOn = string.Equals(selectedChain.limitType, "angle",
                    StringComparison.OrdinalIgnoreCase);

            suppressCallbacks = false;
            RefreshIgnoreWindToggle();
            RefreshGroupUI();
        }

        void SetSlider(string key, float value)
        {
            Slider s;
            if (sliders.TryGetValue(key, out s) && s != null)
                s.value = value;
            UpdateValueLabel(key, value);
        }

        void UpdateValueLabel(string key, float value)
        {
            Text t;
            if (valueLabels.TryGetValue(key, out t) && t != null)
                t.text = value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        void OnSliderChanged(string key, float v)
        {
            if (suppressCallbacks || selectedChain == null) return;

            SetTuningValue(selectedChain, key, v);
            // Chains of a group picked at the top, or sharing a linked group, follow the edit.
            foreach (ChainConfig peer in EditPeers()) SetTuningValue(peer, key, v);
            UpdateValueLabel(key, v);
            // PhysBoneChain reads ChainConfig live each substep, so this is instant.
        }

        void OnEnabledToggled(bool on)
        {
            if (suppressCallbacks) return;
            if (config != null && config.settings != null) config.settings.enabled = on;
            // Turning the plugin off puts the chains' bones back at rest and restores native
            // physics; turning it on re-applies the override and binds again, so the chains start
            // from the rest pose and not from what was left on the bones.
            if (on) RebindAll();
            else
            {
                RestoreChainBones();
                ApplyNativePhysicsOverride();
            }
        }

        void OnDisableNativeToggled(bool on)
        {
            if (suppressCallbacks) return;
            if (config != null && config.settings != null) config.settings.disableNativePhysics = on;
            RebindAll();
        }

        void OnScopeNativeToggled(bool on)
        {
            if (suppressCallbacks) return;
            if (config != null && config.settings != null) config.settings.nativePhysicsScoped = on;
            RebindAll();
        }

        void OnLimitToggled(bool on)
        {
            if (suppressCallbacks || selectedChain == null) return;
            selectedChain.limitType = on ? "angle" : "none";
            foreach (ChainConfig peer in EditPeers()) peer.limitType = selectedChain.limitType;
        }

        void OnReloadClicked()
        {
            LoadConfig();
            RebindAll();
            undoList.Clear();
            RefreshChainList();
            RefreshGroupUI();
            RebuildPickerRows();
            // The Find chains list would still show chains the file no longer has.
            if (finderPanel != null && finderPanel.activeSelf && boundAvatar != null) { ScanFind(); RebuildFindRows(); }
            SetStatus("Reloaded " + Path.GetFileName(configPath));
        }

        // Remove the currently selected chain (e.g. one added by mistake).
        void OnRemoveClicked()
        {
            if (config == null || config.chains == null || config.chains.Count == 0)
            {
                SetStatus("nothing to remove");
                return;
            }
            if (editGroup != null)
            {
                SetStatus("a whole group is picked: pick one chain at the top to remove it (Delete below removes only the group)");
                return;
            }
            if (selectedChain == null)
            {
                SetStatus("no chain selected");
                return;
            }

            int idx = config.chains.IndexOf(selectedChain);
            if (idx < 0 || idx >= config.chains.Count)
            {
                SetStatus("no chain selected");
                return;
            }

            string removed = selectedChain.name;
            config.chains.RemoveAt(idx);
            if (ChainByName(removed) == null) ForgetInGroups(removed);
            RebuildPickerRows();

            RebindAll();
            RefreshChainList();

            // Reselect a sensible neighbour so the window keeps showing a valid chain.
            if (config.chains.Count > 0) SelectChain(Mathf.Clamp(idx, 0, config.chains.Count - 1));

            SetStatus("removed chain '" + removed + "'. Save to keep this change");
        }

        void OnSaveClicked()
        {
            SaveConfig();
        }

        void OnCloseClicked()
        {
            if (window != null) window.SetActive(false);
        }

        void OnImportColliders()
        {
            try
            {
                string wsDir = Path.Combine(Application.persistentDataPath, "WeightStudio");
                string chosen = NativeFileDialog.OpenFile(
                    "Import Colliders: pick a Weight Studio sidecar file",
                    Directory.Exists(wsDir) ? wsDir : Application.persistentDataPath,
                    "PhysBones collider sidecar (*.physbones.json)", "*.physbones.json");

                if (string.IsNullOrEmpty(chosen)) { SetStatus("Import cancelled."); return; }

                string json = File.ReadAllText(chosen);
                PhysBoneConfig imported = JsonConvert.DeserializeObject<PhysBoneConfig>(json);
                if (imported == null || imported.colliders == null || imported.colliders.Count == 0)
                {
                    SetStatus("No colliders in " + Path.GetFileName(chosen));
                    return;
                }

                if (config == null) config = new PhysBoneConfig();
                if (config.colliders == null) config.colliders = new List<ColliderConfig>();

                // name -> index of existing collider, so re-imports replace rather than skip
                Dictionary<string, int> existing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < config.colliders.Count; i++)
                    if (config.colliders[i] != null && !string.IsNullOrEmpty(config.colliders[i].name))
                        existing[config.colliders[i].name] = i;

                int added = 0, replaced = 0;
                List<string> importedNames = new List<string>();
                for (int i = 0; i < imported.colliders.Count; i++)
                {
                    ColliderConfig cc = imported.colliders[i];
                    if (cc == null) continue;
                    if (!string.IsNullOrEmpty(cc.name)) importedNames.Add(cc.name);
                    int at;
                    if (!string.IsNullOrEmpty(cc.name) && existing.TryGetValue(cc.name, out at))
                    { config.colliders[at] = cc; replaced++; continue; }
                    config.colliders.Add(cc);
                    if (!string.IsNullOrEmpty(cc.name)) existing[cc.name] = config.colliders.Count - 1;
                    added++;
                }

                // A chain only collides with colliders named in its own list, so attach the
                // imported set to every chain, otherwise the import has no effect.
                int attached = 0;
                if (config.chains != null)
                {
                    foreach (ChainConfig chc in config.chains)
                    {
                        if (chc == null) continue;
                        if (chc.colliders == null) chc.colliders = new List<string>();
                        HashSet<string> have = new HashSet<string>(chc.colliders, StringComparer.OrdinalIgnoreCase);
                        foreach (string cn in importedNames)
                            if (have.Add(cn)) { chc.colliders.Add(cn); attached++; }
                    }
                }

                RebindAll();
                string msg = "Imported " + added + " new collider(s) from " + Path.GetFileName(chosen);
                if (replaced > 0) msg += " (" + replaced + " replaced with new values)";
                if (attached > 0) msg += ", attached to all chains";
                msg += ". Save to keep";
                SetStatus(msg);
            }
            catch (Exception e)
            {
                Debug.LogError("[PhysBones] import colliders failed: " + e.Message);
                SetStatus("Import failed: " + e.Message);
            }
        }

        void OnClearColliders()
        {
            int n = (config != null && config.colliders != null) ? config.colliders.Count : 0;
            if (n == 0) { SetStatus("No colliders to remove."); return; }
            config.colliders.Clear();
            if (config.chains != null)
                foreach (ChainConfig chc in config.chains)
                    if (chc != null && chc.colliders != null) chc.colliders.Clear();
            RebindAll();
            SetStatus("Removed " + n + " collider(s) from all chains. Save to keep");
        }

        void CreateGLMat()
        {
            // "Hidden/Internal-Colored" is often stripped from player builds (VNyan is one),
            // so fall back to shaders a uGUI app always ships.
            Shader sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("UI/Default");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            if (sh == null) { Debug.LogWarning("[PhysBones] No GL shader found, collider viz unavailable"); return; }
            glMat = new Material(sh);
            glMat.hideFlags = HideFlags.HideAndDontSave;
            glMat.SetInt("_ZWrite", 0);
            glMat.SetInt("_ZTest", 8); // Always, visible through avatar mesh
            glMat.SetInt("_Cull", 0);
            Debug.Log("[PhysBones] GL collider material using shader: " + sh.name);
        }

        void OnDestroy()
        {
            if (glMat != null) Destroy(glMat);
        }

        void OnToggleColliders()
        {
            showColliders = !showColliders;
            if (showCollidersText != null)
                showCollidersText.text = showColliders ? "Hide Colliders" : "Show Colliders";
            Debug.Log("[PhysBones] ShowColliders toggled -> " + showColliders
                + " (glMat=" + (glMat != null ? glMat.shader.name : "NULL")
                + ", colliders=" + (runtimeColliders != null ? runtimeColliders.Count : 0) + ")");
            SetStatus(showColliders ? "Collider viz ON: colliders drawn as wireframes" : "Collider viz OFF");
        }

        void OnRenderObject()
        {
            if (!showColliders || glMat == null) return;
            if (runtimeColliders == null || runtimeColliders.Count == 0) return;

            glMat.SetPass(0);
            GL.PushMatrix();
            GL.Begin(GL.LINES);

            for (int i = 0; i < runtimeColliders.Count; i++)
            {
                PhysBoneCollider col = runtimeColliders[i];
                switch (col.type)
                {
                    case ColliderType.Sphere:
                        GL.Color(new Color(0f, 1f, 0.85f, 1f));
                        DrawWireSphereGL(col.GetWorldCenter(), col.radius, 20);
                        break;
                    case ColliderType.Capsule:
                        GL.Color(new Color(1f, 0.85f, 0f, 1f));
                        DrawWireCapsuleGL(col, 16);
                        break;
                    case ColliderType.Plane:
                        GL.Color(new Color(1f, 0.5f, 0f, 1f));
                        DrawWirePlaneGL(col);
                        break;
                }
            }

            GL.End();
            GL.PopMatrix();
        }

        static void DrawWireCircleGL(Vector3 center, Vector3 normal, float r, int segs)
        {
            Vector3 u = Vector3.Cross(normal, Vector3.up);
            if (u.sqrMagnitude < 0.001f) u = Vector3.Cross(normal, Vector3.forward);
            u.Normalize();
            Vector3 v = Vector3.Cross(normal, u).normalized;
            float step = 2f * Mathf.PI / segs;
            Vector3 prev = center + u * r;
            for (int i = 1; i <= segs; i++)
            {
                float a = i * step;
                Vector3 next = center + (Mathf.Cos(a) * u + Mathf.Sin(a) * v) * r;
                GL.Vertex(prev);
                GL.Vertex(next);
                prev = next;
            }
        }

        static void DrawWireSphereGL(Vector3 center, float r, int segs)
        {
            DrawWireCircleGL(center, Vector3.up, r, segs);
            DrawWireCircleGL(center, Vector3.right, r, segs);
            DrawWireCircleGL(center, Vector3.forward, r, segs);
        }

        static void DrawWireCapsuleGL(PhysBoneCollider col, int segs)
        {
            Vector3 a, b;
            col.GetCapsuleEndpoints(out a, out b);
            float r = col.radius;
            Vector3 ax = b - a;
            if (ax.sqrMagnitude < 1e-8f) { DrawWireSphereGL(a, r, segs); return; }
            ax.Normalize();

            DrawWireCircleGL(a, ax, r, segs);
            DrawWireCircleGL(b, ax, r, segs);

            Vector3 u = Vector3.Cross(ax, Vector3.up);
            if (u.sqrMagnitude < 0.001f) u = Vector3.Cross(ax, Vector3.forward);
            u.Normalize();
            Vector3 v = Vector3.Cross(ax, u).normalized;

            GL.Vertex(a + u * r); GL.Vertex(b + u * r);
            GL.Vertex(a - u * r); GL.Vertex(b - u * r);
            GL.Vertex(a + v * r); GL.Vertex(b + v * r);
            GL.Vertex(a - v * r); GL.Vertex(b - v * r);
        }

        static void DrawWirePlaneGL(PhysBoneCollider col)
        {
            Vector3 c = col.GetWorldCenter();
            Vector3 n = col.GetWorldAxis();
            Vector3 u = Vector3.Cross(n, Vector3.up);
            if (u.sqrMagnitude < 0.001f) u = Vector3.Cross(n, Vector3.forward);
            u.Normalize();
            Vector3 v = Vector3.Cross(n, u).normalized;
            const float sz = 0.15f;
            for (int i = -2; i <= 2; i++)
            {
                float t = i * sz * 0.5f;
                GL.Vertex(c + u * sz + v * t); GL.Vertex(c - u * sz + v * t);
                GL.Vertex(c + v * sz + u * t); GL.Vertex(c - v * sz + u * t);
            }
            GL.Vertex(c); GL.Vertex(c + n * sz * 1.5f);
        }

        void SetStatus(string msg)
        {
            if (statusLabel != null) statusLabel.text = msg;
            Debug.Log("[PhysBones] " + msg);
        }

        // ----- bone browser (hierarchy picker) -----

        void SetupBoneBrowser()
        {
            if (boneBrowserPrefab == null) return;
            try
            {
                boneWindow = (GameObject)VNyanInterface.VNyanInterface.VNyanUI.instantiateUIPrefab(boneBrowserPrefab);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhysBones] instantiateUIPrefab (bone browser) failed: " + e.Message);
                boneWindow = null;
            }
            if (boneWindow == null) return;

            RectTransform brt = boneWindow.GetComponent<RectTransform>();
            if (brt != null) brt.anchoredPosition = new Vector2(0f, 0f);
            try { SetupBoneFollow(brt); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] bone browser placement failed: " + e); }

            boneStatus = FindIn<Text>(boneWindow, "Label_BoneStatus");
            boneContent = FindIn<RectTransform>(boneWindow, "BoneContent");

            Button close = FindIn<Button>(boneWindow, "Button_BoneClose");
            if (close != null) close.onClick.AddListener(CloseBoneBrowser);
            try { SetupBoneCloseX(brt, close); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] bone browser close button failed: " + e); }
            try { SetupBodyPickUI(brt); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] bone browser body-bone box failed: " + e); }
            try { FitBoneBrowserLayout(brt); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] bone browser height failed: " + e); }

            boneWindow.SetActive(false);
        }

        float boneFullHeight;

        // The bone browser sits beside the main window like the other side panels (right if there is room, else left,
        // always on the screen) and is as tall as the window. It no longer drags by itself.
        void SetupBoneFollow(RectTransform brt)
        {
            if (brt == null || window == null) return;
            WindowDrag d = boneWindow.GetComponent<WindowDrag>();
            if (d != null) d.enabled = false;
            PluginChrome.FollowWindow(brt, window.GetComponent<RectTransform>(), 420f);
        }

        // The list follows the window's height, so the window can be made shorter than its built size.
        void FitBoneBrowserLayout(RectTransform brt)
        {
            RectTransform sv = FindIn<RectTransform>(boneWindow, "BoneScrollView");
            if (sv != null && brt != null)
            {
                float l, st, r, b;
                BoxInPanel(brt, sv, out l, out st, out r, out b);
                PluginChrome.Stretch(sv, l, st, brt.rect.width - r, 12f);
                ScrollRect sr = sv.GetComponent<ScrollRect>();
                if (sr != null) PluginChrome.AddScrollBar(sr);
            }
            boneFullHeight = brt != null ? brt.rect.height : 0f;
        }

        void OnBonesClicked()
        {
            if (boneWindow == null)
            {
                SetStatus("bone browser unavailable (prefab missing)");
                return;
            }

            bool show = !boneWindow.activeSelf;
            boneWindow.SetActive(show);
            if (show)
            {
                boneWindow.transform.SetAsLastSibling();
                EnsureAvatar();
                RebuildBoneTree();
            }
        }

        void CloseBoneBrowser()
        {
            if (boneWindow != null) boneWindow.SetActive(false);
        }

        // The shared X closes the bone browser. The old Close had a row of its own under the
        // status line: it is hidden and the bone list grows up into that row.
        void SetupBoneCloseX(RectTransform brt, Button oldClose)
        {
            if (brt == null) return;
            ClearOfCloseX(brt, boneWindow.transform.Find("Title") as RectTransform, true);
            PluginChrome.EnsureCloseX(brt, CloseBoneBrowser, uiFont);
            if (oldClose == null || PluginChrome.HideOtherClose(brt, "Button_BoneClose") == 0) return;
            RectTransform scroll = FindIn<RectTransform>(boneWindow, "BoneScrollView");
            if (scroll == null) return;
            float l, closeTop, r, b, scrollTop;
            BoxInPanel(brt, (RectTransform)oldClose.transform, out l, out closeTop, out r, out b);
            BoxInPanel(brt, scroll, out l, out scrollTop, out r, out b);
            float grow = scrollTop - closeTop;
            if (grow > 0f) scroll.offsetMax = new Vector2(scroll.offsetMax.x, scroll.offsetMax.y + grow);
        }

        void SetBoneStatus(string msg)
        {
            if (boneStatus != null) boneStatus.text = msg;
        }

        const float BONE_ROW_H = 22f;
        const float BONE_INDENT = 14f;

        // Regenerate the collapsible tree under BoneContent for the current avatar.
        void RebuildBoneTree()
        {
            if (boneContent == null) return;

            // Clear existing rows.
            for (int i = boneContent.childCount - 1; i >= 0; i--)
                Destroy(boneContent.GetChild(i).gameObject);

            if (boundAvatar == null)
            {
                SetBoneStatus("no avatar loaded");
                boneContent.sizeDelta = new Vector2(0f, 0f);
                return;
            }

            // Reset expansion state when the avatar changes; expand the root by default.
            if (!ReferenceEquals(boneTreeAvatar, boundAvatar))
            {
                boneExpanded.Clear();
                boneTreeAvatar = boundAvatar;
                boneExpanded[boundAvatar.transform] = true;
            }

            float y = 0f;
            AddBoneRow(boundAvatar.transform, 0, ref y);

            boneContent.sizeDelta = new Vector2(0f, y);
            SetBoneStatus("avatar '" + boundAvatar.name + "': click a bone to add a chain");
        }

        // Recursively emit a row for 'bone' and (if expanded) its children. 'y' grows downward.
        void AddBoneRow(Transform bone, int depth, ref float y)
        {
            bool hasChildren = bone.childCount > 0;
            bool expanded;
            if (!boneExpanded.TryGetValue(bone, out expanded)) expanded = false;

            float indent = depth * BONE_INDENT;

            GameObject row = new GameObject("Row_" + bone.name, typeof(RectTransform));
            RectTransform rrt = row.GetComponent<RectTransform>();
            rrt.SetParent(boneContent, false);
            rrt.anchorMin = new Vector2(0f, 1f);
            rrt.anchorMax = new Vector2(1f, 1f);
            rrt.pivot = new Vector2(0f, 1f);
            rrt.offsetMin = new Vector2(0f, 0f);
            rrt.offsetMax = new Vector2(0f, 0f);
            rrt.anchoredPosition = new Vector2(0f, -y);
            rrt.sizeDelta = new Vector2(0f, BONE_ROW_H);

            // Expand/collapse toggle (only when there are children).
            if (hasChildren)
            {
                Transform captured = bone;
                MakeRuntimeButton(row.transform, expanded ? "-" : "+",
                    indent, 0f, BONE_INDENT + 2f, BONE_ROW_H,
                    new Color(0.25f, 0.25f, 0.30f, 1f), Color.white, 13,
                    delegate { ToggleBoneExpanded(captured); });
            }

            // Select button (the bone name). Picks this bone as a new chain root.
            Transform pick = bone;
            float nameX = indent + BONE_INDENT + 4f;
            string label = bone.name + (hasChildren ? "" : "  •");
            MakeRuntimeButton(row.transform, label,
                nameX, 0f, 1000f, BONE_ROW_H,
                new Color(0f, 0f, 0f, 0.0f), new Color(0.85f, 0.9f, 1f, 1f), 13,
                delegate { OnBonePicked(pick); });

            y += BONE_ROW_H;

            if (hasChildren && expanded)
                for (int i = 0; i < bone.childCount; i++)
                    AddBoneRow(bone.GetChild(i), depth + 1, ref y);
        }

        void ToggleBoneExpanded(Transform bone)
        {
            bool cur;
            if (!boneExpanded.TryGetValue(bone, out cur)) cur = false;
            boneExpanded[bone] = !cur;
            RebuildBoneTree();
        }

        // A bone was chosen: add a new chain rooted at it and refresh the tuning window.
        void OnBonePicked(Transform bone)
        {
            if (bone == null || config == null) return;
            if (config.chains == null) config.chains = new List<ChainConfig>();

            // A chain on a body bone (Hips, Chest, arms, legs, head...), or on a bone that holds
            // one, resets and moves the whole body below it: refused unless the box under the list
            // is ticked.
            bool holdsOnly;
            string body = BoneUtil.BodyBoneName(bone, boundAnimator, out holdsOnly);
            if (body != null && !allowBodyPick)
            {
                SetBoneStatus(BodyRefusal(bone.name, body, holdsOnly));
                SetStatus("not added: " + bone.name + " is a body bone and would move the whole model");
                Debug.LogWarning("[PhysBones] refused body bone '" + bone.name + "' (" + body + (holdsOnly ? ", holds it" : "") + ")");
                return;
            }

            ChainConfig ch = new ChainConfig();
            ch.name = UniqueChainName(bone.name);
            ch.rootBone = bone.name;
            if (body != null)
            {
                ch.allowBodyBone = true;
                Debug.LogWarning("[PhysBones] body bone '" + bone.name + "' (" + body + ") added on purpose");
            }
            config.chains.Add(ch);

            RebindAll();
            RefreshChainList();
            RebuildPickerRows();

            // Select the newly added chain in the tuning window.
            SelectChain(config.chains.Count - 1);

            SetBoneStatus("added chain '" + ch.name + "': tune it in the main window, then Save");
            SetStatus("added chain '" + ch.name + "' (root: " + ch.rootBone + ")");
        }

        string UniqueChainName(string baseName)
        {
            if (string.IsNullOrEmpty(baseName)) baseName = "chain";
            if (!ChainNameExists(baseName)) return baseName;
            for (int n = 2; n < 1000; n++)
            {
                string candidate = baseName + " " + n;
                if (!ChainNameExists(candidate)) return candidate;
            }
            return baseName + " " + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        bool ChainNameExists(string name)
        {
            if (config == null || config.chains == null) return false;
            for (int i = 0; i < config.chains.Count; i++)
            {
                ChainConfig c = config.chains[i];
                if (c != null && string.Equals(c.name, name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // Build a flat-colored Button with a Text label at runtime (no builtin sprites needed).
        void MakeRuntimeButton(Transform parent, string label, float x, float y, float w, float h,
            Color bgColor, Color textColor, int fontSize, UnityEngine.Events.UnityAction onClick)
        {
            GameObject go = new GameObject("Btn", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);

            Image img = go.GetComponent<Image>();
            img.color = bgColor;

            Button btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            if (onClick != null) btn.onClick.AddListener(onClick);

            GameObject txt = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            RectTransform trt = txt.GetComponent<RectTransform>();
            trt.SetParent(go.transform, false);
            trt.anchorMin = new Vector2(0f, 0f);
            trt.anchorMax = new Vector2(1f, 1f);
            trt.offsetMin = new Vector2(4f, 0f);
            trt.offsetMax = new Vector2(-2f, 0f);
            Text t = txt.GetComponent<Text>();
            t.text = label;
            t.font = uiFont;
            t.fontSize = fontSize;
            t.color = textColor;
            t.alignment = TextAnchor.MiddleLeft;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        // ----- avatar binding -----

        void EnsureAvatar()
        {
            GameObject av = null;
            try { av = (GameObject)VNyanInterface.VNyanInterface.VNyanAvatar.getAvatarObject(); }
            catch { /* avatar not ready yet */ }

            if (av == null) { boundAvatar = null; return; }
            if (ReferenceEquals(av, boundAvatar)) return;

            boundAvatar = av;
            boundAnimator = av.GetComponentInChildren<Animator>();
            RebindAll();
            Debug.Log("[PhysBones] bound to avatar '" + av.name + "'");
        }

        void RebindAll()
        {
            RestoreChainBones();
            chains.Clear();
            chainRoots.Clear();
            poseBook.Clear();
            nativeRoots.Clear();
            runtimeColliders.Clear();
            colliderMap.Clear();
            bodyWarn.Clear();
            missingChains.Clear();
            starterMissing.Clear();
            starterChains.Clear();
            nativeOverlap = 0;

            if (boundAvatar == null || config == null) { RefreshTopWarn(); return; }

            Vector3 gravityDir = BoneUtil.ToVector3(config.settings.gravityDir, Vector3.down);
            if (gravityDir.sqrMagnitude < 1e-8f) gravityDir = Vector3.down;
            int substeps = Mathf.Clamp(config.settings.substeps, 1, 8);

            if (config.colliders != null)
            {
                foreach (ColliderConfig cc in config.colliders)
                {
                    PhysBoneCollider col = BuildCollider(cc);
                    if (col == null) continue;
                    runtimeColliders.Add(col);
                    if (!string.IsNullOrEmpty(cc.name))
                        colliderMap[cc.name.ToLowerInvariant()] = col;
                }
            }

            // Two-phase bind: resolve every chain's root first so the native-physics override
            // (which scopes by chain roots) can run before Bind() captures each chain's rest
            // pose. Binding first meant the "rest pose" was whatever deflected pose a live
            // native sim happened to be holding at that instant, leaving it sagged or mid-swing.
            List<ChainConfig> pendCfg = new List<ChainConfig>();
            List<Transform> pendRoot = new List<Transform>();
            List<HashSet<string>> pendIgnore = new List<HashSet<string>>();
            List<List<PhysBoneCollider>> pendCols = new List<List<PhysBoneCollider>>();

            if (config.chains != null)
            {
                foreach (ChainConfig ch in config.chains)
                {
                    Transform rootT = BoneUtil.Find(boundAvatar.transform, boundAnimator, ch.rootBone);
                    if (rootT == null)
                    {
                        Debug.LogWarning(string.Format(
                            "[PhysBones] chain '{0}': rootBone '{1}' not found", ch.name, ch.rootBone));
                        missingChains.Add(ch.name);
                        if (IsStarterChain(ch)) { starterChains.Add(ch.name); starterMissing.Add(ch.name); }
                        continue;
                    }

                    if (IsStarterChain(ch))
                    {
                        starterChains.Add(ch.name);
                        Debug.LogWarning("[PhysBones] chain '" + ch.name + "' is an example the installer copied in (found on this model and running)");
                    }

                    // A chain on a body bone moves everything below it. Added on purpose it runs;
                    // switched off it is skipped; in an older file (neither) it runs, with a warning.
                    bool holdsOnly;
                    string body = BoneUtil.BodyBoneName(rootT, boundAnimator, out holdsOnly);
                    if (body != null)
                    {
                        if (ch.allowBodyBone.HasValue && !ch.allowBodyBone.Value)
                        {
                            Debug.LogWarning("[PhysBones] chain '" + ch.name + "' starts on a body bone (" + body + ") and is switched off");
                            continue;
                        }
                        if (ch.allowBodyBone != true)
                        {
                            bodyWarn.Add(ch.name);
                            Debug.LogWarning("[PhysBones] WARNING chain '" + ch.name + "' starts on a body bone (" + body
                                + "): it can freeze or shake your whole model. Remove it, or press Calm down");
                        }
                    }

                    HashSet<string> ignore = new HashSet<string>();
                    if (ch.ignore != null)
                        foreach (string ig in ch.ignore)
                            if (!string.IsNullOrEmpty(ig)) ignore.Add(ig.ToLowerInvariant());

                    List<PhysBoneCollider> cols = new List<PhysBoneCollider>();
                    if (ch.colliders != null)
                        foreach (string cn in ch.colliders)
                        {
                            PhysBoneCollider c;
                            if (!string.IsNullOrEmpty(cn) &&
                                colliderMap.TryGetValue(cn.ToLowerInvariant(), out c))
                                cols.Add(c);
                        }

                    pendCfg.Add(ch);
                    pendRoot.Add(rootT);
                    pendIgnore.Add(ignore);
                    pendCols.Add(cols);
                    chainRoots.Add(rootT);
                }
            }

            ApplyNativePhysicsOverride();

            for (int i = 0; i < pendCfg.Count; i++)
            {
                PhysBoneChain chain = new PhysBoneChain(pendCfg[i]);
                chain.substeps = substeps;
                chain.gravityDir = gravityDir;
                chain.FollowPose = FollowsPose(pendRoot[i]);

                if (chain.Bind(pendRoot[i], pendIgnore[i], pendCols[i], poseBook))
                    chains.Add(chain);
                else
                    Debug.LogWarning(string.Format(
                        "[PhysBones] chain '{0}': no simulatable bones under '{1}'",
                        pendCfg[i].name, pendCfg[i].rootBone));
            }

            // Colliders on bones no chain moves are measured once per frame.
            HashSet<Transform> moved = new HashSet<Transform>();
            for (int i = 0; i < chains.Count; i++) chains[i].AddMovedBones(moved);
            PhysBoneCollider.MarkCacheable(runtimeColliders, moved);

            LogPoseFollow();

            // Until the user picks one, the shown chain is one this model really has, not a skipped one.
            if (!userPickedChain && editGroup == null && chains.Count > 0 && !ChainIsRunning(selectedChain))
            {
                int first = FirstWorkingChainIndex();
                if (config.chains != null && first >= 0 && first < config.chains.Count && ChainIsRunning(config.chains[first]))
                    SelectChain(first);
            }

            RefreshTopWarn();
        }

        // ----- native (VRM SpringBone / MagicaCloth / SPCR / DynamicBone) override -----

        // Restore anything we disabled, then (if requested and the plugin is enabled) disable
        // every native bone-physics component on the avatar so only our PhysBones drive the bones.
        void ApplyNativePhysicsOverride()
        {
            // Re-enable previously disabled components (refs may be stale after a rebind; null-safe).
            for (int i = 0; i < disabledNative.Count; i++)
                if (disabledNative[i] != null) disabledNative[i].enabled = true;
            disabledNative.Clear();
            nativeDisabled = false;

            nativeRoots.Clear();
            if (boundAvatar == null) return;

            bool want = config != null && config.settings != null
                        && config.settings.enabled && config.settings.disableNativePhysics;
            bool scoped = config != null && config.settings != null
                          && config.settings.nativePhysicsScoped;

            string[] tokens = GetNativeTokens();
            Behaviour[] comps = boundAvatar.GetComponentsInChildren<Behaviour>(true);
            int found = 0, off = 0, skippedScope = 0, overlap = 0;
            Dictionary<string, int> kinds = new Dictionary<string, int>();
            List<Transform> driven = new List<Transform>();
            for (int i = 0; i < comps.Length; i++)
            {
                Behaviour c = comps[i];
                if (c == null || c is PhysBonePlugin || c is WindowDrag) continue;
                if (!MatchesToken(c.GetType().Name, tokens)) continue;

                found++;
                int kn;
                kinds.TryGetValue(c.GetType().Name, out kn);
                kinds[c.GetType().Name] = kn + 1;

                // The chains whose bones this component moves.
                driven.Clear();
                bool known = chainRoots.Count == 0 || ChainRootsDrivenBy(c, driven);

                // Left running next to our chains: do they move the same bones?
                if (!want && c.enabled && driven.Count > 0 && config != null && config.settings != null
                    && config.settings.enabled) overlap++;

                if (!want || !c.enabled)
                {
                    if (c.enabled) for (int k = 0; k < driven.Count; k++) nativeRoots.Add(driven[k]);
                    continue;
                }

                if (scoped && driven.Count == 0)
                {
                    // Bones we could not find out are left to the component, with a note in the log
                    // (collider holders move no bones, so there is nothing to say about them).
                    if (!known && c.GetType().Name.ToLowerInvariant().IndexOf("collider") < 0)
                        Debug.LogWarning("[PhysBones] scoped: could not determine bones for "
                            + c.GetType().FullName + " on '" + c.gameObject.name + "', leaving it running");
                    skippedScope++;
                    continue;
                }

                c.enabled = false;
                RestoreNativeRest(c);
                disabledNative.Add(c);
                off++;
                Debug.Log("[PhysBones] disabled native physics: "
                    + c.GetType().FullName + " on '" + c.gameObject.name + "'");
            }

            nativeDisabled = want && off > 0;
            nativeOverlap = overlap;
            if (found > 0)
            {
                string list = "";
                foreach (KeyValuePair<string, int> kv in kinds) list += (list.Length > 0 ? ", " : "") + kv.Key + " x" + kv.Value;
                Debug.Log("[PhysBones] this model has its own physics: " + list
                    + (overlap > 0 ? " (" + overlap + " move bones under your chains)" : ""));
            }
            else Debug.Log("[PhysBones] this model has no physics of its own that this plugin knows");
            if (want)
                Debug.Log(string.Format(
                    "[PhysBones] native physics override ON ({0}): {1} matched, {2} disabled, {3} left (out of scope)",
                    scoped ? "scoped" : "all", found, off, skippedScope));
            else if (found > 0)
                Debug.Log(string.Format(
                    "[PhysBones] native physics override OFF: {0} native physics component(s) left running", found));

            RefreshPoseFollow();
            RefreshTopWarn();
        }

        // A physics component that is switched off leaves its bones as they were, bent or mid
        // swing, and a chain bound right after would take that for its rest pose. VRM spring bones
        // keep the turn every bone started with, so that is put back first.
        static void RestoreNativeRest(Behaviour c)
        {
            try
            {
                for (Type ty = c.GetType(); ty != null; ty = ty.BaseType)
                {
                    string ns = ty.Namespace ?? "";
                    if (ns.StartsWith("System") || ns.StartsWith("UnityEngine")) break;
                    FieldInfo[] fields = ty.GetFields(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                    for (int i = 0; i < fields.Length; i++)
                    {
                        Dictionary<Transform, Quaternion> start = fields[i].GetValue(c) as Dictionary<Transform, Quaternion>;
                        if (start == null) continue;
                        foreach (KeyValuePair<Transform, Quaternion> kv in start)
                            if (kv.Key != null && BoneUtil.IsFinite(kv.Value)) kv.Key.localRotation = kv.Value;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhysBones] could not put back the rest pose of " + c.GetType().Name + ": " + e.Message);
            }
        }

        // Which of our chains does this native physics component move bones of? The Transforms
        // the component refers to are tested against the chain root subtrees. False when none
        // could be read from it: then nothing is known, and the component is left alone.
        bool ChainRootsDrivenBy(Behaviour c, List<Transform> into)
        {
            List<Transform> refs = new List<Transform>();
            try { CollectReferencedTransforms(c, refs); }
            catch (Exception e) { Debug.LogWarning("[PhysBones] reflect failed on " + c.GetType().Name + ": " + e.Message); }
            if (refs.Count == 0) return false;

            for (int k = 0; k < chainRoots.Count; k++)
            {
                Transform cr = chainRoots[k];
                if (cr == null) continue;
                for (int i = 0; i < refs.Count; i++)
                {
                    Transform r = refs[i];
                    if (r == null) continue;
                    if (IsDescendantOrSelf(r, cr) || IsDescendantOrSelf(cr, r))
                    {
                        into.Add(cr);
                        break;
                    }
                }
            }
            return true;
        }

        static bool IsDescendantOrSelf(Transform t, Transform ancestor)
        {
            Transform p = t;
            while (p != null)
            {
                if (p == ancestor) return true;
                p = p.parent;
            }
            return false;
        }

        // Gather every Transform a component references via its (serialized) fields, including
        // Transform, Transform[]/List<Transform>, and Transforms nested inside [Serializable]
        // data objects (e.g. MagicaCloth's SerializeData.rootBones). Bounded by depth/visited set.
        static void CollectReferencedTransforms(object root, List<Transform> outList)
        {
            if (root == null) return;
            HashSet<object> visited = new HashSet<object>(ReferenceComparer.Instance);
            visited.Add(root);

            // The component is a scene object itself, and the walk below does not go into those,
            // so its own fields are read here (private ones of its base classes too).
            for (Type ty = root.GetType(); ty != null; ty = ty.BaseType)
            {
                string ns = ty.Namespace ?? "";
                if (ns.StartsWith("System") || ns.StartsWith("UnityEngine")) break;
                FieldInfo[] fields = ty.GetFields(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                for (int i = 0; i < fields.Length; i++)
                {
                    object v;
                    try { v = fields[i].GetValue(root); }
                    catch { continue; }
                    VisitForTransforms(v, outList, visited, 1);
                }
            }
        }

        static void VisitForTransforms(object obj, List<Transform> outList, HashSet<object> visited, int depth)
        {
            if (obj == null || depth > 5) return;

            Transform asT = obj as Transform;
            if (asT != null) { outList.Add(asT); return; }

            // Don't walk into arbitrary scene objects (GameObjects/Components other than Transform).
            if (obj is UnityEngine.Object) return;
            if (obj is string) return;
            if (!visited.Add(obj)) return;

            IEnumerable seq = obj as IEnumerable;
            if (seq != null)
            {
                int count = 0;
                foreach (object el in seq)
                {
                    VisitForTransforms(el, outList, visited, depth + 1);
                    if (++count > 8192) break;
                }
                return;
            }

            Type ty = obj.GetType();
            if (ty.IsPrimitive || ty.IsEnum) return;
            string ns = ty.Namespace ?? "";
            // Only recurse into "interesting" data types (skip System.* and UnityEngine.* structs
            // like Vector3/Quaternion that can't contain a Transform).
            if (ns.StartsWith("System") || ns.StartsWith("UnityEngine")) return;

            FieldInfo[] fields = ty.GetFields(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            for (int i = 0; i < fields.Length; i++)
            {
                object v;
                try { v = fields[i].GetValue(obj); }
                catch { continue; }
                VisitForTransforms(v, outList, visited, depth + 1);
            }
        }

        string[] GetNativeTokens()
        {
            if (config != null && config.settings != null &&
                config.settings.nativePhysicsTypes != null &&
                config.settings.nativePhysicsTypes.Count > 0)
            {
                List<string> t = new List<string>();
                foreach (string s in config.settings.nativePhysicsTypes)
                    if (!string.IsNullOrEmpty(s)) t.Add(s.ToLowerInvariant());
                if (t.Count > 0) return t.ToArray();
            }
            return DEFAULT_NATIVE_TOKENS;
        }

        static bool MatchesToken(string typeName, string[] tokens)
        {
            if (string.IsNullOrEmpty(typeName)) return false;
            string low = typeName.ToLowerInvariant();
            for (int i = 0; i < tokens.Length; i++)
                if (low.Contains(tokens[i])) return true;
            return false;
        }

        // Identity comparer so the reflection walk dedupes by reference, never by overridden Equals.
        sealed class ReferenceComparer : IEqualityComparer<object>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        PhysBoneCollider BuildCollider(ColliderConfig cc)
        {
            if (cc == null) return null;

            PhysBoneCollider col = new PhysBoneCollider();
            string t = string.IsNullOrEmpty(cc.type) ? "sphere" : cc.type.ToLowerInvariant();
            if (t == "capsule") col.type = ColliderType.Capsule;
            else if (t == "plane") col.type = ColliderType.Plane;
            else col.type = ColliderType.Sphere;

            col.bone = string.IsNullOrEmpty(cc.bone)
                ? null
                : BoneUtil.Find(boundAvatar.transform, boundAnimator, cc.bone);
            col.offset = BoneUtil.ToVector3(cc.offset, Vector3.zero);
            col.radius = cc.radius;
            col.height = cc.height;
            if (cc.axis != null) col.axis = BoneUtil.ToVector3(cc.axis, Vector3.up);
            if (cc.offsetEnd != null)
            {
                col.offsetEnd = BoneUtil.ToVector3(cc.offsetEnd, Vector3.zero);
                col.useEndPoint = true;
            }
            return col;
        }

        // ----- config IO -----

        void ResolveConfigPath()
        {
            // Application.dataPath is <VNyan>/VNyan_Data at runtime.
            string vnyanRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

            // Always-writable location (no admin needed): VNyan's persistent data folder,
            // e.g. C:\Users\<you>\AppData\LocalLow\Suvidriel\VNyan\physbones.json
            savePath = Path.Combine(Application.persistentDataPath, CONFIG_FILE);

            // Load priority: the user's writable copy wins; otherwise fall back to a copy
            // shipped alongside VNyan (read-only is fine for loading, just not for Save).
            string[] candidates =
            {
                savePath,
                Path.Combine(vnyanRoot, CONFIG_FILE),
                Path.Combine(vnyanRoot, Path.Combine("Items", Path.Combine("Assemblies", Path.Combine("PhysBones", CONFIG_FILE)))),
                Path.Combine(vnyanRoot, Path.Combine("Items", CONFIG_FILE)),
            };

            foreach (string c in candidates)
                if (File.Exists(c)) { configPath = c; return; }

            // None found: default to the writable AppData path and write a starter file there.
            configPath = savePath;
        }

        void LoadConfig()
        {
            try
            {
                if (!File.Exists(configPath))
                {
                    WriteExampleConfig(configPath);
                    Debug.LogWarning("[PhysBones] no config found; wrote a starter file at " + configPath);
                }

                string json = File.ReadAllText(configPath);
                PhysBoneConfig parsed = JsonConvert.DeserializeObject<PhysBoneConfig>(json);
                if (parsed != null)
                {
                    if (parsed.settings == null) parsed.settings = new PhysBoneSettings();
                    config = parsed;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[PhysBones] failed to load config: " + e.Message);
                if (config == null) config = new PhysBoneConfig();
            }
        }

        void SaveConfig()
        {
            try
            {
                if (config == null) { SetStatus("nothing to save"); return; }

                // Always save to the writable AppData copy (Program Files needs admin).
                string target = string.IsNullOrEmpty(savePath)
                    ? Path.Combine(Application.persistentDataPath, CONFIG_FILE)
                    : savePath;

                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string json = JsonConvert.SerializeObject(config, Formatting.Indented);
                File.WriteAllText(target, json);

                // Future loads/reloads should read the copy we just wrote.
                configPath = target;
                SetStatus("Saved to " + target);
            }
            catch (Exception e)
            {
                Debug.LogError("[PhysBones] failed to save config: " + e.Message);
                SetStatus("save failed: " + e.Message);
            }
        }

        void WriteExampleConfig(string path)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                PhysBoneConfig example = new PhysBoneConfig();

                ColliderConfig head = new ColliderConfig();
                head.name = "head";
                head.type = "sphere";
                head.bone = "Head";
                head.offset = new float[] { 0f, 0.08f, 0f };
                head.radius = 0.11f;
                example.colliders.Add(head);

                // No sample chains: bone names differ per model, so an example would only be a
                // chain nobody made that does nothing (or fights the model's own physics).

                File.WriteAllText(path, JsonConvert.SerializeObject(example, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogError("[PhysBones] could not write example config: " + e.Message);
            }
        }
    }
}
