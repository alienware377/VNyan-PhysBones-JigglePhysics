using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace PhysBones
{
    // "Find chains for me": looks through the loaded model for bones that are named like hair, a
    // tail, a skirt, ears, a bust or cloth, leaves out everything that already has a chain, and
    // shows the rest as a checklist on the right. Ticked rows become new chains with starter
    // settings that suit their kind. It never offers the model's body bones (Hips, Spine, Chest,
    // Neck, Head, arms, legs) and never changes a chain that exists. Built at runtime.
    public partial class PhysBonePlugin
    {
        const float FIND_PANEL_W = 340f;

        class FindRow
        {
            public string key, label, type;
            public List<Transform> roots = new List<Transform>();
            public int bones;
            public bool ticked = true;
        }

        readonly List<FindRow> findRows = new List<FindRow>();
        // "Already set up" lines, in the order found: label -> number of chains.
        readonly List<string> findDoneOrder = new List<string>();
        readonly Dictionary<string, int> findDoneCount = new Dictionary<string, int>();
        readonly Dictionary<string, string> findDoneType = new Dictionary<string, string>();

        GameObject finderPanel;
        Text finderTitle, finderSub, finderAddText;
        RectTransform finderContent;
        ScrollRect finderScroll;

        // ----- the button and the panel -----

        void SetupFinderPanel()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            float W = wrt.rect.width, H = wrt.rect.height;

            // Beside the window on the side with room, as tall as the window, never past the screen.
            H = Mathf.Max(H, 420f);
            finderPanel = PluginChrome.SidePanel(wrt, "Find_Panel", FIND_PANEL_W, 420f).gameObject;

            float P = 12f, cw = FIND_PANEL_W - 2f * P;
            float y = 10f;
            float titleW = FIND_PANEL_W - P - PluginChrome.XInset - PluginChrome.XSize - 4f;
            finderTitle = MakeLabel(finderPanel.transform, "Find_Title", "", P, y, titleW, 20f, 13, TextAnchor.MiddleLeft, FontStyle.Bold);
            y += 22f;
            finderSub = MakeLabel(finderPanel.transform, "Find_Sub", "", P, y, cw, 40f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            finderSub.horizontalOverflow = HorizontalWrapMode.Wrap;
            y += 44f;

            float bw = (cw - 2f * 6f) / 3f;
            MakeButton(finderPanel.transform, "Find_TickAll", "Tick all", P, y, bw, 26f, delegate { TickFind(true); });
            MakeButton(finderPanel.transform, "Find_UntickAll", "Untick all", P + bw + 6f, y, bw, 26f, delegate { TickFind(false); });
            Button add = MakeButton(finderPanel.transform, "Find_Add", "Add ticked", P + 2f * (bw + 6f), y, bw, 26f, OnFindAddClicked);
            finderAddText = add.GetComponentInChildren<Text>(true);
            y += 32f;

            GameObject sc = new GameObject("Find_Scroll", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(ScrollRect));
            PlaceAt(sc, finderPanel.transform, P, y, cw, H - y - P);
            PluginChrome.Stretch(sc.GetComponent<RectTransform>(), P, y, P, P);
            sc.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.25f);

            GameObject vp = new GameObject("Viewport", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(RectMask2D));
            RectTransform vrt = vp.GetComponent<RectTransform>();
            vrt.SetParent(sc.transform, false);
            vrt.anchorMin = new Vector2(0f, 0f);
            vrt.anchorMax = new Vector2(1f, 1f);
            vrt.pivot = new Vector2(0f, 1f);
            vrt.offsetMin = new Vector2(2f, 2f);
            vrt.offsetMax = new Vector2(-2f, -2f);
            vp.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);

            GameObject ct = new GameObject("Content", typeof(RectTransform));
            finderContent = ct.GetComponent<RectTransform>();
            finderContent.SetParent(vrt, false);
            finderContent.anchorMin = new Vector2(0f, 1f);
            finderContent.anchorMax = new Vector2(1f, 1f);
            finderContent.pivot = new Vector2(0f, 1f);
            finderContent.offsetMin = new Vector2(0f, 0f);
            finderContent.offsetMax = new Vector2(0f, 0f);
            finderContent.sizeDelta = new Vector2(0f, 0f);

            finderScroll = sc.GetComponent<ScrollRect>();
            finderScroll.content = finderContent;
            finderScroll.viewport = vrt;
            finderScroll.horizontal = false;
            finderScroll.vertical = true;
            finderScroll.movementType = ScrollRect.MovementType.Clamped;
            finderScroll.scrollSensitivity = 18f;
            PluginChrome.AddScrollBar(finderScroll);

            PluginChrome.EnsureCloseX(finderPanel.GetComponent<RectTransform>(), CloseFinder, uiFont);
            finderPanel.SetActive(false);
        }

        void CloseFinder()
        {
            if (finderPanel != null) finderPanel.SetActive(false);
        }

        void OnFindClicked()
        {
            try
            {
                if (finderPanel == null) { SetStatus("find chains is not available in this window"); return; }
                if (finderPanel.activeSelf) { CloseFinder(); return; }
                EnsureAvatar();
                if (boundAvatar == null) { SetStatus("no model is loaded yet: load your avatar, then try again"); return; }
                ScanFind();
                ClosePicker();
                finderPanel.SetActive(true);
                finderPanel.transform.SetAsLastSibling();
                RebuildFindRows();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhysBones] find chains failed: " + e);
                SetStatus("find chains failed: " + e.Message);
            }
        }

        // ----- looking through the model -----

        class ExistingRoot
        {
            public Transform root;
            public HashSet<string> ignoreLower = new HashSet<string>();
        }

        void ScanFind()
        {
            findRows.Clear();
            findDoneOrder.Clear();
            findDoneCount.Clear();
            findDoneType.Clear();

            List<ExistingRoot> existing = new List<ExistingRoot>();
            if (config != null && config.chains != null)
                foreach (ChainConfig ch in config.chains)
                {
                    if (ch == null || string.IsNullOrEmpty(ch.rootBone)) continue;
                    Transform r = BoneUtil.Find(boundAvatar.transform, boundAnimator, ch.rootBone);
                    if (r == null) continue;
                    ExistingRoot er = new ExistingRoot();
                    er.root = r;
                    if (ch.ignore != null)
                        foreach (string ig in ch.ignore)
                            if (!string.IsNullOrEmpty(ig)) er.ignoreLower.Add(ig.ToLowerInvariant());
                    existing.Add(er);
                }

            Dictionary<string, FindRow> byKey = new Dictionary<string, FindRow>();
            VisitFind(boundAvatar.transform, true, existing, byKey);

            int total = 0;
            foreach (FindRow r in findRows) total += r.roots.Count;
            int done = 0;
            foreach (KeyValuePair<string, int> kv in findDoneCount) done += kv.Value;
            Debug.Log("[PhysBones] find chains: " + total + " new chain(s) in " + findRows.Count + " row(s), "
                + done + " already set up");
            foreach (FindRow r in findRows)
                Debug.Log("[PhysBones] find chains:   " + r.type + " '" + r.label + "' " + r.roots.Count + " chain(s), " + r.bones + " bones");
        }

        void VisitFind(Transform t, bool isAvatarRoot, List<ExistingRoot> existing, Dictionary<string, FindRow> byKey)
        {
            if (!isAvatarRoot && !IsMeshObject(t))
            {
                string type = ClassifyBone(t.name);
                if (type != null)
                {
                    bool holds;
                    string body = BoneUtil.BodyBoneName(t, boundAnimator, out holds);
                    if (body == null)
                    {
                        int bones, joints;
                        CountSubtree(t, out bones, out joints);
                        // Needs at least one bone with exactly one child to swing. A bare tip or a
                        // bone that only splits has nothing a chain could move.
                        if (joints >= 1) AddFound(t, type, bones, existing, byKey);
                        return;
                    }
                    // A body bone, or something that holds one: never offered. Look below it.
                }
            }
            for (int i = 0; i < t.childCount; i++)
                VisitFind(t.GetChild(i), false, existing, byKey);
        }

        // A mesh or a model part is not a bone.
        static bool IsMeshObject(Transform t)
        {
            return t.GetComponent<Renderer>() != null;
        }

        static void CountSubtree(Transform t, out int bones, out int joints)
        {
            bones = 1;
            joints = t.childCount == 1 ? 1 : 0;
            for (int i = 0; i < t.childCount; i++)
            {
                int b, j;
                CountSubtree(t.GetChild(i), out b, out j);
                bones += b;
                joints += j;
            }
        }

        void AddFound(Transform t, string type, int bones, List<ExistingRoot> existing, Dictionary<string, FindRow> byKey)
        {
            string stem = StemOf(t.name);
            string label = LabelFor(stem, type);
            string key = type + "|" + stem;

            string why = CoveredBy(t, existing);
            if (why != null)
            {
                string line = label;
                int n;
                if (!findDoneCount.TryGetValue(line, out n)) { findDoneOrder.Add(line); findDoneType[line] = type; }
                findDoneCount[line] = n + 1;
                return;
            }

            FindRow row;
            if (!byKey.TryGetValue(key, out row))
            {
                row = new FindRow();
                row.key = key;
                row.label = label;
                row.type = type;
                byKey[key] = row;
                findRows.Add(row);
            }
            row.roots.Add(t);
            row.bones += bones;
        }

        // Non-null when a chain already moves this bone (it sits under that chain's root), or a chain
        // starts somewhere inside it (adding this one would move the same bones twice).
        static string CoveredBy(Transform t, List<ExistingRoot> existing)
        {
            for (int i = 0; i < existing.Count; i++)
            {
                Transform e = existing[i].root;
                if (IsDescendantOrSelf(t, e)) return "under an existing chain";
                if (IsDescendantOrSelf(e, t)) return "holds an existing chain";
            }
            return null;
        }

        // ----- telling bones apart by name -----

        // Splits a bone name into lower-case words: on _ - . spaces, on capitals (BustL = bust, l)
        // and between letters and digits. Digits are dropped.
        static List<string> NameWords(string name)
        {
            List<string> words = new List<string>();
            StringBuilder cur = new StringBuilder();
            char prev = ' ';
            for (int i = 0; i < name.Length; i++)
            {
                char c = name[i];
                if (!char.IsLetter(c))
                {
                    if (cur.Length > 0) { words.Add(cur.ToString().ToLowerInvariant()); cur.Length = 0; }
                    prev = c;
                    continue;
                }
                if (cur.Length > 0 && char.IsUpper(c) && char.IsLower(prev))
                {
                    words.Add(cur.ToString().ToLowerInvariant());
                    cur.Length = 0;
                }
                cur.Append(c);
                prev = c;
            }
            if (cur.Length > 0) words.Add(cur.ToString().ToLowerInvariant());
            return words;
        }

        static bool In(string w, params string[] set)
        {
            for (int i = 0; i < set.Length; i++) if (w == set[i]) return true;
            return false;
        }

        static readonly string[] TAIL_OWNERS =
        {
            "fox", "cat", "wolf", "dog", "bunny", "rabbit", "cow", "dragon", "lizard", "fish", "demon", "devil",
            "squirrel", "raccoon", "tanuki", "kitsune", "neko", "horse", "deer", "snake", "sheep", "mouse", "rat",
            "lion", "tiger", "bear", "imp", "succubus", "beast", "animal"
        };

        static readonly string[] EAR_OWNERS =
        {
            "cat", "fox", "dog", "wolf", "bunny", "rabbit", "elf", "beast", "animal", "neko", "kemono", "usa", "inu"
        };

        // "hair", "tail", "skirt", "ears", "breast" or "cloth" for a bone that is named like one, else null.
        // Names match whole words (so "ear" is not "head" or "bear"), in common English and
        // Japanese romaji, and the VRoid secondary bones ("J_Sec_...").
        static string ClassifyBone(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            List<string> w = NameWords(name);
            if (w.Count == 0) return null;
            string compact = string.Join("", w.ToArray());

            // Hair that has "tail" in its name is still hair.
            if (compact.Contains("twintail") || compact.Contains("ponytail") || compact.Contains("pigtail")
                || compact.Contains("sidetail") || compact.Contains("hairtail")) return "hair";

            for (int i = 0; i < w.Count; i++)
            {
                string s = w[i];
                if (In(s, "ear", "ears", "mimi", "kemomimi", "nekomimi", "usamimi", "inumimi", "kitsunemimi")) return "ears";
                if (s.Length > 4 && s.EndsWith("mimi")) return "ears";
                if (s.Length > 3 && s.EndsWith("ear") && Array.IndexOf(EAR_OWNERS, s.Substring(0, s.Length - 3)) >= 0) return "ears";
            }
            for (int i = 0; i < w.Count; i++)
                if (In(w[i], "bust", "breast", "breasts", "boob", "boobs", "booba", "oppai", "chichi", "mune", "bosom")) return "breast";
            for (int i = 0; i < w.Count; i++)
            {
                string s = w[i];
                if (In(s, "tail", "tails", "shippo")) return "tail";
                if (s.Length > 4 && s.EndsWith("tail") && Array.IndexOf(TAIL_OWNERS, s.Substring(0, s.Length - 4)) >= 0) return "tail";
            }
            for (int i = 0; i < w.Count; i++)
            {
                string s = w[i];
                if (In(s, "skirt", "skirts", "sukato", "sukaato", "kilt", "tutu", "hakama", "petticoat", "dress")) return "skirt";
                if (s.Length > 5 && s.EndsWith("skirt")) return "skirt";
            }
            for (int i = 0; i < w.Count; i++)
            {
                string s = w[i];
                if (In(s, "hair", "hairs", "kami", "kaminoke", "ahoge", "bangs", "bang", "fringe", "braid", "braids",
                    "tuft", "tufts", "curl", "curls", "sidehair", "forelock")) return "hair";
                if (s.Length > 4 && (s.StartsWith("hair") || s.EndsWith("hair")) && s != "chair"
                    && !In(s, "hairpin", "hairpins", "hairclip", "hairband", "hairtie", "hairstick", "hairpiece")) return "hair";
            }
            for (int i = 0; i < w.Count; i++)
                if (In(w[i], "cloth", "clothes", "cape", "cloak", "mantle", "manto", "scarf", "muffler", "ribbon", "ribbons",
                    "ribon", "sash", "obi", "frill", "frills", "himo", "fabric", "coat", "tailcoat", "apron", "hood", "flap",
                    "lace", "tassel", "tassels", "pompom")) return "cloth";

            // A VRoid secondary bone with no word we know is still something that is meant to move.
            if (name.StartsWith("J_Sec_", StringComparison.OrdinalIgnoreCase)) return "cloth";
            return null;
        }

        // The name without sides, numbers and VRoid prefixes: bones that differ only by those belong together.
        static string StemOf(string name)
        {
            List<string> w = NameWords(name);
            List<string> keep = new List<string>();
            for (int i = 0; i < w.Count; i++)
            {
                string s = w[i];
                if (In(s, "j", "sec", "opt", "bip", "adj", "l", "r", "c", "left", "right", "center", "centre", "bone", "joint")) continue;
                keep.Add(s);
            }
            return string.Join(" ", keep.ToArray());
        }

        static string LabelFor(string stem, string type)
        {
            string generic = DefaultLabel(type);
            if (stem.Length == 0 || In(stem, "hair", "tail", "ear", "ears", "skirt", "bust", "breast", "breasts", "cloth", "boob", "boobs"))
                return generic;
            return char.ToUpperInvariant(stem[0]) + stem.Substring(1);
        }

        static string DefaultLabel(string type)
        {
            switch (type)
            {
                case "hair": return "Hair";
                case "tail": return "Tail";
                case "ears": return "Ears";
                case "skirt": return "Skirt";
                case "breast": return "Breast";
                default: return "Cloth";
            }
        }

        // ----- the checklist -----

        const float FIND_ROW_H = 24f;
        const float FIND_HEAD_H = 22f;
        static readonly string[] FIND_KINDS = { "hair", "tail", "ears", "skirt", "breast", "cloth" };

        // Which folds of the list are open (remembered in a small file).
        PluginChrome.FoldMemory findFold;
        PluginChrome.HelpChips findHelp;

        static string KindTitle(string type)
        {
            string d = DefaultLabel(type);
            return type == "cloth" ? "Cloth and ribbons" : d;
        }

        // A heading row that folds. Returns whether it is open.
        bool FindHead(ref float y, float rowW, float indent, string id, string text, bool openByDefault, string tipKey)
        {
            if (findFold == null) findFold = new PluginChrome.FoldMemory("physbones.find.txt");
            bool open = findFold.Get(id, openByDefault);
            GameObject go = new GameObject("Find_Head", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            RectTransform rt = PlaceAt(go, finderContent, indent, y, rowW - indent, FIND_HEAD_H - 2f);
            Image img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, indent > 0f ? 0.05f : 0.10f);
            Button b = go.GetComponent<Button>();
            b.targetGraphic = img;
            string key = id;
            b.onClick.AddListener(delegate { findFold.Set(key, !findFold.Get(key, openByDefault)); RebuildFindRows(); });
            Text t = MakeLabel(go.transform, "Text", (open ? "[-] " : "[+] ") + text, 6f, 0f, rowW - indent - 28f, FIND_HEAD_H - 2f, 12,
                TextAnchor.MiddleLeft, FontStyle.Bold);
            t.color = indent > 0f ? new Color(0.86f, 0.9f, 1f, 1f) : Color.white;
            if (findHelp != null) findHelp.Add(rt, tipKey);
            y += FIND_HEAD_H;
            return open;
        }

        void RebuildFindRows()
        {
            if (finderContent == null || finderPanel == null || !finderPanel.activeSelf) return;
            float keep = finderContent.anchoredPosition.y;
            for (int i = finderContent.childCount - 1; i >= 0; i--)
            {
                GameObject old = finderContent.GetChild(i).gameObject;
                old.SetActive(false);   // Destroy only takes effect at the end of the frame
                Destroy(old);
            }

            int total = 0;
            foreach (FindRow r in findRows) total += r.roots.Count;
            finderTitle.text = total == 0 ? "Nothing new found" : "Found " + total + (total == 1 ? " chain" : " chains");
            if (total > 0)
                finderSub.text = "Tick the ones you want, then press Add ticked. Each kind starts with settings that suit it. Press Save to keep them.";
            else if (findDoneOrder.Count > 0)
                finderSub.text = "Every hair, tail, skirt, ear and cloth bone this model has is already set up. Use Bones to add one by hand.";
            else
                finderSub.text = "No bone is named like hair, a tail, a skirt, ears or cloth. Use Bones to pick one by hand.";

            float rowW = FIND_PANEL_W - 24f - 4f;
            float y = 0f;

            if (total > 0)
            {
                if (FindHead(ref y, rowW, 0f, "found", "Found (" + total + (total == 1 ? " chain)" : " chains)"), true, "Find_Found"))
                {
                    for (int k = 0; k < FIND_KINDS.Length; k++)
                    {
                        string kind = FIND_KINDS[k];
                        int chainsOfKind = 0;
                        foreach (FindRow r in findRows) if (r.type == kind) chainsOfKind += r.roots.Count;
                        if (chainsOfKind == 0) continue;
                        y += 2f;
                        if (!FindHead(ref y, rowW, 10f, "found/" + kind, KindTitle(kind) + " (" + chainsOfKind + ")", true, "Find_Kind")) continue;
                        for (int i = 0; i < findRows.Count; i++)
                        {
                            FindRow row = findRows[i];
                            if (row.type != kind) continue;
                            FindRow cap = row;
                            GameObject go = new GameObject("Row", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
                            PlaceAt(go, finderContent, 20f, y, rowW - 20f, FIND_ROW_H - 2f);
                            Button btn = go.GetComponent<Button>();
                            btn.targetGraphic = go.GetComponent<Image>();
                            btn.onClick.AddListener(delegate { cap.ticked = !cap.ticked; RefreshFindLabels(); });
                            go.GetComponent<Image>().color = row.ticked ? ROW_IN : ROW_OUT;
                            Text t = MakeLabel(go.transform, "Text", RowText(row), 6f, 0f, rowW - 28f, FIND_ROW_H - 2f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
                            t.color = new Color(0.9f, 0.92f, 1f, 1f);
                            y += FIND_ROW_H;
                        }
                    }
                }
                y += 6f;
            }

            if (findDoneOrder.Count > 0)
            {
                int doneChains = 0;
                foreach (KeyValuePair<string, int> kv in findDoneCount) doneChains += kv.Value;
                if (FindHead(ref y, rowW, 0f, "done", "Already set up (" + doneChains + (doneChains == 1 ? " chain)" : " chains)"), false, "Find_Done"))
                {
                    for (int k = 0; k < FIND_KINDS.Length; k++)
                    {
                        string kind = FIND_KINDS[k];
                        int chainsOfKind = 0;
                        for (int i = 0; i < findDoneOrder.Count; i++)
                            if (findDoneType[findDoneOrder[i]] == kind) chainsOfKind += findDoneCount[findDoneOrder[i]];
                        if (chainsOfKind == 0) continue;
                        y += 2f;
                        if (!FindHead(ref y, rowW, 10f, "done/" + kind, KindTitle(kind) + " (" + chainsOfKind + ")", true, "Find_Kind")) continue;
                        for (int i = 0; i < findDoneOrder.Count; i++)
                        {
                            string label = findDoneOrder[i];
                            if (findDoneType[label] != kind) continue;
                            int n = findDoneCount[label];
                            Text d = MakeLabel(finderContent, "Done_Row", label + "  (" + n + (n == 1 ? " chain)" : " chains)"), 24f, y, rowW - 24f, 18f, 12,
                                TextAnchor.MiddleLeft, FontStyle.Normal);
                            d.color = new Color(0.62f, 0.66f, 0.74f, 1f);
                            y += 20f;
                        }
                    }
                }
            }

            finderContent.sizeDelta = new Vector2(0f, y);
            RectTransform vp = finderContent.parent as RectTransform;
            float view = vp != null ? vp.rect.height : 100f;
            finderContent.anchoredPosition = new Vector2(0f, Mathf.Clamp(keep, 0f, Mathf.Max(0f, y - view)));
            UpdateFindAddText();
        }

        static string RowText(FindRow r)
        {
            string counts = r.roots.Count == 1
                ? "(" + r.bones + (r.bones == 1 ? " bone)" : " bones)")
                : "(" + r.roots.Count + " chains, " + r.bones + " bones)";
            return (r.ticked ? "[x]  " : "[ ]  ") + r.label + "  " + counts;
        }

        void RefreshFindLabels()
        {
            // Rows are rebuilt from their data; the scroll position is kept.
            RebuildFindRows();
        }

        void TickFind(bool on)
        {
            foreach (FindRow r in findRows) r.ticked = on;
            RebuildFindRows();
        }

        int TickedFindChains()
        {
            int n = 0;
            foreach (FindRow r in findRows) if (r.ticked) n += r.roots.Count;
            return n;
        }

        void UpdateFindAddText()
        {
            if (finderAddText != null) finderAddText.text = "Add ticked (" + TickedFindChains() + ")";
        }

        // ----- adding what was ticked -----

        void OnFindAddClicked()
        {
            try
            {
                if (config == null || boundAvatar == null) return;
                if (config.chains == null) config.chains = new List<ChainConfig>();

                int added = 0, skipped = 0, groupsMade = 0;
                string lastGroup = null;
                for (int ri = 0; ri < findRows.Count; ri++)
                {
                    FindRow row = findRows[ri];
                    if (!row.ticked) continue;

                    List<string> names = new List<string>();
                    for (int k = 0; k < row.roots.Count; k++)
                    {
                        Transform root = row.roots[k];
                        if (root == null) { skipped++; continue; }
                        // A chain finds its bone by name, so two bones with one name could not be told apart.
                        if (BoneUtil.Find(boundAvatar.transform, boundAnimator, root.name) != root)
                        {
                            Debug.LogWarning("[PhysBones] find chains: '" + root.name + "' is used by more than one bone, skipped");
                            skipped++;
                            continue;
                        }
                        ChainConfig ch = new ChainConfig();
                        ch.name = UniqueChainName(row.type + "_" + root.name);
                        ch.rootBone = root.name;
                        ApplyStarterSettings(ch, row.type);
                        config.chains.Add(ch);
                        names.Add(ch.name);
                        added++;
                    }

                    // Several chains of one kind go into a group, so one slider edit tunes them all.
                    if (names.Count >= 2)
                    {
                        ChainGroupConfig g = new ChainGroupConfig();
                        g.name = UniqueGroupName(row.label);
                        g.members.AddRange(names);
                        Groups().Add(g);
                        groupsMade++;
                        lastGroup = g.name;
                    }
                }

                if (added == 0)
                {
                    SetStatus(skipped > 0 ? "nothing added (" + skipped + " skipped, see the log)" : "nothing ticked, so nothing was added");
                    return;
                }

                RebindAll();
                RefreshChainList();
                RebuildPickerRows();
                RefreshGroupUI();
                SelectChain(config.chains.Count - 1);

                string msg = "added " + added + " chain(s)";
                if (groupsMade > 0) msg += " in " + groupsMade + " group(s)";
                if (skipped > 0) msg += ", " + skipped + " skipped";
                msg += ". Save keeps them, Reload undoes them";
                SetStatus(msg);
                Debug.Log("[PhysBones] find chains: added " + added + " chain(s), " + groupsMade + " group(s)" + (lastGroup != null ? " (last: " + lastGroup + ")" : ""));

                // Show what is left (the added chains now count as set up).
                ScanFind();
                RebuildFindRows();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PhysBones] find chains: adding failed: " + e);
                SetStatus("adding chains failed: " + e.Message);
            }
        }

        // Starter values for each kind: loose and bouncy for ears and tails, firm for skirts,
        // very bouncy for breasts. Ears and breasts also ignore the wind.
        static void ApplyStarterSettings(ChainConfig c, string type)
        {
            switch (type)
            {
                case "hair":
                    c.pull = 0.10f; c.spring = 0.30f; c.stiffness = 0.10f; c.gravity = 0.05f;
                    c.limitType = "angle"; c.maxAngle = 60f; c.radius = 0.01f;
                    break;
                case "tail":
                    c.pull = 0.12f; c.spring = 0.35f; c.stiffness = 0.12f; c.gravity = 0.02f;
                    c.limitType = "angle"; c.maxAngle = 60f; c.radius = 0.02f;
                    break;
                case "ears":
                    c.pull = 0.20f; c.spring = 0.40f; c.stiffness = 0.25f; c.gravity = 0.02f;
                    c.limitType = "angle"; c.maxAngle = 35f; c.radius = 0.01f;
                    c.ignoreWind = true;
                    break;
                case "skirt":
                    c.pull = 0.30f; c.spring = 0.15f; c.stiffness = 0.25f; c.gravity = 0.30f; c.immobile = 0.2f;
                    c.limitType = "angle"; c.maxAngle = 45f; c.radius = 0.015f;
                    break;
                case "breast":
                    c.pull = 0.08f; c.spring = 0.80f; c.stiffness = 0.05f; c.gravity = 0.05f;
                    c.limitType = "angle"; c.maxAngle = 45f; c.radius = 0.02f;
                    c.ignoreWind = true;
                    break;
                default:
                    c.pull = 0.15f; c.spring = 0.25f; c.stiffness = 0.15f; c.gravity = 0.15f; c.immobile = 0.1f;
                    c.limitType = "angle"; c.maxAngle = 60f; c.radius = 0.015f;
                    break;
            }
        }
    }
}
