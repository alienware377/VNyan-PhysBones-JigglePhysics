using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

namespace JigglePhysics
{
    // The Extra effects panel: a side panel to the left of the tuning window, opened from one button in
    // it. Every effect is a fold-out with a green light in its heading, every control has a "?" chip,
    // and the panel scrolls. It is built from code (cloning the window's own slider for the look), so
    // the .vnobj bundle did not need a rebuild. It edits the bone (or group) shown at the top: edits go
    // to the same bones the main sliders reach (EditPeers), and Copy / Paste carries every value here.
    public partial class JigglePhysicsPlugin
    {
        const float FX_W = 410f;      // panel width
        const float FX_PAD = 10f;
        const float FX_BAR = 12f;     // room for the scroll bar
        const float FX_INDENT = 14f;

        static readonly Color FX_HEAD = new Color(0.20f, 0.24f, 0.34f, 0.98f);
        static readonly Color FX_SUBHEAD = new Color(0.16f, 0.20f, 0.29f, 0.98f);
        static readonly Color FX_LIGHT_BG = new Color(1f, 1f, 1f, 0.22f);
        static readonly Color FX_LIGHT_ON = new Color(0.55f, 1f, 0.65f, 1f);
        static readonly Color FX_CHIP = new Color(0.22f, 0.30f, 0.55f, 0.95f);

        sealed class FxLight { public RectTransform rt; public Image bg, fill; public CanvasGroup group; }

        sealed class FxNode
        {
            public RectTransform rt;
            public float h = 26f;
            public bool fold, open;
            public string title;
            public Text caption;
            public FxLight light;
            public string onPath;
            public float indent;
            public readonly List<FxNode> kids = new List<FxNode>();
        }

        // One control of the panel, tied to one setting by its path ("rope.strength", "shakes.small.on").
        sealed class FxCtl
        {
            public string path;
            public char kind;                 // 'f' slider, 'b' tick, 'r' range slider
            public Slider slider;
            public Text value;
            public Func<float, string> fmt;
            public FxLight light;
            public DualSlider dual;
            public Text liveText;
        }

        sealed class FxBubble
        {
            public RectTransform root;
            public GameObject go;
            public RectTransform rt;
            public Text text;
            public string key = "";
            public float shownAt, leftAt = -1f;
        }

        GameObject fxPanel;
        RectTransform fxPanelRT, fxContent;
        ScrollRect fxScroll;
        Text fxSub, fxNote;
        bool fxReady;
        Button fxOpenBtn;
        Text fxInfo;
        float fxCW;
        float fxNextRefresh, fxLastH;
        Slider fxStyle;
        FxNode fxRopeNode;
        FxCtl fxRangeCtl;
        Text fxRopeNote;
        readonly List<FxNode> fxTop = new List<FxNode>();
        readonly List<FxNode> fxAll = new List<FxNode>();
        readonly List<FxCtl> fxCtls = new List<FxCtl>();
        readonly Dictionary<string, string> fxTips = BuildFxTips();
        readonly HashSet<string> fxTipUsed = new HashSet<string>();
        readonly List<FxBubble> fxBubbles = new List<FxBubble>();
        readonly Dictionary<string, FieldInfo> fxFieldCache = new Dictionary<string, FieldInfo>();
        readonly Dictionary<string, object> fxDefaults = new Dictionary<string, object>();
        readonly Dictionary<string, string[]> fxPathCache = new Dictionary<string, string[]>();

        string[] FxParts(string path)
        {
            string[] p;
            if (!fxPathCache.TryGetValue(path, out p)) { p = path.Split('.'); fxPathCache[path] = p; }
            return p;
        }

        // The effect fields of a bone's config, in the order the panel shows them.
        static readonly string[] FX_EFFECTS = { "rope", "shakes", "sway", "settle", "mix", "follow", "axes" };
        static readonly string[] FX_NAMES = { "Rope", "Shakes and jerks", "Idle sway", "Settle bounce", "Mix with animation", "Move with the avatar", "Swing directions" };

        // ------------------------------------------------------------------ the button in the main window

        // A button and one line of news, above the copy / paste section.
        void SetupEffectsEntry()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null || tmplButton == null) return;
            float W = wrt.rect.width, P = 12f, cw = W - 2f * P;
            float y = wrt.rect.height - 4f;
            Transform root = window.transform;

            GameObject line = new GameObject("Fx_Divider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(line, root, P, y, cw, 1f);
            line.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.18f);
            line.GetComponent<Image>().raycastTarget = false;
            y += 6f;
            fxOpenBtn = MakeButton(root, "Fx_Open", "Extra effects: rope, shakes, sway...", P, y, cw, 26f, OnFxOpenClicked);
            Text bt = fxOpenBtn.GetComponentInChildren<Text>(true);
            if (bt != null) { bt.horizontalOverflow = HorizontalWrapMode.Overflow; }
            fxTipUsed.Add("entry");
            Button chip = MakeChip(fxOpenBtn.transform, "entry", (RectTransform)window.transform);
            RectTransform crt = (RectTransform)chip.transform;
            crt.anchorMin = new Vector2(1f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-4f, -6f);
            y += 30f;
            fxInfo = MakeLabel(root, "Fx_Info", "", P, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            fxInfo.horizontalOverflow = HorizontalWrapMode.Wrap;
            y += 34f;
            wrt.sizeDelta = new Vector2(wrt.sizeDelta.x, wrt.sizeDelta.y + (y + P - wrt.rect.height));
            RefreshFxInfo();
        }

