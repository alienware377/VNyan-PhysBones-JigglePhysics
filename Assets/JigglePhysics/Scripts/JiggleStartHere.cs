using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace JigglePhysics
{
    // The strip at the top of the tuning window: a short "Start here" guide that can be folded
    // away (and stays folded), the "Calm down" button, and one warning line for things that
    // need attention (body bones, bones the model does not have). Also the body-bone check for
    // the bone browser. Built at runtime, so the .vnobj bundle did not need a rebuild.
    public partial class JigglePhysicsPlugin
    {
        const string UI_FILE = "jigglephysics.ui.json";
        const float SH_TOP = 58f;     // under the status line
        const float SH_HDR = 26f;

        static readonly string[] START_STEPS =
        {
            "1. Press Bones, then click a soft part (VRoid: J_Sec_L_Bust1).",
            "2. Move the sliders. You see the change on your model.",
            "3. Press Save so VNyan remembers it next time.",
            "4. Body going wild? Press Calm down, then Remove that bone."
        };

        Button shToggleBtn, shWarnBtn;
        Text shToggleText, shSteps, shWarn, shWarnBtnText;
        GameObject shPanel;
        bool shCollapsed;
        float shBlockH;
        string warnText = "";
        Action warnAct;

        // Bones of this config that sit on a body bone and were not added on purpose, and bones
        // the model does not have. Filled by RebindAll.
        readonly List<string> bodyWarn = new List<string>();
        readonly List<string> missingBones = new List<string>();      // not on this model (maybe another model's)
        readonly List<string> starterMissing = new List<string>();    // the installer's two examples among them

        // The box in the bone browser. Not remembered: every session starts with body bones refused.
        bool allowBodyPick;

        // ----- the strip -----

        void SetupStartHere()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;

            if (tmplButton == null)
            {
                tmplButton = FindControl<Button>("Button_Save");
                if (tmplButton != null)
                {
                    Image bi = tmplButton.GetComponent<Image>();
                    if (bi != null) inputSprite = bi.sprite;
                }
            }

            shCollapsed = ReadStartHereCollapsed();
            float P = 12f, W = wrt.rect.width, cw = W - 2f * P;

            shToggleBtn = MakeButton(window.transform, "SH_Toggle", "", P, SH_TOP, 150f, SH_HDR, OnStartHereClicked);
            shToggleText = shToggleBtn.GetComponentInChildren<Text>(true);

            Button calm = MakeButton(window.transform, "SH_Calm", "Calm down (reset)", W - P - 150f, SH_TOP, 150f, SH_HDR, OnCalmClicked);
            Image ci = calm.GetComponent<Image>();
            if (ci != null) ci.color = new Color(1f, 0.78f, 0.72f, 1f);

            shPanel = new GameObject("SH_Panel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(shPanel, window.transform, P, SH_TOP + SH_HDR + 4f, cw, 60f);
            Image pi = shPanel.GetComponent<Image>();
            pi.color = new Color(1f, 1f, 1f, 0.07f);
            pi.raycastTarget = false;

            shSteps = MakeLabel(window.transform, "SH_Steps", string.Join("\n", START_STEPS),
                P + 8f, SH_TOP + SH_HDR + 8f, cw - 16f, 60f, 12, TextAnchor.UpperLeft, FontStyle.Normal);
            shSteps.horizontalOverflow = HorizontalWrapMode.Wrap;
            shSteps.color = new Color(0.86f, 0.9f, 1f, 1f);

            shWarn = MakeLabel(window.transform, "SH_Warn", "", P, SH_TOP + 40f, cw, 30f, 12, TextAnchor.MiddleLeft, FontStyle.Bold);
            shWarn.horizontalOverflow = HorizontalWrapMode.Wrap;
            shWarn.color = new Color(1f, 0.66f, 0.42f, 1f);

            shWarnBtn = MakeButton(window.transform, "SH_WarnBtn", "", W - P - 96f, SH_TOP + 40f, 96f, 24f, OnWarnClicked);
            shWarnBtnText = shWarnBtn.GetComponentInChildren<Text>(true);

            shBlockH = 0f;
            RelayoutTop();
        }

        void OnStartHereClicked()
        {
            shCollapsed = !shCollapsed;
            WriteStartHereCollapsed(shCollapsed);
            Debug.Log("[Jiggle] start-here guide " + (shCollapsed ? "hidden" : "shown"));
            RelayoutTop();
        }

        // Places everything in the strip and moves the rest of the window up or down to match.
        void RelayoutTop()
        {
            if (window == null || shToggleBtn == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            float P = 12f, W = wrt.rect.width, cw = W - 2f * P;

            if (shToggleText != null) shToggleText.text = shCollapsed ? "Start here: show" : "Start here: hide";

            float y = SH_TOP + SH_HDR + 4f;
            bool steps = !shCollapsed;
            shPanel.SetActive(steps);
            shSteps.gameObject.SetActive(steps);
            if (steps)
            {
                float h = Mathf.Ceil(TextHeight(shSteps, cw - 16f, 4 * 16f)) + 4f;
                SetBox(shPanel, P, y, cw, h + 8f);
                SetBox(shSteps.gameObject, P + 8f, y + 4f, cw - 16f, h);
                y += h + 12f;
            }

            bool warn = !string.IsNullOrEmpty(warnText);
            shWarn.gameObject.SetActive(warn);
            shWarnBtn.gameObject.SetActive(warn && warnAct != null);
            if (warn)
            {
                float ww = warnAct != null ? cw - 102f : cw;
                shWarn.text = warnText;
                float h = Mathf.Max(26f, Mathf.Ceil(TextHeight(shWarn, ww, 30f)) + 4f);
                SetBox(shWarn.gameObject, P, y, ww, h);
                SetBox(shWarnBtn.gameObject, W - P - 96f, y + (h - 24f) * 0.5f, 96f, 24f);
                y += h + 4f;
            }

            float newH = y - SH_TOP;
            float delta = newH - shBlockH;
            if (Mathf.Abs(delta) > 0.5f)
            {
                MoveBelow(wrt, SH_TOP + shBlockH - 0.5f, delta);
                wrt.sizeDelta = new Vector2(wrt.sizeDelta.x, wrt.sizeDelta.y + delta);
                // The window is centred, so keep its top where it was.
                wrt.anchoredPosition = new Vector2(wrt.anchoredPosition.x, wrt.anchoredPosition.y - delta * 0.5f);
                Transform pk = window.transform.Find("Grp_Picker");
                if (pk != null)
                {
                    RectTransform prt = pk as RectTransform;
                    if (prt != null) prt.sizeDelta = new Vector2(prt.sizeDelta.x, prt.sizeDelta.y + delta);
                    RectTransform sc = pk.Find("Grp_Scroll") as RectTransform;
                    if (sc != null) sc.sizeDelta = new Vector2(sc.sizeDelta.x, sc.sizeDelta.y + delta);
                }
                shBlockH = newH;
            }
        }

        static void SetBox(GameObject go, float x, float y, float w, float h)
        {
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = new Vector2(x, -y);
        }

        // Height of the text at the given width (a rough guess if Unity cannot measure it yet).
        static float TextHeight(Text t, float width, float guess)
        {
            RectTransform rt = t.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, rt.sizeDelta.y);
            float h = 0f;
            try { h = t.preferredHeight; } catch { h = 0f; }
            return h > 1f ? h : guess;
        }

        // Moves every top-left anchored control of the window whose top edge is at or below
        // fromTop (measured down from the window's top) by delta.
        void MoveBelow(RectTransform wrt, float fromTop, float delta)
        {
            for (int i = 0; i < window.transform.childCount; i++)
            {
                RectTransform rt = window.transform.GetChild(i) as RectTransform;
                if (rt == null || rt.name.StartsWith("SH_")) continue;
                if (rt.anchorMin != new Vector2(0f, 1f) || rt.anchorMax != new Vector2(0f, 1f)) continue;
                float top = -(rt.anchoredPosition.y + (1f - rt.pivot.y) * rt.sizeDelta.y);
                if (top < fromTop) continue;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, rt.anchoredPosition.y - delta);
            }
        }

        // ----- remembering that the guide was folded -----

        static string UiFilePath() { return Path.Combine(Application.persistentDataPath, UI_FILE); }

        bool ReadStartHereCollapsed()
        {
            try
            {
                string f = UiFilePath();
                if (!File.Exists(f)) return false;
                Dictionary<string, bool> d = JsonConvert.DeserializeObject<Dictionary<string, bool>>(File.ReadAllText(f));
                bool v;
                return d != null && d.TryGetValue("startHereCollapsed", out v) && v;
            }
            catch { return false; }
        }

        void WriteStartHereCollapsed(bool collapsed)
        {
            try
            {
                Dictionary<string, bool> d = new Dictionary<string, bool>();
                d["startHereCollapsed"] = collapsed;
                File.WriteAllText(UiFilePath(), JsonConvert.SerializeObject(d, Formatting.Indented));
            }
            catch (Exception e) { Debug.LogWarning("[Jiggle] could not remember the guide state: " + e.Message); }
        }

        // ----- Calm down -----

        // Every jiggle bone goes back to its rest pose and size and forgets its speed, right now.
        void OnCalmClicked()
        {
            int n = 0;
            for (int i = 0; i < bones.Count; i++)
            {
                bones[i].Restore();
                n++;
            }
            Debug.Log("[Jiggle] calm down: reset " + n + " bone(s) to rest");
            SetStatus("calm down: " + n + " bone(s) back at rest (press again any time)");
        }

        // ----- the warning line -----

        void RefreshTopWarn()
        {
            string text = "";
            string btn = "";
            Action act = null;
            bool quiet = false;

            if (bodyWarn.Count > 0)
            {
                text = (bodyWarn.Count == 1 ? "'" + bodyWarn[0] + "' is a body bone" : bodyWarn.Count + " of your bones are body bones (" + NameList(bodyWarn) + ")")
                    + ". It can shake your whole model. Remove it, or press Calm down if it already went wild.";
                btn = bodyWarn.Count == 1 ? "Remove it" : "Remove them";
                act = RemoveBodyWarned;
            }
            else if (starterMissing.Count > 0)
            {
                text = (starterMissing.Count == 1 ? "This example bone came" : "These " + starterMissing.Count + " example bones came")
                    + " with the installer and do nothing on your model (" + NameList(starterMissing) + ").";
                btn = "Remove them";
                act = RemoveStarterMissing;
            }
            else if (missingBones.Count > 0)
            {
                text = missingBones.Count + (missingBones.Count == 1 ? " jiggle bone is" : " jiggle bones are")
                    + " for bones this model does not have (maybe another model). They are skipped.";
                quiet = true;
            }

            warnText = text;
            warnAct = act;
            if (shWarn != null) shWarn.color = quiet ? new Color(0.72f, 0.74f, 0.8f, 1f) : new Color(1f, 0.66f, 0.42f, 1f);
            if (shWarnBtnText != null) shWarnBtnText.text = btn;
            RelayoutTop();
        }

        // The two sample bones older installs copied into jigglephysics.json.
        static bool IsStarterBone(JiggleBoneConfig b)
        {
            return b != null && ((b.name == "left" && b.bone == "Bust_L") || (b.name == "right" && b.bone == "Bust_R"));
        }

        static string NameList(List<string> names)
        {
            string s = names[0];
            for (int i = 1; i < names.Count && i < 3; i++) s += ", " + names[i];
            if (names.Count > 3) s += " and " + (names.Count - 3) + " more";
            return s;
        }

        void OnWarnClicked() { if (warnAct != null) warnAct(); }

        void RemoveBodyWarned() { RemoveBonesNamed(new List<string>(bodyWarn), "body bone(s)"); }
        void RemoveStarterMissing() { RemoveBonesNamed(new List<string>(starterMissing), "example bone(s) from the installer"); }

        void RemoveBonesNamed(List<string> names, string what)
        {
            if (config == null || config.bones == null || names.Count == 0) return;
            int n = 0;
            for (int i = config.bones.Count - 1; i >= 0; i--)
            {
                JiggleBoneConfig b = config.bones[i];
                if (b != null && names.Contains(b.name)) { config.bones.RemoveAt(i); n++; }
            }
            foreach (string nm in names)
                if (BoneByName(nm) == null) ForgetInGroups(nm);
            RebuildPickerRows();
            RebindAll();
            RefreshBoneList();
            Debug.Log("[Jiggle] removed " + n + " " + what + ": " + NameList(names));
            SetStatus("removed " + n + " " + what + ". Save to keep this change");
        }

        // ----- body bones in the bone browser -----

        string BodyRefusal(string boneName, string humanName, bool holdsOnly)
        {
            if (holdsOnly)
                return "Not added: " + boneName + " has your model's " + humanName + " (a body bone) inside it. Making it jiggle would shake the whole body. Tick the box below only if you really mean it.";
            return "Not added: " + boneName + " is your model's " + humanName + " (a body bone). Making it jiggle shakes the whole body. Tick the box below only if you really mean it.";
        }

        // Room under the browser's status line for a 3 line warning and the "allow" box.
        void SetupBodyPickUI(RectTransform brt)
        {
            if (brt == null || boneWindow == null || limitToggle == null) return;

            if (boneStatus != null)
            {
                boneStatus.horizontalOverflow = HorizontalWrapMode.Wrap;
                boneStatus.verticalOverflow = VerticalWrapMode.Overflow;
                boneStatus.alignment = TextAnchor.UpperLeft;
                if (boneStatus.fontSize > 11) boneStatus.fontSize = 11;
                RectTransform srt = boneStatus.GetComponent<RectTransform>();
                srt.sizeDelta = new Vector2(srt.sizeDelta.x, 44f);
            }

            GameObject tg = (GameObject)Instantiate(limitToggle.gameObject);
            tg.name = "Body_Allow";
            PlaceAt(tg, boneWindow.transform, 12f, 82f, 336f, 22f);
            Toggle t = tg.GetComponent<Toggle>();
            t.onValueChanged = new Toggle.ToggleEvent();
            t.group = null;
            t.isOn = false;
            Text lt = tg.GetComponentInChildren<Text>(true);
            if (lt != null) { lt.text = "Allow body bones (can shake the whole model)"; lt.horizontalOverflow = HorizontalWrapMode.Overflow; }
            t.onValueChanged.AddListener(delegate(bool on) { allowBodyPick = on; });
            tg.SetActive(true);

            // The list starts under the box.
            RectTransform scroll = FindIn<RectTransform>(boneWindow, "BoneScrollView");
            if (scroll != null)
            {
                float l, top, r, b;
                BoxInPanel(brt, scroll, out l, out top, out r, out b);
                float d = 108f - top;
                if (d > 0f) scroll.offsetMax = new Vector2(scroll.offsetMax.x, scroll.offsetMax.y - d);
            }
        }
    }
}
