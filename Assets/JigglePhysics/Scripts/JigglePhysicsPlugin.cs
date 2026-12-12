using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace JigglePhysics
{
    // VNyan plugin entry point for the Jiggle Physics plugin. Built on the same pattern as the
    // PhysBones plugin: registers a plugin button, loads jigglephysics.json, binds to the active
    // avatar, runs the single-bone jiggle + deformation solver in LateUpdate, and shows an
    // in-VNyan tuning window. An original implementation inspired by VRChat breast-physics assets.
    public partial class JigglePhysicsPlugin : MonoBehaviour, VNyanInterface.IButtonClickedHandler
    {
        const string BUTTON_NAME = "Jiggle Physics";
        const string CONFIG_FILE = "jigglephysics.json";

        // Release this build belongs to, and the GitHub repo the update check reads
        // (one release covers PhysBones and Jiggle Physics).
        public const string VERSION = "v2.8.0";
        public const string REPO = "alienware377/VNyan-PhysBones-JigglePhysics";

        // Slider keys -> JiggleBoneConfig fields. Order defines the UI layout order.
        static readonly string[] SLIDER_KEYS =
        {
            "weight", "bounce", "stiffness", "damping", "pull",
            "maxAngle", "stretch", "squish", "radius"
        };
        static readonly string[] SLIDER_LABELS =
        {
            "Weight", "Bounce", "Stiffness", "Damping", "Pull",
            "Bra Angle", "Stretch", "Squish", "Radius"
        };
        static readonly float[] SLIDER_MIN = { 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        static readonly float[] SLIDER_MAX = { 1f, 1f, 1f, 1f, 1f, 120f, 1f, 1f, 0.2f };

        // Assigned by the AssetBundle build (JiggleBuild.cs).
        public GameObject windowPrefab;
        public GameObject boneBrowserPrefab;

        JiggleConfig config;
        string configPath;
        string savePath;

        GameObject boundAvatar;
        Animator boundAnimator;

        readonly List<JiggleBone> bones = new List<JiggleBone>();
        readonly List<JiggleCollider> runtimeColliders = new List<JiggleCollider>();
        readonly Dictionary<string, JiggleCollider> colliderMap =
            new Dictionary<string, JiggleCollider>();

        // ----- collider visualization -----
        bool showColliders = false;
        Material glMat;
        Text showCollidersText;

        // ----- UI state -----
        GameObject window;
        // title sections, scroll cap and "?" chips of the main window (SetupChrome)
        PluginChrome.TitleTree sections;
        PluginChrome.HelpChips mainHelp;
        readonly List<PluginChrome.HelpChips> sideHelp = new List<PluginChrome.HelpChips>();
        Dropdown boneDropdown;
        Toggle enabledToggle;
        Toggle limitToggle;
        Toggle selfToggle;
        readonly Dictionary<string, Slider> sliders = new Dictionary<string, Slider>();
        readonly Dictionary<string, Text> valueLabels = new Dictionary<string, Text>();
        Text statusLabel;
        JiggleBoneConfig selected;
        bool suppressCallbacks;
        Font uiFont;

        // ----- bone browser state -----
        GameObject boneWindow;
        RectTransform boneContent;
        Text boneStatus;
        GameObject boneTreeAvatar;
        readonly Dictionary<Transform, bool> boneExpanded = new Dictionary<Transform, bool>();

        void Awake()
        {
            uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateGLMat();

            try { VNyanInterface.VNyanInterface.VNyanUI.registerPluginButton(BUTTON_NAME, this); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] registerPluginButton failed: " + e.Message); }

            // A backup chosen with Restore is put back before anything reads the config.
            PluginChrome.ApplyPendingRestore("Jiggle", BackupPaths());
            ResolveConfigPath();
            LoadConfig();
            SetupWindow();
            SetupBoneBrowser();
            FinishHelp();
            // "Update vX" button left of the window's X when a newer release is out; the title
            // moves to the left to make room for it.
            if (window != null)
                PluginChrome.CheckForUpdate(this, window.GetComponent<RectTransform>(), REPO, VERSION, "[Jiggle] ",
                    uiFont, 0f, OnUpdateBadge);
            Debug.Log("[Jiggle] initialized. Config: " + configPath);
        }

        public void pluginButtonClicked()
        {
            if (window == null)
            {
                LoadConfig();
                RebindAll();
                return;
            }

            bool show = !window.activeSelf;
            window.SetActive(show);
            if (show)
            {
                window.transform.SetAsLastSibling();
                RefreshBoneList();
            }
        }

        void LateUpdate()
        {
            if (fxPanel != null && fxPanel.activeSelf) TickFxUi();
            if (config == null || config.settings == null || !config.settings.enabled) return;

            EnsureAvatar();
            if (boundAvatar == null) return;

            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            if (dt <= 0f) return;

            Vector3 gravityDir = JiggleUtil.ToVector3(config.settings.gravityDir, Vector3.down);
            if (gravityDir.sqrMagnitude < 1e-8f) gravityDir = Vector3.down;
            int substeps = Mathf.Clamp(config.settings.substeps, 1, 8);
            float minS = config.settings.minScale;
            float maxS = config.settings.maxScale;
            float spd = config.settings.scaleSpeed;

            for (int i = 0; i < runtimeColliders.Count; i++) runtimeColliders[i].BeginFrame();
            Quaternion avRot = boundAvatar.transform.rotation;
            float realDt = Time.deltaTime;
            JiggleBoneConfig watched = FxWatchedBone();
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].AvatarRot = avRot;
                bones[i].RealDt = realDt;
                bones[i].WatchSpeed = watched != null && bones[i].Config == watched;
                bones[i].SetDeformLimits(minS, maxS, spd);
                bones[i].Solve(dt, substeps, gravityDir);
                if (bones[i].Runaway && !bones[i].RunawayLogged)
                {
                    bones[i].RunawayLogged = true;
                    Debug.Log("[Jiggle] fast motion on '" + bones[i].Name + "' was limited");
                }
                // The status line only speaks up when it keeps happening, never for a one-off
                // jump such as the avatar loading.
                if (bones[i].RunawayPersistent(Time.unscaledTime) && !bones[i].RunawayReported)
                {
                    bones[i].RunawayReported = true;
                    SetStatus("motion on '" + bones[i].Name + "' keeps getting held back (too fast). Calm down resets it");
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
                Debug.LogWarning("[Jiggle] instantiateUIPrefab failed: " + e.Message);
                window = null;
            }
            if (window == null) return;

            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt != null) wrt.anchoredPosition = new Vector2(0f, 0f);

            boneDropdown = FindControl<Dropdown>("Dropdown_Bone");
            enabledToggle = FindControl<Toggle>("Toggle_Enabled");
            limitToggle = FindControl<Toggle>("Toggle_Limit");
            selfToggle = FindControl<Toggle>("Toggle_Self");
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

            if (boneDropdown != null)
                boneDropdown.onValueChanged.AddListener(OnBoneSelected);
            if (enabledToggle != null)
                enabledToggle.onValueChanged.AddListener(OnEnabledToggled);
            if (limitToggle != null)
                limitToggle.onValueChanged.AddListener(OnLimitToggled);
            if (selfToggle != null)
                selfToggle.onValueChanged.AddListener(OnSelfToggled);

            foreach (KeyValuePair<string, Slider> kv in sliders)
            {
                string key = kv.Key;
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

            // Before the sections below, so they are placed under it.
            try { SetupStartHere(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] start-here strip failed: " + e); }
            RefreshBoneList();
            // Above the copy / paste section, so that one stays the lowest.
            try { SetupEffectsEntry(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] extra effects button failed: " + e); }
            try { SetupGroupsUI(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] copy/paste + groups section failed: " + e); }
            try { SetupTree(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] bone tree failed: " + e); }
            try { SetupFxPanel(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] extra effects panel failed: " + e); }
            // Last, so the X sits above the runtime-built UI.
            try { SetupCloseX(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] close button failed: " + e); }
            // After everything is built: the height cap with its scroll bar, the fold-out sections, the "?" chips.
            try { SetupChrome(); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] window sections failed: " + e); }
            window.SetActive(false);
        }

        // The shared X at the top-right closes the window (PluginChrome.cs). The baked bottom
        // Close is hidden and Bones / Remove / Reload / Save spread over its space.
        void SetupCloseX()
        {
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            ClearOfCloseX(wrt, window.transform.Find("Title") as RectTransform, true);
            PluginChrome.EnsureCloseX(wrt, OnCloseClicked, uiFont);
            // After the window's own X, so the panel is seen as part of it and keeps its place.
            if (fxPanelRT != null) PluginChrome.EnsureCloseX(fxPanelRT, CloseFxPanel, uiFont);
            PluginChrome.HideOtherClose(wrt, "Button_Close");
            PluginChrome.AddBackupButtons(window, "Jiggle", BackupPaths(), SaveConfig, SetStatus);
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
            o.Keep = new string[] { "Tree_Panel", "Tree_Blocker", "Grp_Picker", "Fx_Panel" };
            PluginChrome.CapWindow(wrt, o);

            sections = new PluginChrome.TitleTree(wrt, "[Jiggle] ", SECTIONS_FILE, uiFont);
            sections.Add("start", "Start here", "SH_Calm", true)
                .Add("bone", "Bone settings", "Lbl_Bone", false)
                .Add("save", "Bones and saving", "Button_Bones", false)
                .Add("colliders", "Colliders", "Button_ImportColliders", false)
                .Add("fx", "Extra effects", "Fx_Open", false)
                .Add("groups", "Copy / paste and groups", "Grp_Clip", false)
                .Hide("SH_Toggle", "Fx_Divider", "Grp_Divider", "Grp_Title");
            sections.Build();

            Dictionary<string, string> tips = BuildTips();
            mainHelp = PluginChrome.HelpChips.Attach(wrt, "[Jiggle] ", uiFont, tips);
            mainHelp.AddAll();
            Transform wb = PluginChrome.FindDeep(wrt, "SH_WarnBtn");
            if (wb != null) mainHelp.Add((RectTransform)wb, "SH_WarnBtn");
            sideHelp.Clear();
            RectTransform pk = picker != null ? picker.GetComponent<RectTransform>() : null;
            if (pk != null) { PluginChrome.HelpChips ph = PluginChrome.HelpChips.Attach(pk, "[Jiggle] ", uiFont, tips); ph.AddAll(); sideHelp.Add(ph); }
            mainHelp.Report();
        }

        // After the bone browser exists (it is made after the main window): its "?" chips, then the one summary of
        // texts that no control used. The Extra effects panel has its own chips and its own texts.
        void FinishHelp()
        {
            try
            {
                Dictionary<string, string> tips = BuildTips();
                if (boneWindow != null)
                {
                    PluginChrome.HelpChips bh = PluginChrome.HelpChips.Attach(boneWindow.GetComponent<RectTransform>(), "[Jiggle] ", uiFont, tips);
                    bh.AddAll();
                    sideHelp.Add(bh);
                }
                if (mainHelp == null) return;
                List<PluginChrome.HelpChips> all = new List<PluginChrome.HelpChips>(sideHelp);
                all.Add(mainHelp);
                PluginChrome.LogUnusedTips("[Jiggle] ", tips, all, null);
            }
            catch (Exception e) { Debug.LogWarning("[Jiggle] help summary failed: " + e.Message); }
        }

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

        void RefreshBoneList()
        {
            if (config == null) return;

            if (enabledToggle != null)
            {
                suppressCallbacks = true;
                enabledToggle.isOn = config.settings != null && config.settings.enabled;
                suppressCallbacks = false;
            }

            // The picker at the top is a folder tree (JiggleTree.cs); keep what was shown when the
            // window is reopened, as long as it still exists.
            if (editGroup != null && (config.groups == null || !config.groups.Contains(editGroup))) editGroup = null;
            if (editGroup != null) { SyncEditGroup(); if (selected != null) PushToUI(); else UpdateTreeCaption(); }
            else if (selected != null && config.bones != null && config.bones.Contains(selected))
                SelectBone(config.bones.IndexOf(selected));
            else if (config.bones != null && config.bones.Count > 0) SelectBone(0);
            else { selected = null; UpdateTreeCaption(); }
        }

        void OnBoneSelected(int index)
        {
            if (suppressCallbacks) return;
            SelectBone(index);
        }

        void SelectBone(int index)
        {
            editGroup = null;
            if (config == null || config.bones == null ||
                index < 0 || index >= config.bones.Count)
            {
                selected = null;
                return;
            }
            selected = config.bones[index];
            PushToUI();
        }

        void PushToUI()
        {
            if (selected == null) return;
            suppressCallbacks = true;

            SetSlider("weight", selected.weight);
            SetSlider("bounce", selected.bounce);
            SetSlider("stiffness", selected.stiffness);
            SetSlider("damping", selected.damping);
            SetSlider("pull", selected.pull);
            SetSlider("maxAngle", selected.maxAngle);
            SetSlider("stretch", selected.stretch);
            SetSlider("squish", selected.squish);
            SetSlider("radius", selected.radius);

            if (limitToggle != null)
                limitToggle.isOn = string.Equals(selected.limitType, "angle",
                    StringComparison.OrdinalIgnoreCase);
            if (selfToggle != null)
                selfToggle.isOn = selected.selfCollide;

            suppressCallbacks = false;
            RefreshGroupUI();
        }

        void SetSlider(string key, float value)
        {
            Slider s;
            if (sliders.TryGetValue(key, out s) && s != null) s.value = value;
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
            if (suppressCallbacks || selected == null) return;
            SetTuningValue(selected, key, v);
            // Bones of a group picked at the top, or sharing a linked group, follow the edit.
            foreach (JiggleBoneConfig peer in EditPeers()) SetTuningValue(peer, key, v);
            UpdateValueLabel(key, v);
            // JiggleBone reads its config live each substep, so edits apply instantly.
        }

        void OnEnabledToggled(bool on)
        {
            if (suppressCallbacks) return;
            if (config != null && config.settings != null) config.settings.enabled = on;
            if (!on) RestoreAll();
        }

        void OnLimitToggled(bool on)
        {
            if (suppressCallbacks || selected == null) return;
            selected.limitType = on ? "angle" : "none";
            foreach (JiggleBoneConfig peer in EditPeers()) peer.limitType = selected.limitType;
        }

        void OnSelfToggled(bool on)
        {
            if (suppressCallbacks || selected == null) return;
            selected.selfCollide = on;
            foreach (JiggleBoneConfig peer in EditPeers()) peer.selfCollide = on;
            RebindAll(); // partner links are established at bind time
        }

        void OnReloadClicked()
        {
            LoadConfig();
            RebindAll();
            undoList.Clear();
            RefreshBoneList();
            RefreshGroupUI();
            RebuildPickerRows();
            SetStatus("Reloaded " + Path.GetFileName(configPath));
        }

        // Remove the currently selected jiggle bone (e.g. one added by mistake).
        void OnRemoveClicked()
        {
            if (config == null || config.bones == null || config.bones.Count == 0)
            {
                SetStatus("nothing to remove");
                return;
            }
            if (editGroup != null)
            {
                SetStatus("a whole group is picked: pick one bone at the top to remove it (Delete below removes only the group)");
                return;
            }
            if (selected == null)
            {
                SetStatus("no bone selected");
                return;
            }

            int idx = config.bones.IndexOf(selected);
            if (idx < 0 || idx >= config.bones.Count)
            {
                SetStatus("no bone selected");
                return;
            }

            string removed = selected.name;
            config.bones.RemoveAt(idx);
            if (BoneByName(removed) == null) ForgetInGroups(removed);
            RebuildPickerRows();

            RebindAll();
            RefreshBoneList();

            // Reselect a sensible neighbour so the window keeps showing a valid bone.
            if (config.bones.Count > 0) SelectBone(Mathf.Clamp(idx, 0, config.bones.Count - 1));

            SetStatus("removed jiggle '" + removed + "'. Save to keep this change");
        }

        void OnSaveClicked() { SaveConfig(); }

        void OnCloseClicked() { if (window != null) window.SetActive(false); }

        void OnImportColliders()
        {
            try
            {
                string wsDir = Path.Combine(Application.persistentDataPath, "WeightStudio");
                string chosen = NativeFileDialog.OpenFile(
                    "Import Colliders: pick a Weight Studio sidecar file",
                    Directory.Exists(wsDir) ? wsDir : Application.persistentDataPath,
                    "Jiggle collider sidecar (*.jigglephysics.json)", "*.jigglephysics.json");

                if (string.IsNullOrEmpty(chosen)) { SetStatus("Import cancelled."); return; }

                string json = File.ReadAllText(chosen);
                JiggleConfig imported = JsonConvert.DeserializeObject<JiggleConfig>(json);
                if (imported == null || imported.colliders == null || imported.colliders.Count == 0)
                {
                    SetStatus("No colliders in " + Path.GetFileName(chosen));
                    return;
                }

                if (config == null) config = new JiggleConfig();
                if (config.colliders == null) config.colliders = new List<JiggleColliderConfig>();

                // name -> index of existing collider, so re-imports replace rather than skip
                Dictionary<string, int> existing = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < config.colliders.Count; i++)
                    if (config.colliders[i] != null && !string.IsNullOrEmpty(config.colliders[i].name))
                        existing[config.colliders[i].name] = i;

                int added = 0, replaced = 0;
                List<string> importedNames = new List<string>();
                for (int i = 0; i < imported.colliders.Count; i++)
                {
                    JiggleColliderConfig cc = imported.colliders[i];
                    if (cc == null) continue;
                    if (!string.IsNullOrEmpty(cc.name)) importedNames.Add(cc.name);
                    int at;
                    if (!string.IsNullOrEmpty(cc.name) && existing.TryGetValue(cc.name, out at))
                    { config.colliders[at] = cc; replaced++; continue; }
                    config.colliders.Add(cc);
                    if (!string.IsNullOrEmpty(cc.name)) existing[cc.name] = config.colliders.Count - 1;
                    added++;
                }

                // A bone only collides with colliders named in its own list, so attach the
                // imported set to every jiggle bone, otherwise the import has no effect.
                int attached = 0;
                if (config.bones != null)
                {
                    foreach (JiggleBoneConfig bc in config.bones)
                    {
                        if (bc == null) continue;
                        if (bc.colliders == null) bc.colliders = new List<string>();
                        HashSet<string> have = new HashSet<string>(bc.colliders, StringComparer.OrdinalIgnoreCase);
                        foreach (string cn in importedNames)
                            if (have.Add(cn)) { bc.colliders.Add(cn); attached++; }
                    }
                }

                RebindAll();
                string msg = "Imported " + added + " new collider(s) from " + Path.GetFileName(chosen);
                if (replaced > 0) msg += " (" + replaced + " replaced with new values)";
                if (attached > 0) msg += ", attached to all jiggle bones";
                msg += ". Save to keep";
                SetStatus(msg);
            }
            catch (Exception e)
            {
                Debug.LogError("[Jiggle] import colliders failed: " + e.Message);
                SetStatus("Import failed: " + e.Message);
            }
        }

        void OnClearColliders()
        {
            int n = (config != null && config.colliders != null) ? config.colliders.Count : 0;
            if (n == 0) { SetStatus("No colliders to remove."); return; }
            config.colliders.Clear();
            if (config.bones != null)
                foreach (JiggleBoneConfig bc in config.bones)
                    if (bc != null && bc.colliders != null) bc.colliders.Clear();
            RebindAll();
            SetStatus("Removed " + n + " collider(s) from all jiggle bones. Save to keep");
        }

        void CreateGLMat()
        {
            // "Hidden/Internal-Colored" is often stripped from player builds (VNyan is one),
            // so fall back to shaders a uGUI app always ships.
            Shader sh = Shader.Find("Hidden/Internal-Colored");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("UI/Default");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            if (sh == null) { Debug.LogWarning("[Jiggle] No GL shader found, collider viz unavailable"); return; }
            glMat = new Material(sh);
            glMat.hideFlags = HideFlags.HideAndDontSave;
            glMat.SetInt("_ZWrite", 0);
            glMat.SetInt("_ZTest", 8); // Always, visible through avatar mesh
            glMat.SetInt("_Cull", 0);
            Debug.Log("[Jiggle] GL collider material using shader: " + sh.name);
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
            Debug.Log("[Jiggle] ShowColliders toggled -> " + showColliders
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
                JiggleCollider col = runtimeColliders[i];
                switch (col.type)
                {
                    case JiggleColliderType.Sphere:
                        GL.Color(new Color(0f, 1f, 0.85f, 1f));
                        DrawWireSphereGL(col.GetWorldCenter(), col.radius, 20);
                        break;
                    case JiggleColliderType.Capsule:
                        GL.Color(new Color(1f, 0.85f, 0f, 1f));
                        DrawWireCapsuleGL(col, 16);
                        break;
                    case JiggleColliderType.Plane:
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

        static void DrawWireCapsuleGL(JiggleCollider col, int segs)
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

        static void DrawWirePlaneGL(JiggleCollider col)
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
            Debug.Log("[Jiggle] " + msg);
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
                Debug.LogWarning("[Jiggle] instantiateUIPrefab (bone browser) failed: " + e.Message);
                boneWindow = null;
            }
            if (boneWindow == null) return;

            RectTransform brt = boneWindow.GetComponent<RectTransform>();
            if (brt != null) brt.anchoredPosition = new Vector2(0f, 0f);
            try { SetupBoneFollow(brt); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] bone browser placement failed: " + e); }

            boneStatus = FindIn<Text>(boneWindow, "Label_BoneStatus");
            boneContent = FindIn<RectTransform>(boneWindow, "BoneContent");

            Button close = FindIn<Button>(boneWindow, "Button_BoneClose");
            if (close != null) close.onClick.AddListener(CloseBoneBrowser);
            try { SetupBoneCloseX(brt, close); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] bone browser close button failed: " + e); }
            try { SetupBodyPickUI(brt); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] bone browser body-bone box failed: " + e); }
            try { FitBoneBrowserLayout(brt); }
            catch (Exception e) { Debug.LogWarning("[Jiggle] bone browser height failed: " + e); }

            boneWindow.SetActive(false);
        }

        float boneFullHeight;

        // The bone browser sits beside the main window like the other side panels (right if there is room, else left,
        // always on the screen) and is as tall as the window. It no longer drags by itself.
        void SetupBoneFollow(RectTransform brt)
        {
            if (brt == null || window == null) return;
            JiggleWindowDrag d = boneWindow.GetComponent<JiggleWindowDrag>();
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

            for (int i = boneContent.childCount - 1; i >= 0; i--)
                Destroy(boneContent.GetChild(i).gameObject);

            if (boundAvatar == null)
            {
                SetBoneStatus("no avatar loaded");
                boneContent.sizeDelta = new Vector2(0f, 0f);
                return;
            }

            if (!ReferenceEquals(boneTreeAvatar, boundAvatar))
            {
                boneExpanded.Clear();
                boneTreeAvatar = boundAvatar;
                boneExpanded[boundAvatar.transform] = true;
            }

            float y = 0f;
            AddBoneRow(boundAvatar.transform, 0, ref y);

            boneContent.sizeDelta = new Vector2(0f, y);
            SetBoneStatus("avatar '" + boundAvatar.name + "': click a bone to add a jiggle");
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

            if (hasChildren)
            {
                Transform captured = bone;
                MakeRuntimeButton(row.transform, expanded ? "-" : "+",
                    indent, 0f, BONE_INDENT + 2f, BONE_ROW_H,
                    new Color(0.25f, 0.25f, 0.30f, 1f), Color.white, 13,
                    delegate { ToggleBoneExpanded(captured); });
            }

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

        // A bone was chosen: add a new jiggle bone rooted at it and refresh the tuning window.
        void OnBonePicked(Transform bone)
        {
            if (bone == null || config == null) return;
            if (config.bones == null) config.bones = new List<JiggleBoneConfig>();

            // Body bones (Hips, Chest, arms, legs, head...) shake the whole model: refused unless
            // the box under the list is ticked.
            bool holdsOnly;
            string body = JiggleUtil.BodyBoneName(bone, boundAnimator, out holdsOnly);
            if (body != null && !allowBodyPick)
            {
                SetBoneStatus(BodyRefusal(bone.name, body, holdsOnly));
                SetStatus("not added: " + bone.name + " is a body bone and would shake the whole model");
                Debug.LogWarning("[Jiggle] refused body bone '" + bone.name + "' (" + body + (holdsOnly ? ", holds it" : "") + ")");
                return;
            }

            JiggleBoneConfig bc = new JiggleBoneConfig();
            bc.name = UniqueBoneName(bone.name);
            bc.bone = bone.name;
            if (body != null)
            {
                bc.allowBodyBone = true;
                Debug.LogWarning("[Jiggle] body bone '" + bone.name + "' (" + body + ") added on purpose");
            }
            config.bones.Add(bc);

            RebindAll();
            RefreshBoneList();
            RebuildPickerRows();

            SelectBone(config.bones.Count - 1);

            SetBoneStatus("added jiggle '" + bc.name + "': tune it in the main window, then Save");
            SetStatus("added jiggle '" + bc.name + "' (bone: " + bc.bone + ")");
        }

        string UniqueBoneName(string baseName)
        {
            if (string.IsNullOrEmpty(baseName)) baseName = "jiggle";
            if (!BoneNameExists(baseName)) return baseName;
            for (int n = 2; n < 1000; n++)
            {
                string candidate = baseName + " " + n;
                if (!BoneNameExists(candidate)) return candidate;
            }
            return baseName + " " + Guid.NewGuid().ToString("N").Substring(0, 6);
        }

        bool BoneNameExists(string name)
        {
            if (config == null || config.bones == null) return false;
            for (int i = 0; i < config.bones.Count; i++)
            {
                JiggleBoneConfig c = config.bones[i];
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
            catch { /* not ready */ }

            if (av == null) { boundAvatar = null; return; }
            if (ReferenceEquals(av, boundAvatar)) return;

            boundAvatar = av;
            boundAnimator = av.GetComponentInChildren<Animator>();
            RebindAll();
            Debug.Log("[Jiggle] bound to avatar '" + av.name + "'");
        }

        void RestoreAll()
        {
            for (int i = 0; i < bones.Count; i++) bones[i].Restore();
        }

        void RebindAll()
        {
            RestoreAll();
            bones.Clear();
            runtimeColliders.Clear();
            colliderMap.Clear();
            bodyWarn.Clear();
            missingBones.Clear();
            starterMissing.Clear();

            if (boundAvatar == null || config == null) { RefreshTopWarn(); return; }

            if (config.colliders != null)
            {
                foreach (JiggleColliderConfig cc in config.colliders)
                {
                    JiggleCollider col = BuildCollider(cc);
                    if (col == null) continue;
                    runtimeColliders.Add(col);
                    if (!string.IsNullOrEmpty(cc.name))
                        colliderMap[cc.name.ToLowerInvariant()] = col;
                }
            }

            // Every configured bone's transform, so a rope line stops where another jiggle bone starts.
            HashSet<Transform> configured = new HashSet<Transform>();
            if (config.bones != null)
                foreach (JiggleBoneConfig bc0 in config.bones)
                {
                    Transform t0 = bc0 == null ? null : JiggleUtil.Find(boundAvatar.transform, boundAnimator, bc0.bone);
                    if (t0 != null) configured.Add(t0);
                }

            if (config.bones != null)
            {
                foreach (JiggleBoneConfig bc in config.bones)
                {
                    Transform boneT = JiggleUtil.Find(boundAvatar.transform, boundAnimator, bc.bone);
                    if (boneT == null)
                    {
                        Debug.LogWarning(string.Format(
                            "[Jiggle] bone '{0}': transform '{1}' not found", bc.name, bc.bone));
                        missingBones.Add(bc.name);
                        if (IsStarterBone(bc)) starterMissing.Add(bc.name);
                        continue;
                    }

                    // A body bone shakes everything below it. Added on purpose it runs; switched off
                    // it is skipped; in an older file (neither) it runs, with a warning in the window.
                    bool holdsOnly;
                    string body = JiggleUtil.BodyBoneName(boneT, boundAnimator, out holdsOnly);
                    if (body != null)
                    {
                        if (bc.allowBodyBone.HasValue && !bc.allowBodyBone.Value)
                        {
                            Debug.LogWarning("[Jiggle] bone '" + bc.name + "' is a body bone (" + body + ") and is switched off");
                            continue;
                        }
                        if (bc.allowBodyBone != true)
                        {
                            bodyWarn.Add(bc.name);
                            Debug.LogWarning("[Jiggle] WARNING bone '" + bc.name + "' is a body bone (" + body
                                + "): it can shake your whole model. Remove it, or press Calm down");
                        }
                    }

                    List<JiggleCollider> cols = new List<JiggleCollider>();
                    if (bc.colliders != null)
                        foreach (string cn in bc.colliders)
                        {
                            JiggleCollider c;
                            if (!string.IsNullOrEmpty(cn) &&
                                colliderMap.TryGetValue(cn.ToLowerInvariant(), out c))
                                cols.Add(c);
                        }

                    JiggleBone jb = new JiggleBone(bc);
                    jb.BodyBone = body != null;
                    jb.OtherBones = configured;
                    if (jb.Bind(boneT, cols)) bones.Add(jb);
                    else Debug.LogWarning("[Jiggle] bone '" + bc.name + "' failed to bind");
                }
            }

            // Pair up self-colliding bones (e.g. left vs right) so they push apart.
            for (int i = 0; i < bones.Count; i++)
                for (int k = 0; k < bones.Count; k++)
                    if (i != k) bones[i].AddPartner(bones[k]);

            // Colliders on bones no jiggle bone moves are measured once per frame.
            HashSet<Transform> moved = new HashSet<Transform>();
            for (int i = 0; i < bones.Count; i++) moved.Add(bones[i].Bone);
            JiggleCollider.MarkCacheable(runtimeColliders, moved);

            RefreshTopWarn();
        }

        JiggleCollider BuildCollider(JiggleColliderConfig cc)
        {
            if (cc == null) return null;

            JiggleCollider col = new JiggleCollider();
            string t = string.IsNullOrEmpty(cc.type) ? "sphere" : cc.type.ToLowerInvariant();
            if (t == "capsule") col.type = JiggleColliderType.Capsule;
            else if (t == "plane") col.type = JiggleColliderType.Plane;
            else col.type = JiggleColliderType.Sphere;

            col.bone = string.IsNullOrEmpty(cc.bone)
                ? null
                : JiggleUtil.Find(boundAvatar.transform, boundAnimator, cc.bone);
            col.offset = JiggleUtil.ToVector3(cc.offset, Vector3.zero);
            col.radius = cc.radius;
            col.height = cc.height;
            if (cc.axis != null) col.axis = JiggleUtil.ToVector3(cc.axis, Vector3.up);
            if (cc.offsetEnd != null)
            {
                col.offsetEnd = JiggleUtil.ToVector3(cc.offsetEnd, Vector3.zero);
                col.useEndPoint = true;
            }
            return col;
        }

        // ----- config IO -----

        void ResolveConfigPath()
        {
            string vnyanRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            savePath = Path.Combine(Application.persistentDataPath, CONFIG_FILE);

            string[] candidates =
            {
                savePath,
                Path.Combine(vnyanRoot, CONFIG_FILE),
                Path.Combine(vnyanRoot, Path.Combine("Items", Path.Combine("Assemblies", Path.Combine("JigglePhysics", CONFIG_FILE)))),
                Path.Combine(vnyanRoot, Path.Combine("Items", CONFIG_FILE)),
            };

            foreach (string c in candidates)
                if (File.Exists(c)) { configPath = c; return; }

            configPath = savePath;
        }

        void LoadConfig()
        {
            try
            {
                if (!File.Exists(configPath))
                {
                    WriteExampleConfig(configPath);
                    Debug.LogWarning("[Jiggle] no config found; wrote a starter file at " + configPath);
                }

                string json = File.ReadAllText(configPath);
                JiggleConfig parsed = JsonConvert.DeserializeObject<JiggleConfig>(json);
                if (parsed != null)
                {
                    if (parsed.settings == null) parsed.settings = new JiggleSettings();
                    config = parsed;
                }
            }
            catch (Exception e)
            {
                Debug.LogError("[Jiggle] failed to load config: " + e.Message);
                if (config == null) config = new JiggleConfig();
            }
        }

        void SaveConfig()
        {
            try
            {
                if (config == null) { SetStatus("nothing to save"); return; }

                string target = string.IsNullOrEmpty(savePath)
                    ? Path.Combine(Application.persistentDataPath, CONFIG_FILE)
                    : savePath;

                string dir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                string json = JsonConvert.SerializeObject(config, Formatting.Indented);
                File.WriteAllText(target, json);
                configPath = target;
                SetStatus("Saved to " + target);
            }
            catch (Exception e)
            {
                Debug.LogError("[Jiggle] failed to save config: " + e.Message);
                SetStatus("save failed: " + e.Message);
            }
        }

        void WriteExampleConfig(string path)
        {
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

                JiggleConfig example = new JiggleConfig();

                JiggleBoneConfig l = new JiggleBoneConfig();
                l.name = "left";
                l.bone = "Bust_L";   // rename to your model's bone (e.g. Breast_L, 胸_L)
                example.bones.Add(l);

                JiggleBoneConfig r = new JiggleBoneConfig();
                r.name = "right";
                r.bone = "Bust_R";
                example.bones.Add(r);

                File.WriteAllText(path, JsonConvert.SerializeObject(example, Formatting.Indented));
            }
            catch (Exception e)
            {
                Debug.LogError("[Jiggle] could not write example config: " + e.Message);
            }
        }
    }
}
