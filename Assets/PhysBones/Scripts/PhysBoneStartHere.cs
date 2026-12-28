using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace PhysBones
{
    // The strip at the top of the tuning window: a short "Start here" guide that can be folded
    // away (and stays folded), the "Calm down" button, and one warning line for things that
    // need attention (body bones, bones the model does not have). Also the body-bone check for
    // the bone browser. Built at runtime, so the .vnobj bundle did not need a rebuild.
    public partial class PhysBonePlugin
    {
                const float SH_TOP = 58f;     // under the status line
        const float SH_HDR = 26f;

        static readonly string[] START_STEPS =
        {
            "1. Press Find chains for me, or press Bones and click where a hair, skirt or tail starts.",
            "2. Move the sliders. You see the change on your model.",
            "3. Press Save so VNyan remembers it next time.",
            "4. Model has its own hair physics too? Tick the Turn off box below."
        };

        Button shToggleBtn, shWarnBtn;
        Text shToggleText, shSteps, shWarn, shWarnBtnText;
        GameObject shPanel;
        bool shCollapsed;
        float shBlockH;
        string warnText = "";
        Action warnAct;

        // Chains of this config that start on (or above) a body bone and were not added on purpose,
        // and chains whose bone the model does not have. Filled by RebindAll.
        readonly List<string> bodyWarn = new List<string>();
        readonly List<string> missingChains = new List<string>();
        // The installer's old example chains (named by chain, bone and first value): all of them,
        // and the ones whose bone this model does not have.
        readonly List<string> starterChains = new List<string>();
        readonly List<string> starterMissing = new List<string>();

        // Native physics on the model that moves bones under our chains while it is left running.
        int nativeOverlap;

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

            // The guide folds with its title section now ("Start here"); the old show/hide button is gone.
            shCollapsed = false;
            float P = 12f, W = wrt.rect.width, cw = W - 2f * P;

            shToggleBtn = MakeButton(window.transform, "SH_Toggle", "", P, SH_TOP, 118f, SH_HDR, OnStartHereClicked);
            shToggleText = shToggleBtn.GetComponentInChildren<Text>(true);
            shToggleBtn.gameObject.SetActive(false);

            MakeButton(window.transform, "SH_Find", "Find chains for me", P, SH_TOP, W - P - 150f - 6f - P, SH_HDR, OnFindClicked);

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
            // kept for the prefab clone; the guide folds with its section
            RelayoutTop();
        }

        // Places everything in the strip and moves the rest of the window up or down to match.
        void RelayoutTop()
        {
            if (window == null || shToggleBtn == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            if (wrt == null) return;
            float P = 12f, W = wrt.rect.width, cw = W - 2f * P;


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
            // Once the title sections exist they move everything below this strip (and the window) by
            // themselves; before that, the first call makes room by shifting the rows under it.
            if (sections != null && sections.IsBuilt) { sections.Refresh(); return; }
            float delta = newH - shBlockH;
            if (Mathf.Abs(delta) > 0.5f)
            {
                MoveBelow(wrt, SH_TOP + shBlockH - 0.5f, delta);
                PluginChrome.GrowContent(wrt, delta);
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
            MoveBelow(wrt, fromTop, delta, null);
        }

        // skipPrefix: controls whose name starts with it stay where they are.
        void MoveBelow(RectTransform wrt, float fromTop, float delta, string skipPrefix)
        {
            for (int i = 0; i < window.transform.childCount; i++)
            {
                RectTransform rt = window.transform.GetChild(i) as RectTransform;
                if (rt == null || rt.name.StartsWith("SH_")) continue;
                if (skipPrefix != null && rt.name.StartsWith(skipPrefix)) continue;
                if (rt.anchorMin != new Vector2(0f, 1f) || rt.anchorMax != new Vector2(0f, 1f)) continue;
                float top = -(rt.anchoredPosition.y + (1f - rt.pivot.y) * rt.sizeDelta.y);
                if (top < fromTop) continue;
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, rt.anchoredPosition.y - delta);
            }
        }

        // The open sections are remembered by the title sections (physbones.sections.txt).
        const string SECTIONS_FILE = "physbones.sections.txt";

        // ----- Calm down -----

        // Every chain goes back to its rest pose and forgets its speed, right now.
        void OnCalmClicked()
        {
            int n = 0;
            for (int i = 0; i < chains.Count; i++)
            {
                chains[i].Calm();
                n++;
            }
            Debug.Log("[PhysBones] calm down: reset " + n + " chain(s) to rest");
            SetStatus("calm down: " + n + " chain(s) back at rest (press again any time)");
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
                text = (bodyWarn.Count == 1 ? "Chain '" + bodyWarn[0] + "' starts on a body bone" : bodyWarn.Count + " chains start on a body bone (" + NameList(bodyWarn) + ")")
                    + ". It can freeze or shake your whole model. Remove it, or press Calm down if it already went wild.";
                btn = bodyWarn.Count == 1 ? "Remove it" : "Remove them";
                act = RemoveBodyWarned;
            }
            else if (nativeOverlap > 0)
            {
                text = "Your model has its own hair or skirt physics on the same bones as your chains, so the two fight. Turn the model's own physics off to use only these chains.";
                btn = "Turn it off";
                act = TurnOffNativePhysics;
            }
            else if (starterMissing.Count > 0)
            {
                text = (starterMissing.Count == 1 ? "This example chain came" : "These " + starterMissing.Count + " example chains came")
                    + " with the installer and do nothing on your model (" + NameList(starterMissing) + ").";
                btn = "Remove them";
                act = RemoveStarterMissing;
            }
            else if (missingChains.Count > 0)
            {
                text = missingChains.Count + (missingChains.Count == 1 ? " chain is" : " chains are")
                    + " for bones this model does not have (maybe another model). They are skipped.";
                quiet = true;
            }
            else if (starterChains.Count > 0)
            {
                text = "Chain '" + starterChains[0] + "' is an example the installer copied in, not made by you. Remove it if you do not want it.";
                quiet = true;
            }

            warnText = text;
            warnAct = act;
            if (shWarn != null) shWarn.color = quiet ? new Color(0.72f, 0.74f, 0.8f, 1f) : new Color(1f, 0.66f, 0.42f, 1f);
            if (shWarnBtnText != null) shWarnBtnText.text = btn;
            RelayoutTop();
        }

        // The three example chains older installs copied into physbones.json, matched on chain name,
        // root bone and first value, so a chain the user made or tuned is never taken for one.
        static bool IsStarterChain(ChainConfig c)
        {
            if (c == null || c.name == null || c.rootBone == null) return false;
            return (c.name == "hair_back" && c.rootBone == "Hair_Back_01" && Mathf.Approximately(c.pull, 0.18f))
                || (c.name == "tail" && c.rootBone == "Tail_01" && Mathf.Approximately(c.pull, 0.12f))
                || (c.name == "skirt" && c.rootBone == "Skirt_Root" && Mathf.Approximately(c.pull, 0.3f));
        }

        // Name shown in the picker: examples from the installer say so.
        string ChainLabel(ChainConfig c)
        {
            if (c == null) return "";
            return IsStarterChain(c) ? c.name + "  (example from install)" : c.name;
        }

        void TurnOffNativePhysics()
        {
            if (config == null || config.settings == null) return;
            // Only where the chains are: the model's physics on every other bone keeps running.
            config.settings.nativePhysicsScoped = true;
            if (scopeNativeToggle != null)
            {
                bool was = suppressCallbacks;
                suppressCallbacks = true;
                scopeNativeToggle.isOn = true;
                suppressCallbacks = was;
            }
            if (disableNativeToggle != null && !disableNativeToggle.isOn) disableNativeToggle.isOn = true;   // runs OnDisableNativeToggled
            else { config.settings.disableNativePhysics = true; RebindAll(); }
            Debug.Log("[PhysBones] model's own physics turned off on the chains' bones from the warning button");
            SetStatus("model's own physics turned off on the bones your chains use. Save to keep this change");
        }

        static string NameList(List<string> names)
        {
            string s = names[0];
            for (int i = 1; i < names.Count && i < 3; i++) s += ", " + names[i];
            if (names.Count > 3) s += " and " + (names.Count - 3) + " more";
            return s;
        }

        void OnWarnClicked() { if (warnAct != null) warnAct(); }

        void RemoveBodyWarned() { RemoveChainsNamed(new List<string>(bodyWarn), "chain(s) on a body bone"); }
        void RemoveStarterMissing() { RemoveChainsNamed(new List<string>(starterMissing), "example chain(s) from the installer"); }

        void RemoveChainsNamed(List<string> names, string what)
        {
            if (config == null || config.chains == null || names.Count == 0) return;
            int n = 0;
            for (int i = config.chains.Count - 1; i >= 0; i--)
            {
                ChainConfig c = config.chains[i];
                if (c != null && names.Contains(c.name)) { config.chains.RemoveAt(i); n++; }
            }
            foreach (string nm in names)
                if (ChainByName(nm) == null) ForgetInGroups(nm);
            RebuildPickerRows();
            RebindAll();
            RefreshChainList();
            Debug.Log("[PhysBones] removed " + n + " " + what + ": " + NameList(names));
            SetStatus("removed " + n + " " + what + ". Save to keep this change");
        }

        // ----- body bones in the bone browser -----

        string BodyRefusal(string boneName, string humanName, bool holdsOnly)
        {
            if (holdsOnly)
                return "Not added: " + boneName + " has your model's " + humanName + " (a body bone) inside it. Making it a chain would move the whole body. Tick the box below only if you really mean it.";
            return "Not added: " + boneName + " is your model's " + humanName + " (a body bone). Making it a chain moves the whole body. Tick the box below only if you really mean it.";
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
            // The main window already has its "?" chip on the box this was copied from; this one gets its own.
            Transform oldChip = tg.transform.Find("Chip");
            if (oldChip != null) DestroyImmediate(oldChip.gameObject);
            PlaceAt(tg, boneWindow.transform, 12f, 82f, 336f, 22f);
            Toggle t = tg.GetComponent<Toggle>();
            t.onValueChanged = new Toggle.ToggleEvent();
            t.group = null;
            t.isOn = false;
            Text lt = tg.GetComponentInChildren<Text>(true);
            if (lt != null) { lt.text = "Allow body bones (can freeze or shake the whole model)"; lt.horizontalOverflow = HorizontalWrapMode.Overflow; }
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