        void OnFxOpenClicked()
        {
            try
            {
                if (fxPanel == null) { SetStatus("the extra effects panel could not be built (see the log)"); return; }
                bool show = !fxPanel.activeSelf;
                fxPanel.SetActive(show);
                if (show)
                {
                    fxPanel.transform.SetAsLastSibling();
                    FitFxPanel(true);
                    RefreshFxUI();
                    Debug.Log("[Jiggle] extra effects panel opened");
                }
            }
            catch (Exception e) { Debug.LogWarning("[Jiggle] extra effects button failed: " + e); SetStatus("extra effects: " + e.Message); }
        }

        void CloseFxPanel()
        {
            if (fxPanel != null) fxPanel.SetActive(false);
            for (int i = 0; i < fxBubbles.Count; i++) if (fxBubbles[i].go != null) fxBubbles[i].go.SetActive(false);
        }

        // The bone whose movement speed the window wants to see: only while the panel is open.
        JiggleBoneConfig FxWatchedBone()
        {
            return fxPanel != null && fxPanel.activeSelf && window != null && window.activeSelf ? selected : null;
        }

        // ------------------------------------------------------------------ building the panel

        void SetupFxPanel()
        {
            if (window == null) return;
            Slider tmpl;
            if (!sliders.TryGetValue("weight", out tmpl) || tmpl == null)
            {
                Debug.LogWarning("[Jiggle] extra effects panel skipped: the window has no slider to copy");
                return;
            }
            fxStyle = tmpl;
            RectTransform wrt = window.GetComponent<RectTransform>();

            // Beside the window on the side that has room, as tall as the window, never past the screen.
            fxPanelRT = PluginChrome.SidePanel(wrt, "Fx_Panel", FX_W, 520f);
            fxPanel = fxPanelRT.gameObject;
            fxPanel.GetComponent<Image>().color = new Color(0.12f, 0.13f, 0.16f, 1f);

            float titleW = FX_W - FX_PAD - PluginChrome.XInset - PluginChrome.XSize - 4f;
            MakeLabel(fxPanel.transform, "Fx_Title", "Extra effects", FX_PAD, 10f, titleW, 20f, 14, TextAnchor.MiddleLeft, FontStyle.Bold);
            fxSub = MakeLabel(fxPanel.transform, "Fx_Sub", "", FX_PAD, 34f, FX_W - 2f * FX_PAD, 16f, 12, TextAnchor.UpperLeft, FontStyle.Bold);
            fxNote = MakeLabel(fxPanel.transform, "Fx_Note",
                "All off until you switch a green light on. Changes show at once. Press Save in the main window to keep them.",
                FX_PAD, 52f, FX_W - 2f * FX_PAD, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            fxNote.horizontalOverflow = HorizontalWrapMode.Wrap;
            fxNote.color = new Color(0.78f, 0.82f, 0.9f, 1f);

            float top = 86f;
            fxCW = FX_W - 2f * FX_PAD - FX_BAR - 4f;
            MakeFxScroll(top, FX_W - 2f * FX_PAD, Mathf.Max(520f, wrt.rect.height) - top - FX_PAD);

            BuildFxSections();
            FxRelayout();
            fxReady = true;
            CheckFxTips();

            fxPanel.SetActive(false);
            fxReady = true;
            RefreshFxUI();
        }

        // The scrolling area: a mask, the content that moves, and a thin bar so you can see there is more.
        void MakeFxScroll(float y, float w, float h)
        {
            GameObject sc = new GameObject("Fx_Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            RectTransform srt = PlaceAt(sc, fxPanel.transform, FX_PAD, y, w, h);
            srt.anchorMin = new Vector2(0f, 0f);
            srt.anchorMax = new Vector2(1f, 1f);
            srt.pivot = new Vector2(0f, 1f);
            srt.offsetMin = new Vector2(FX_PAD, FX_PAD);
            srt.offsetMax = new Vector2(-FX_PAD, -y);
            sc.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.22f);

            GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            RectTransform vrt = vp.GetComponent<RectTransform>();
            vrt.SetParent(sc.transform, false);
            vrt.anchorMin = new Vector2(0f, 0f);
            vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(0f, 1f);
            vrt.offsetMin = new Vector2(2f, 2f);
            vrt.offsetMax = new Vector2(-FX_BAR - 2f, -2f);
            vp.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);

            GameObject ct = new GameObject("Content", typeof(RectTransform));
            fxContent = ct.GetComponent<RectTransform>();
            fxContent.SetParent(vrt, false);
            fxContent.anchorMin = new Vector2(0f, 1f);
            fxContent.anchorMax = new Vector2(1f, 1f);
            fxContent.pivot = new Vector2(0f, 1f);
            fxContent.offsetMin = new Vector2(0f, 0f);
            fxContent.offsetMax = new Vector2(0f, 0f);
            fxContent.sizeDelta = new Vector2(0f, 0f);

            // The bar.
            GameObject bar = new GameObject("Bar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Scrollbar));
            RectTransform brt = bar.GetComponent<RectTransform>();
            brt.SetParent(sc.transform, false);
            brt.anchorMin = new Vector2(1f, 0f);
            brt.anchorMax = new Vector2(1f, 1f);
            brt.pivot = new Vector2(1f, 1f);
            brt.offsetMin = new Vector2(-FX_BAR, 2f);
            brt.offsetMax = new Vector2(-2f, -2f);
            bar.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.10f);
            GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform hrt = handle.GetComponent<RectTransform>();
            hrt.SetParent(brt, false);
            hrt.anchorMin = new Vector2(0f, 0f);
            hrt.anchorMax = new Vector2(1f, 1f);
            hrt.offsetMin = Vector2.zero;
            hrt.offsetMax = Vector2.zero;
            Image himg = handle.GetComponent<Image>();
            himg.color = new Color(1f, 1f, 1f, 0.40f);
            Scrollbar sb = bar.GetComponent<Scrollbar>();
            sb.handleRect = hrt;
            sb.targetGraphic = himg;
            sb.direction = Scrollbar.Direction.BottomToTop;

            fxScroll = sc.GetComponent<ScrollRect>();
            fxScroll.content = fxContent;
            fxScroll.viewport = vrt;
            fxScroll.horizontal = false;
            fxScroll.vertical = true;
            fxScroll.movementType = ScrollRect.MovementType.Clamped;
            fxScroll.scrollSensitivity = 24f;
            fxScroll.verticalScrollbar = sb;
            fxScroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        // Every effect and every control, in one place.
        void BuildFxSections()
        {
            Func<float, string> num = delegate(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); };
            Func<float, string> deg = delegate(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture) + " deg"; };
            Func<float, string> pct = delegate(float v) { return Mathf.RoundToInt(v * 100f) + "%"; };
            Func<float, string> perSec = delegate(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture) + " per s"; };
            Func<float, string> secs = delegate(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture) + " s"; };

            FxNode n = AddFold(null, "rope", "Rope", "rope.on");
            fxRopeNode = n;
            AddNote(n, "rope.note", "");
            fxRopeNote = fxCtlNoteLast;
            AddSlider(n, "rope.strength", "Strength", 0f, 2f, num);
            AddSlider(n, "rope.dampDown", "Damping down the line", 0f, 1f, num);
            AddSlider(n, "rope.dampBack", "Reverse damping (back up)", 0f, 1f, num);
            AddSlider(n, "rope.waveAmplitude", "Wave amplitude", 0f, 30f, deg);
            AddSlider(n, "rope.waveSpeed", "Wave speed", 0f, 1f, num);
            AddSlider(n, "rope.waveLength", "Wave length", 0f, 1f, num);
            AddSlider(n, "rope.tension", "Tension", 0f, 1f, num);
            AddSlider(n, "rope.tipWeight", "Tip weight", 0f, 1f, num);

            n = AddFold(null, "shakes", "Shakes and jerks", "shakes.on");
            AddRange(n, "shakes.range");
            AddToggle(n, "shakes.outside", "Outside the range instead", "shakes.outside");
            string[] sz = { "small", "medium", "big" };
            string[] szTitle = { "Small shakes", "Medium shakes", "Big jerks" };
            for (int i = 0; i < 3; i++)
            {
                FxNode sn = AddFold(n, "shakes." + sz[i], szTitle[i], "shakes." + sz[i] + ".on");
                AddSlider(sn, "shakes." + sz[i] + ".strength", "Strength", 0f, 1f, num);
                AddSlider(sn, "shakes." + sz[i] + ".often", "How often", i == 0 ? 0.5f : (i == 1 ? 0.2f : 0.1f), i == 0 ? 12f : (i == 1 ? 6f : 3f), perSec);
                AddSlider(sn, "shakes." + sz[i] + ".seconds", "How long", 0.05f, i == 2 ? 1.5f : 1f, secs);
            }

            n = AddFold(null, "sway", "Idle sway", "sway.on");
            AddSlider(n, "sway.strength", "Strength", 0f, 1f, num);
            AddSlider(n, "sway.speed", "Speed", 0f, 1f, num);
            AddSlider(n, "sway.upDown", "Side to side / up and down", 0f, 1f, num);
            AddToggle(n, "sway.calmWhenMoving", "Calm while moving", "sway.calm");

            n = AddFold(null, "settle", "Settle bounce", "settle.on");
            AddSlider(n, "settle.strength", "Strength", 0f, 1f, num);
            AddSlider(n, "settle.springiness", "Springiness", 0f, 1f, num);
            AddSlider(n, "settle.speed", "Speed", 0f, 1f, num);
            AddSlider(n, "settle.sensitivity", "Sensitivity", 0f, 1f, num);

            n = AddFold(null, "mix", "Mix with animation", "mix.on");
            AddSlider(n, "mix.amount", "Jiggle amount", 0f, 1f, pct);

            n = AddFold(null, "follow", "Move with the avatar", "follow.on");
            AddSlider(n, "follow.amount", "Movement felt", 0f, 2f, pct);

            n = AddFold(null, "axes", "Swing directions", "axes.on");
            AddSlider(n, "axes.upDown", "Up and down", 0f, 1f, pct);
            AddSlider(n, "axes.sideToSide", "Side to side", 0f, 1f, pct);
            AddSlider(n, "axes.frontBack", "Forward and back", 0f, 1f, pct);
        }

        Text fxCtlNoteLast;

        void CheckFxTips()
        {
            List<string> missing = new List<string>(), unused = new List<string>();
            foreach (string k in fxTipUsed) if (!fxTips.ContainsKey(k)) missing.Add(k);
            foreach (string k in fxTips.Keys) if (!fxTipUsed.Contains(k)) unused.Add(k);
            Debug.Log("[Jiggle] no explanation: " + (missing.Count == 0 ? "(none)" : string.Join(", ", missing.ToArray())));
            Debug.Log("[Jiggle] tip keys with no control: " + (unused.Count == 0 ? "(none)" : string.Join(", ", unused.ToArray())));
        }

        // ----- one heading that folds, with its green light and "?"

        FxNode AddFold(FxNode parent, string key, string title, string onPath)
        {
            float indent = parent == null ? 0f : parent.indent + FX_INDENT;
            float w = fxCW - indent;
            GameObject go = new GameObject("Fx_" + key + "_Head", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            PlaceAt(go, fxContent, indent, 0f, w, 26f);
            Image img = go.GetComponent<Image>();
            img.color = parent == null ? FX_HEAD : FX_SUBHEAD;
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(1.15f, 1.15f, 1.3f, 1f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.95f, 1f);
            cb.selectedColor = Color.white;
            b.colors = cb;

            FxNode n = new FxNode();
            n.rt = go.GetComponent<RectTransform>();
            n.fold = true;
            n.open = false;
            n.title = title;
            n.indent = indent;
            n.onPath = onPath;
            n.caption = MakeLabel(go.transform, "Text", "", 8f, 0f, w - 70f, 26f, 13, TextAnchor.MiddleLeft, FontStyle.Bold);
            n.caption.horizontalOverflow = HorizontalWrapMode.Overflow;
            FxNode captured = n;
            b.onClick.AddListener(delegate { ToggleFxFold(captured); });

            // The green light at the right (its own click area), the "?" just left of it.
            if (onPath != null)
            {
                GameObject hit = new GameObject("LightHit", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                PlaceAt(hit, go.transform, w - 34f, 0f, 34f, 26f);
                Image hi = hit.GetComponent<Image>();
                hi.color = new Color(1f, 1f, 1f, 0f);
                Button hb = hit.GetComponent<Button>();
                hb.targetGraphic = hi;
                hb.transition = Selectable.Transition.None;
                string path = onPath;
                hb.onClick.AddListener(delegate { OnFxLightClicked(path); });
                n.light = MakeLight(hit.transform, 9f, 5f);
                FxCtl lc = new FxCtl();
                lc.path = onPath;
                lc.kind = 'b';
                lc.light = n.light;
                fxCtls.Add(lc);
            }
            Button chip = MakeChip(go.transform, key, fxPanelRT);
            RectTransform crt = (RectTransform)chip.transform;
            crt.anchorMin = new Vector2(1f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(onPath != null ? -38f : -6f, -6f);

            if (parent == null) fxTop.Add(n); else parent.kids.Add(n);
            fxAll.Add(n);
            UpdateFoldCaption(n);
            return n;
        }

        void ToggleFxFold(FxNode n)
        {
            n.open = !n.open;
            UpdateFoldCaption(n);
            FxRelayout();
        }

        static void UpdateFoldCaption(FxNode n)
        {
            if (n.caption != null) n.caption.text = (n.open ? "[-] " : "[+] ") + n.title;
        }

        // ----- rows

        FxCtl AddSlider(FxNode parent, string path, string label, float min, float max, Func<float, string> fmt)
        {
            float indent = parent.indent + FX_INDENT;
            float w = fxCW - indent;
            GameObject row = new GameObject("Fx_Row_" + path, typeof(RectTransform));
            RectTransform rrt = PlaceAt(row, fxContent, indent, 0f, w, 32f);
            Text lt = MakeLabel(row.transform, "Label", label, 0f, 0f, 104f, 32f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            lt.horizontalOverflow = HorizontalWrapMode.Wrap;

            GameObject go = (GameObject)Instantiate(fxStyle.gameObject);
            go.name = "Slider";
            PlaceAt(go, row.transform, 124f, 7f, w - 124f - 60f, 18f);
            Slider s = go.GetComponent<Slider>();
            s.onValueChanged = new Slider.SliderEvent();
            s.minValue = min;
            s.maxValue = max;
            s.wholeNumbers = false;
            s.value = min;
            go.SetActive(true);
            Text vt = MakeLabel(row.transform, "Value", "", w - 56f, 0f, 56f, 32f, 12, TextAnchor.MiddleRight, FontStyle.Normal);

            FxCtl c = new FxCtl();
            c.path = path;
            c.kind = 'f';
            c.slider = s;
            c.value = vt;
            c.fmt = fmt;
            FxCtl cc = c;
            s.onValueChanged.AddListener(delegate(float v) { OnFxFloat(cc, v); });

            // The "?" just left of the track.
            Button chip = MakeChip(go.transform, path, fxPanelRT);
            RectTransform crt = (RectTransform)chip.transform;
            crt.anchorMin = new Vector2(0f, 1f);
            crt.anchorMax = new Vector2(0f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-5f, -1f);

            FxNode rn = new FxNode();
            rn.rt = rrt;
            rn.h = 32f;
            rn.indent = indent;
            parent.kids.Add(rn);
            fxAll.Add(rn);
            fxCtls.Add(c);
            return c;
        }

        // A tick row: the green light at the left, the words after it.
        FxCtl AddToggle(FxNode parent, string path, string label, string tipKey)
        {
            float indent = parent.indent + FX_INDENT;
            float w = fxCW - indent;
            GameObject row = new GameObject("Fx_Row_" + path, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform rrt = PlaceAt(row, fxContent, indent, 0f, w, 26f);
            Image img = row.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0f);
            Button b = row.GetComponent<Button>();
            b.targetGraphic = img;
            b.transition = Selectable.Transition.None;
            FxLight light = MakeLight(row.transform, 2f, 5f);
            MakeLabel(row.transform, "Label", label, 26f, 0f, w - 26f - 20f, 26f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            FxCtl c = new FxCtl();
            c.path = path;
            c.kind = 'b';
            c.light = light;
            string p = path;
            b.onClick.AddListener(delegate { OnFxLightClicked(p); });
            Button chip = MakeChip(row.transform, tipKey, fxPanelRT);
            RectTransform crt = (RectTransform)chip.transform;
            crt.anchorMin = new Vector2(1f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-2f, -6f);

            FxNode rn = new FxNode();
            rn.rt = rrt;
            rn.h = 26f;
            rn.indent = indent;
            parent.kids.Add(rn);
            fxAll.Add(rn);
            fxCtls.Add(c);
            return c;
        }

        // The speed range: one bar, two markers, the live speed as a line.
        void AddRange(FxNode parent, string path)
        {
            float indent = parent.indent + FX_INDENT;
            float w = fxCW - indent;
            GameObject row = new GameObject("Fx_Row_" + path, typeof(RectTransform));
            RectTransform rrt = PlaceAt(row, fxContent, indent, 0f, w, 92f);
            MakeLabel(row.transform, "Label", "Shake while the bone moves between these speeds", 0f, 0f, w - 22f, 16f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            DualSlider d = DualSlider.Create(row.transform, "Range", 4f, 20f, w - 12f, 52f, fxStyle, uiFont, 0f, 3f);
            d.MinGap = 0.05f;
            d.Format = delegate(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture) + " m/s"; };
            Text live = MakeLabel(row.transform, "Live", "", 4f, 74f, w - 8f, 16f, 11, TextAnchor.MiddleLeft, FontStyle.Italic);
            live.color = new Color(0.8f, 0.86f, 0.95f, 1f);

            FxCtl c = new FxCtl();
            c.path = path;
            c.kind = 'r';
            c.dual = d;
            c.liveText = live;
            fxRangeCtl = c;
            d.Changed = delegate(float lo, float hi)
            {
                if (suppressCallbacks || selected == null) return;
                SetFxValue("shakes.rangeLow", lo);
                SetFxValue("shakes.rangeHigh", hi);
            };
            Button chip = MakeChip(row.transform, path, fxPanelRT);
            RectTransform crt = (RectTransform)chip.transform;
            crt.anchorMin = new Vector2(1f, 1f);
            crt.anchorMax = new Vector2(1f, 1f);
            crt.pivot = new Vector2(1f, 1f);
            crt.anchoredPosition = new Vector2(-2f, -2f);

            FxNode rn = new FxNode();
            rn.rt = rrt;
            rn.h = 92f;
            rn.indent = indent;
            parent.kids.Add(rn);
            fxAll.Add(rn);
            fxCtls.Add(c);
        }

        void AddNote(FxNode parent, string key, string text)
        {
            float indent = parent.indent + FX_INDENT;
            float w = fxCW - indent;
            GameObject row = new GameObject("Fx_Row_" + key, typeof(RectTransform));
            RectTransform rrt = PlaceAt(row, fxContent, indent, 0f, w, 32f);
            Text t = MakeLabel(row.transform, "Text", text, 2f, 0f, w - 4f, 32f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.color = new Color(0.78f, 0.84f, 0.95f, 1f);
            fxCtlNoteLast = t;
            FxNode rn = new FxNode();
            rn.rt = rrt;
            rn.h = 32f;
            rn.indent = indent;
            parent.kids.Add(rn);
            fxAll.Add(rn);
        }

        // ----- the small parts

        FxLight MakeLight(Transform parent, float x, float y)
        {
            GameObject go = new GameObject("Light", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(CanvasGroup));
            RectTransform rt = PlaceAt(go, parent, x, y, 16f, 16f);
            Image bg = go.GetComponent<Image>();
            bg.color = FX_LIGHT_BG;
            bg.raycastTarget = false;
            GameObject f = new GameObject("On", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            RectTransform frt = f.GetComponent<RectTransform>();
            frt.SetParent(rt, false);
            frt.anchorMin = new Vector2(0.18f, 0.18f);
            frt.anchorMax = new Vector2(0.82f, 0.82f);
            frt.offsetMin = Vector2.zero;
            frt.offsetMax = Vector2.zero;
            Image fi = f.GetComponent<Image>();
            fi.color = FX_LIGHT_ON;
            fi.raycastTarget = false;
            FxLight l = new FxLight();
            l.rt = rt;
            l.bg = bg;
            l.fill = fi;
            l.group = go.GetComponent<CanvasGroup>();
            l.group.interactable = false;
            l.group.blocksRaycasts = false;
            return l;
        }

        // A light inside an effect ("shakes.small.on") only counts while the effect's own light ("shakes.on") is on:
        // otherwise it is dimmed, so it does not look like it is doing something.
        bool FxLightUsable(string path)
        {
            string[] p = FxParts(path);
            if (p.Length < 3 || p[p.Length - 1] != "on") return true;
            return FxBool(p[0] + ".on");
        }

        static void SetLight(FxLight l, bool on, bool usable)
        {
            if (l == null) return;
            if (l.fill != null) l.fill.gameObject.SetActive(on);
            if (l.group != null) l.group.alpha = usable ? 1f : 0.4f;
        }

        // The little "?" button: 13 by 13, dark blue, white bold question mark.
        Button MakeChip(Transform parent, string tipKey, RectTransform bubbleRoot)
        {
            fxTipUsed.Add(tipKey);
            GameObject go = new GameObject("Chip", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.sizeDelta = new Vector2(13f, 13f);
            Image img = go.GetComponent<Image>();
            img.color = FX_CHIP;
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.highlightedColor = new Color(1.3f, 1.3f, 1.5f, 1f);
            cb.pressedColor = new Color(0.8f, 0.8f, 1f, 1f);
            b.colors = cb;
            Text t = MakeLabel(rt, "Q", "?", 0f, 0f, 13f, 13f, 10, TextAnchor.MiddleCenter, FontStyle.Bold);
            RectTransform trt = t.rectTransform;
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = Vector2.zero;
            trt.offsetMax = Vector2.zero;
            string key = tipKey;
            RectTransform root = bubbleRoot;
            b.onClick.AddListener(delegate { ShowFxTip(key, rt, root); });
            rt.SetAsLastSibling();
            return b;
        }

        // ----- the "?" bubble

        FxBubble BubbleFor(RectTransform root)
        {
            for (int i = 0; i < fxBubbles.Count; i++) if (fxBubbles[i].root == root) return fxBubbles[i];
            FxBubble b = new FxBubble();
            b.root = root;
            b.go = new GameObject("Help_Bubble", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            b.rt = PlaceAt(b.go, root, 0f, 0f, 320f, 60f);
            b.go.GetComponent<Image>().color = new Color(0.07f, 0.08f, 0.13f, 0.98f);
            b.text = MakeLabel(b.rt, "Text", "", 8f, 6f, 292f, 40f, 12, TextAnchor.UpperLeft, FontStyle.Normal);
            b.text.horizontalOverflow = HorizontalWrapMode.Wrap;
            b.text.color = new Color(0.92f, 0.95f, 1f, 1f);
            // A close cross in the corner.
            GameObject x = new GameObject("Close", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform xrt = PlaceAt(x, b.rt, 320f - 20f, 3f, 16f, 16f);
            x.GetComponent<Image>().color = new Color(0.45f, 0.18f, 0.18f, 1f);
            Button xb = x.GetComponent<Button>();
            xb.targetGraphic = x.GetComponent<Image>();
            FxBubble cap = b;
            xb.onClick.AddListener(delegate { cap.go.SetActive(false); cap.key = ""; });
            Text xt = MakeLabel(xrt, "X", "x", 0f, 0f, 16f, 16f, 11, TextAnchor.MiddleCenter, FontStyle.Bold);
            xt.rectTransform.anchorMin = Vector2.zero;
            xt.rectTransform.anchorMax = Vector2.one;
            xt.rectTransform.offsetMin = Vector2.zero;
            xt.rectTransform.offsetMax = Vector2.zero;
            b.go.SetActive(false);
            fxBubbles.Add(b);
            return b;
        }

        void ShowFxTip(string key, RectTransform chip, RectTransform root)
        {
            try
            {
                PluginChrome.RaiseWindowOf(chip);   // pressing a ? brings its window to the front
                FxBubble b = BubbleFor(root);
                if (b.go.activeSelf && b.key == key) { b.go.SetActive(false); b.key = ""; return; }
                // the bubble was moved up above the windows the last time: back under its panel to place it
                if (b.rt.parent != root) b.rt.SetParent(root, false);
                string txt;
                if (!fxTips.TryGetValue(key, out txt)) txt = "No explanation written yet for " + key + ".";
                b.key = key;
                b.text.text = txt;
                float bw = 320f;
                float th = TextHeight(b.text, bw - 36f, 60f);
                float bh = th + 16f;
                b.text.rectTransform.sizeDelta = new Vector2(bw - 36f, th);
                b.rt.sizeDelta = new Vector2(bw, bh);

                // Below the row or heading it explains, so neither it nor the heading above is covered; above it
                // only when there is no room below.
                RectTransform ctl = chip.parent as RectTransform;
                // a slider's whole row (its label and number too), not just the track
                if (ctl != null && ctl.parent != null && ctl.parent.name.StartsWith("Fx_Row_")) ctl = (RectTransform)ctl.parent;
                Vector3[] cc = new Vector3[4];
                (ctl != null ? ctl : chip).GetWorldCorners(cc);
                Vector3 ca = root.InverseTransformPoint(cc[0]), cb = root.InverseTransformPoint(cc[2]);
                Vector3 p = root.InverseTransformPoint(chip.position);
                Rect rr = root.rect;
                float cx = p.x - rr.xMin;
                float ctlTop = rr.yMax - cb.y, ctlBottom = rr.yMax - ca.y;
                // beside the panel where there is room (nothing covered), else below or above the row
                b.rt.anchoredPosition = PluginChrome.BubbleSpot(root, ctlTop, ctlBottom, cx, bw, bh);
                b.go.SetActive(true);
                b.go.transform.SetAsLastSibling();
                PluginChrome.KeepBubbleOnTop(b.rt, chip);   // drawn on top of every window, closes with its window
                PluginChrome.CloseOtherBubbles(b.go.transform);
                b.shownAt = Time.unscaledTime;
                b.leftAt = Time.unscaledTime;
            }
            catch (Exception e) { Debug.LogWarning("[Jiggle] help bubble failed: " + e.Message); }
        }

        // Shuts a bubble 5 seconds after the cursor left it (the cursor on it keeps it open).
        void TickFxBubbles()
        {
            for (int i = 0; i < fxBubbles.Count; i++)
            {
                FxBubble b = fxBubbles[i];
                if (b.go == null || !b.go.activeSelf) continue;
                bool inside = false;
                try { inside = RectTransformUtility.RectangleContainsScreenPoint(b.rt, Input.mousePosition, null); } catch { }
                if (inside) b.leftAt = -1f;
                else if (b.leftAt < 0f) b.leftAt = Time.unscaledTime;
                else if (Time.unscaledTime - b.leftAt > 5f) { b.go.SetActive(false); b.key = ""; }
            }
        }

        // ------------------------------------------------------------------ layout

        void FxRelayout()
        {
            if (fxContent == null) return;
            float y = 4f;
            for (int i = 0; i < fxTop.Count; i++) y = FxPlace(fxTop[i], y);
            fxContent.sizeDelta = new Vector2(0f, y + 8f);
            if (fxScroll != null)
            {
                float view = fxScroll.viewport != null ? fxScroll.viewport.rect.height : 0f;
                float maxY = Mathf.Max(0f, y + 8f - view);
                if (fxContent.anchoredPosition.y > maxY) fxContent.anchoredPosition = new Vector2(0f, maxY);
            }
        }

        float FxPlace(FxNode n, float y)
        {
            n.rt.gameObject.SetActive(true);
            n.rt.anchoredPosition = new Vector2(n.indent, -y);
            y += n.h + 4f;
            if (n.fold)
            {
                for (int i = 0; i < n.kids.Count; i++)
                {
                    if (n.open) y = FxPlace(n.kids[i], y);
                    else FxHide(n.kids[i]);
                }
            }
            return y;
        }

        void FxHide(FxNode n)
        {
            n.rt.gameObject.SetActive(false);
            for (int i = 0; i < n.kids.Count; i++) FxHide(n.kids[i]);
        }

        // The panel is as tall as the window (the window grows and shrinks with its top strip).
        void FitFxPanel(bool force)
        {
            if (fxPanelRT == null || window == null) return;
            // The height and the side come from the panel's own follower (PluginChrome.SidePanel); the scroll area
            // stretches with it. Only the rows need laying out again when the height changed.
            float h = fxPanelRT.rect.height;
            if (!force && Mathf.Abs(h - fxLastH) < 0.5f) return;
            fxLastH = h;
            FxRelayout();
        }

        // ------------------------------------------------------------------ reading and writing the settings

        FieldInfo FxField(Type type, string name)
        {
            string k = type.Name + "." + name;
            FieldInfo f;
            if (!fxFieldCache.TryGetValue(k, out f))
            {
                f = type.GetField(name, BindingFlags.Public | BindingFlags.Instance);
                fxFieldCache[k] = f;
            }
            return f;
        }

        // A fresh object with every default, for showing a setting nobody has touched.
        object FxDefault(Type type)
        {
            object o;
            if (!fxDefaults.TryGetValue(type.Name, out o)) { o = Activator.CreateInstance(type); fxDefaults[type.Name] = o; }
            return o;
        }

        // Reads a setting of one bone's config; a missing effect shows its defaults. Null if the path is wrong.
        object ReadFx(JiggleBoneConfig b, string path)
        {
            string[] parts = FxParts(path);
            FieldInfo ef = FxField(typeof(JiggleBoneConfig), parts[0]);
            if (ef == null) return null;
            object cur = b == null ? null : ef.GetValue(b);
            if (cur == null) cur = FxDefault(ef.FieldType);
            for (int i = 1; i < parts.Length; i++)
            {
                FieldInfo f = FxField(cur.GetType(), parts[i]);
                if (f == null) return null;
                object nx = f.GetValue(cur);
                if (i < parts.Length - 1 && nx == null) nx = FxDefault(f.FieldType);
                cur = nx;
            }
            return cur;
        }

        // Writes a setting, making the effect (with its defaults) the first time it is touched.
        void WriteFx(JiggleBoneConfig b, string path, object value)
        {
            string[] parts = FxParts(path);
            FieldInfo ef = FxField(typeof(JiggleBoneConfig), parts[0]);
            if (ef == null || b == null) return;
            object cur = ef.GetValue(b);
            if (cur == null) { cur = Activator.CreateInstance(ef.FieldType); ef.SetValue(b, cur); }
            for (int i = 1; i < parts.Length - 1; i++)
            {
                FieldInfo f = FxField(cur.GetType(), parts[i]);
                object nx = f.GetValue(cur);
                if (nx == null) { nx = Activator.CreateInstance(f.FieldType); f.SetValue(cur, nx); }
                cur = nx;
            }
            FieldInfo leaf = FxField(cur.GetType(), parts[parts.Length - 1]);
            if (leaf != null) leaf.SetValue(cur, value);
        }

        float FxFloat(string path)
        {
            object o = ReadFx(selected, path);
            return o is float ? (float)o : 0f;
        }

        bool FxBool(string path)
        {
            object o = ReadFx(selected, path);
            return o is bool && (bool)o;
        }

        // A change from the panel goes to the shown bone and everyone an edit to it reaches.
        void SetFxValue(string path, object value)
        {
            if (selected == null || config == null) return;
            WriteFx(selected, path, value);
            foreach (JiggleBoneConfig peer in EditPeers()) WriteFx(peer, path, value);
        }

        void OnFxFloat(FxCtl c, float v)
        {
            if (suppressCallbacks || selected == null) return;
            SetFxValue(c.path, v);
            if (c.value != null && c.fmt != null) c.value.text = c.fmt(v);
        }

        // A green light (or a tick row) was pressed.
        void OnFxLightClicked(string path)
        {
            try
            {
                if (selected == null) { SetStatus("pick a bone first"); return; }
                bool now = !FxBool(path);
                SetFxValue(path, now);
                RefreshFxUI();
                if (path.EndsWith(".on"))
                    SetStatus(FxEffectName(path) + (now ? " is on" : " is off") + " for "
                        + (editGroup != null ? "group '" + editGroup.name + "'" : "'" + selected.name + "'") + ". Save to keep it");
            }
            catch (Exception e) { Debug.LogWarning("[Jiggle] extra effects light failed: " + e); SetStatus("extra effects: " + e.Message); }
        }

        static string FxEffectName(string path)
        {
            string[] parts = path.Split('.');
            for (int i = 0; i < FX_EFFECTS.Length; i++)
                if (parts[0] == FX_EFFECTS[i])
                {
                    if (parts.Length == 3) return parts[1] == "small" ? "small shakes" : (parts[1] == "medium" ? "medium shakes" : "big jerks");
                    return FX_NAMES[i].ToLowerInvariant();
                }
            return path;
        }

        // ------------------------------------------------------------------ showing the settings

        void RefreshFxInfo()
        {
            if (fxInfo == null) return;
            string on = "";
            int n = 0;
            if (selected != null)
                for (int i = 0; i < FX_EFFECTS.Length; i++)
                {
                    object eff = ReadFx(selected, FX_EFFECTS[i] + ".on");
                    if (eff is bool && (bool)eff) { on += (n > 0 ? ", " : "") + FX_NAMES[i]; n++; }
                }
            fxInfo.text = selected == null ? "Pick a bone first."
                : (n == 0 ? "None of them are on for this bone." : "On for this bone: " + on + ".");
        }

        // Puts the shown bone's values on every control without triggering their clicks.
        void RefreshFxUI()
        {
            RefreshFxInfo();
            if (!fxReady) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            bool has = selected != null;
            try
            {
                for (int i = 0; i < fxCtls.Count; i++)
                {
                    FxCtl c = fxCtls[i];
                    if (c.kind == 'f')
                    {
                        float v = Mathf.Clamp(FxFloat(c.path), c.slider.minValue, c.slider.maxValue);
                        c.slider.value = v;
                        c.slider.interactable = has;
                        if (c.value != null) c.value.text = c.fmt(v);
                    }
                    else if (c.kind == 'b')
                    {
                        SetLight(c.light, has && FxBool(c.path), has && FxLightUsable(c.path));
                    }
                    else if (c.kind == 'r')
                    {
                        c.dual.Set(FxFloat("shakes.rangeLow"), FxFloat("shakes.rangeHigh"));
                        c.dual.Outside = FxBool("shakes.outside");
                        c.dual.Interactable = has;
                    }
                }
                if (fxSub != null)
                    fxSub.text = !has ? "Pick a bone in the main window first"
                        : (editGroup != null ? "Editing group '" + editGroup.name + "' (" + MembersOf(editGroup).Count + " bones)" : "Editing '" + selected.name + "'");
            }
            finally { suppressCallbacks = was; }
            RefreshFxNotes();
        }

        // The rope note: how many bones the rope can move below the shown bone.
        void RefreshFxNotes()
        {
            if (fxRopeNote == null) return;
            JiggleBone jb = BoneOfConfig(selected);
            string t;
            if (selected == null) t = "";
            else if (jb == null) t = "This bone is not on the loaded model, so the rope has nothing to move.";
            else
            {
                int n = jb.LineBelow();
                t = n <= 0 ? "No bones below this one: the rope can only add a small wave to this bone itself. Pick a hair or tail bone that has bones below it."
                    : n + " bone(s) below this one carry the rope. It stops at another jiggle bone.";
            }
            if (fxRopeNote.text != t) fxRopeNote.text = t;
        }

        JiggleBone BoneOfConfig(JiggleBoneConfig c)
        {
            if (c == null) return null;
            for (int i = 0; i < bones.Count; i++) if (bones[i].Config == c) return bones[i];
            return null;
        }

        // Called every frame while the panel is open.
        void TickFxUi()
        {
            if (!fxReady || fxPanel == null || !fxPanel.activeSelf) return;
            try
            {
                FitFxPanel(false);
                TickFxBubbles();

                // The live speed line on the range bar.
                if (fxRangeCtl != null && fxRangeCtl.dual != null && fxRangeCtl.dual.gameObject.activeInHierarchy)
                {
                    JiggleBone jb = BoneOfConfig(selected);
                    DualSlider d = fxRangeCtl.dual;
                    if (jb == null)
                    {
                        d.SetLive(-1f, false);
                        fxRangeCtl.liveText.text = selected == null ? "" : "no model loaded";
                    }
                    else
                    {
                        float sp = jb.LiveSpeed;
                        bool outside = FxBool("shakes.outside");
                        bool inside = sp >= d.Low && sp <= d.High;
                        bool fires = outside ? !inside : inside;
                        d.SetLive(sp, fires);
                        fxRangeCtl.liveText.text = "Speed now: " + sp.ToString("0.00", CultureInfo.InvariantCulture) + " m/s.  "
                            + (fires ? "Shakes can happen." : "Quiet at this speed.");
                    }
                }

                // The lights and notes follow reality about 5 times a second.
                if (Time.unscaledTime >= fxNextRefresh)
                {
                    fxNextRefresh = Time.unscaledTime + 0.2f;
                    bool has = selected != null;
                    for (int i = 0; i < fxCtls.Count; i++)
                        if (fxCtls[i].kind == 'b') SetLight(fxCtls[i].light, has && FxBool(fxCtls[i].path), has && FxLightUsable(fxCtls[i].path));
                    RefreshFxNotes();
                    RefreshFxInfo();
                }
            }
            catch (Exception e)
            {
                if (!fxTickLogged) { fxTickLogged = true; Debug.LogWarning("[Jiggle] extra effects panel update failed: " + e.Message); }
            }
        }

        bool fxTickLogged;
    }
}
