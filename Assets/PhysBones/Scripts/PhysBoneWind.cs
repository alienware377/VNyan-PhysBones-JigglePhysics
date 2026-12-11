using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PhysBones
{
    // Gentle wind: one soft breeze for every chain, set up in its own section of the tuning
    // window (built at runtime, so the .vnobj bundle did not need a rebuild). The push is a
    // small acceleration added to every chain's tip inside the normal solver step
    // (PhysBoneChain.Substep). It turns with the avatar, fades in and out, and its gusts come
    // from smooth noise. Wind is off in every config that does not ask for it.
    public partial class PhysBonePlugin
    {
        // Wind strength 1.0 is this many metres per second squared (gravity at 1.0 is 9.8).
        // Strength 0.3 sways ordinary hair by a few degrees, which is what "gentle" means here.
        const float WIND_ACCEL = 25f;
        // Seconds to fade fully in or out when the wind is switched.
        const float WIND_FADE = 1.5f;

        static readonly WindSettings WIND_DEFAULTS = new WindSettings();

        float windBlend;       // 0 = no wind, 1 = full wind
        float windTime;        // runs only while wind is blowing, so gusts continue smoothly
        bool windWasOn;
        bool windErrorLogged;

        bool windUiReady;
        bool windOpen;          // the section starts folded, like the other sections in these windows
        float windBodyH;
        Button windHeaderBtn;
        Text windHeaderText;
        readonly List<GameObject> windBody = new List<GameObject>();
        Toggle windOnToggle, windIgnoreToggle;
        Slider windStrengthSlider, windDirectionSlider, windGustSlider;
        Text windStrengthVal, windDirectionVal, windGustVal, windIgnoreLabel;

        // What the file says, or the defaults when it says nothing. Never changes the config.
        WindSettings WindRead()
        {
            if (config != null && config.settings != null && config.settings.wind != null) return config.settings.wind;
            return WIND_DEFAULTS;
        }

        // The settings object to change; made on first use so a config nobody touched stays as it was.
        WindSettings WindEdit()
        {
            if (config.settings.wind == null) config.settings.wind = new WindSettings();
            return config.settings.wind;
        }

        // ----- the push, once per frame (called from LateUpdate inside try/catch) -----

        // World-space acceleration for this frame. Zero when the wind is off.
        Vector3 UpdateWind(float dt)
        {
            WindSettings w = config.settings.wind;
            bool want = w != null && w.enabled && w.strength > 0f;
            windBlend = Mathf.MoveTowards(windBlend, want ? 1f : 0f, dt / WIND_FADE);

            if (want != windWasOn)
            {
                windWasOn = want;
                int pushed = 0, ignoring = 0;
                for (int i = 0; i < chains.Count; i++)
                    if (chains[i].IgnoresWind) ignoring++; else pushed++;
                if (want)
                    Debug.Log("[PhysBones] wind ON: strength " + w.strength.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                        + ", from " + Mathf.RoundToInt(w.direction) + " deg, gusts "
                        + w.gustiness.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                        + "; pushing " + pushed + " chain(s), " + ignoring + " ignore it");
                else
                    Debug.Log("[PhysBones] wind OFF");
            }

            if (windBlend <= 0f || boundAvatar == null) return Vector3.zero;

            windTime += dt;
            float strength = Mathf.Clamp01(w.strength);
            float gust = Mathf.Clamp01(w.gustiness);

            // Three smooth noise lines: a slow swell, a quicker flutter, and a very slow turn of
            // the direction. Perlin noise is smooth, so nothing ever jumps from one frame to the next.
            float swell = Noise(windTime * 0.35f, 7.3f);
            float flutter = Noise(windTime * 1.1f, 31.7f);
            float turn = Noise(windTime * 0.2f, 53.1f);

            float mult = Mathf.Clamp(1f + gust * (0.8f * swell + 0.2f * flutter), 0f, 2f);
            float angle = (w.direction + gust * 25f * turn) * Mathf.Deg2Rad;

            // direction 0 = wind comes from the front of the avatar, so it pushes toward the back.
            Vector3 local = new Vector3(-Mathf.Sin(angle), 0f, -Mathf.Cos(angle));
            Vector3 world = boundAvatar.transform.TransformDirection(local);
            Vector3 push = world * (strength * mult * WIND_ACCEL * windBlend);
            return BoneUtil.IsFinite(push) ? push : Vector3.zero;
        }

        // Smooth noise between -1 and 1.
        static float Noise(float x, float seed)
        {
            return Mathf.Clamp((Mathf.PerlinNoise(x, seed) - 0.5f) * 2.4f, -1f, 1f);
        }

        // ----- the section in the window -----

        void SetupWindUI()
        {
            if (window == null) return;
            RectTransform wrt = window.GetComponent<RectTransform>();
            Slider tmplSlider;
            Toggle tmplToggle = FindControl<Toggle>("Toggle_Limit");
            if (wrt == null || tmplToggle == null || !sliders.TryGetValue("pull", out tmplSlider) || tmplSlider == null)
            {
                Debug.LogWarning("[PhysBones] wind section skipped: the window has no slider or tick box to copy");
                return;
            }

            float W = wrt.rect.width, P = 12f, cw = W - 2f * P;
            float y = wrt.rect.height - 4f;
            Transform root = window.transform;

            GameObject line = new GameObject("Wind_Divider", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            PlaceAt(line, root, P, y, cw, 1f);
            line.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.18f);
            line.GetComponent<Image>().raycastTarget = false;
            y += 6f;
            y += 6f;
            windHeaderBtn = MakeButton(root, "Wind_Header", "", P, y, cw, 26f, OnWindFoldClicked);
            windHeaderText = windHeaderBtn.GetComponentInChildren<Text>(true);
            y += 32f;
            float headerBottom = y;
            int firstBody = root.childCount;
            Text hint = MakeLabel(root, "Wind_Hint",
                "A soft breeze that moves hair, skirts and tails a little. Turn it on and watch your model. It is off until you tick it.",
                P, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            hint.horizontalOverflow = HorizontalWrapMode.Wrap;
            y += 34f;

            windOnToggle = CloneToggle(tmplToggle, root, "Wind_On", "Wind on", P, y, cw);
            windOnToggle.onValueChanged.AddListener(OnWindOnToggled);
            y += 28f;

            windStrengthSlider = MakeWindSlider(tmplSlider, root, "Wind_Strength", "Strength", P, y, cw, 0f, 1f, false,
                OnWindStrengthChanged, out windStrengthVal);
            y += 32f;
            windDirectionSlider = MakeWindSlider(tmplSlider, root, "Wind_Direction", "Direction", P, y, cw, 0f, 360f, true,
                OnWindDirectionChanged, out windDirectionVal);
            y += 32f;
            windGustSlider = MakeWindSlider(tmplSlider, root, "Wind_Gust", "Gustiness", P, y, cw, 0f, 1f, false,
                OnWindGustChanged, out windGustVal);
            y += 32f;

            Text dirHint = MakeLabel(root, "Wind_DirHint",
                "Direction: 0 = from the front, 90 = from the model's right, 180 = from behind, 270 = from its left. It turns with the model.",
                P, y, cw, 30f, 11, TextAnchor.UpperLeft, FontStyle.Italic);
            dirHint.horizontalOverflow = HorizontalWrapMode.Wrap;
            y += 34f;

            windIgnoreToggle = CloneToggle(tmplToggle, root, "Wind_Ignore", "Ignore wind", P, y, cw);
            windIgnoreLabel = windIgnoreToggle.GetComponentInChildren<Text>(true);
            windIgnoreToggle.onValueChanged.AddListener(OnWindIgnoreToggled);
            y += 28f;

            // Only the header counts toward the window's height while the section is folded.
            windBodyH = y - headerBottom;
            for (int i = firstBody; i < root.childCount; i++) windBody.Add(root.GetChild(i).gameObject);
            for (int i = 0; i < windBody.Count; i++) windBody[i].SetActive(false);
            windOpen = false;
            wrt.sizeDelta = new Vector2(wrt.sizeDelta.x, wrt.sizeDelta.y + (headerBottom + P - wrt.rect.height));
            windUiReady = true;
            RefreshWindUI();
        }

        void OnWindFoldClicked()
        {
            SetWindOpen(!windOpen);
        }

        // Opens or folds the section and moves everything under it, and the window's bottom edge, to match.
        void SetWindOpen(bool open)
        {
            if (!windUiReady || open == windOpen) return;
            windOpen = open;
            float delta = open ? windBodyH : -windBodyH;
            for (int i = 0; i < windBody.Count; i++) if (windBody[i] != null) windBody[i].SetActive(open);
            RectTransform wrt = window.GetComponent<RectTransform>();
            // Everything below the header moves, except the section's own rows.
            float headerTop = -windHeaderBtn.GetComponent<RectTransform>().anchoredPosition.y;
            MoveBelow(wrt, headerTop + 28f, delta, "Wind_");
            GrowWindow(delta);
            UpdateWindHeader();
        }

        void UpdateWindHeader()
        {
            if (windHeaderText == null) return;
            WindSettings w = WindRead();
            windHeaderText.text = (windOpen ? "[-] " : "[+] ") + "Gentle wind: " + (w.enabled ? "on" : "off");
        }

        // A copy of the window's own tick box with its own label and no inherited clicks.
        Toggle CloneToggle(Toggle tmpl, Transform root, string name, string label, float x, float y, float w)
        {
            GameObject tg = (GameObject)Instantiate(tmpl.gameObject);
            tg.name = name;
            PlaceAt(tg, root, x, y, w, 24f);
            Toggle t = tg.GetComponent<Toggle>();
            t.onValueChanged = new Toggle.ToggleEvent();
            t.group = null;
            t.isOn = false;
            Text lt = tg.GetComponentInChildren<Text>(true);
            if (lt != null) { lt.text = label; lt.horizontalOverflow = HorizontalWrapMode.Overflow; }
            tg.SetActive(true);
            return t;
        }

        // Label, slider (a copy of the window's own) and a number, the same row the other sliders use.
        Slider MakeWindSlider(Slider tmpl, Transform root, string name, string label, float x, float y, float cw,
            float min, float max, bool whole, UnityEngine.Events.UnityAction<float> onChange, out Text value)
        {
            MakeLabel(root, name + "_Lbl", label, x, y, 100f, 28f, 12, TextAnchor.MiddleLeft, FontStyle.Normal);
            GameObject go = (GameObject)Instantiate(tmpl.gameObject);
            go.name = name;
            PlaceAt(go, root, x + 104f, y + 6f, cw - 104f - 60f, 18f);
            Slider s = go.GetComponent<Slider>();
            s.onValueChanged = new Slider.SliderEvent();
            s.minValue = min;
            s.maxValue = max;
            s.wholeNumbers = whole;
            s.value = min;
            s.onValueChanged.AddListener(onChange);
            go.SetActive(true);
            value = MakeLabel(root, name + "_Val", "", x + cw - 56f, y, 56f, 28f, 12, TextAnchor.MiddleRight, FontStyle.Normal);
            return s;
        }

        // Puts the saved wind settings on the controls without triggering their clicks.
        void RefreshWindUI()
        {
            if (!windUiReady || config == null) return;
            WindSettings w = WindRead();
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            windOnToggle.isOn = w.enabled;
            windStrengthSlider.value = Mathf.Clamp(w.strength, 0f, 1f);
            windDirectionSlider.value = Mathf.Clamp(w.direction, 0f, 360f);
            windGustSlider.value = Mathf.Clamp(w.gustiness, 0f, 1f);
            suppressCallbacks = was;
            windStrengthVal.text = windStrengthSlider.value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            windDirectionVal.text = Mathf.RoundToInt(windDirectionSlider.value) + " deg";
            windGustVal.text = windGustSlider.value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            RefreshIgnoreWindToggle();
            UpdateWindHeader();
        }

        // The "Ignore wind" box follows the chain (or group) shown at the top.
        void RefreshIgnoreWindToggle()
        {
            if (!windUiReady || windIgnoreToggle == null) return;
            bool was = suppressCallbacks;
            suppressCallbacks = true;
            windIgnoreToggle.isOn = selectedChain != null && selectedChain.ignoreWind;
            windIgnoreToggle.interactable = selectedChain != null;
            suppressCallbacks = was;
            if (windIgnoreLabel != null)
            {
                string who = editGroup != null ? "this group" : (selectedChain != null ? "'" + ShortName(selectedChain.name, 26) + "'" : "the shown chain");
                windIgnoreLabel.text = "Ignore wind for " + who + " (ears, for example)";
            }
        }

        static string ShortName(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "...";
        }

        void OnWindOnToggled(bool on)
        {
            if (suppressCallbacks || config == null) return;
            WindSettings w = WindEdit();
            w.enabled = on;
            if (on && w.strength < 0.01f)
            {
                w.strength = 0.3f;
                RefreshWindUI();
            }
            UpdateWindHeader();
            SetStatus(on ? "wind is on. Save to keep it" : "wind is off. Save to keep it");
        }

        void OnWindStrengthChanged(float v)
        {
            if (suppressCallbacks || config == null) return;
            WindEdit().strength = v;
            if (windStrengthVal != null) windStrengthVal.text = v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        void OnWindDirectionChanged(float v)
        {
            if (suppressCallbacks || config == null) return;
            WindEdit().direction = v;
            if (windDirectionVal != null) windDirectionVal.text = Mathf.RoundToInt(v) + " deg";
        }

        void OnWindGustChanged(float v)
        {
            if (suppressCallbacks || config == null) return;
            WindEdit().gustiness = v;
            if (windGustVal != null) windGustVal.text = v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }

        void OnWindIgnoreToggled(bool on)
        {
            if (suppressCallbacks || selectedChain == null) return;
            selectedChain.ignoreWind = on;
            foreach (ChainConfig peer in EditPeers()) peer.ignoreWind = on;
            SetStatus((on ? "wind skips " : "wind pushes ") + (editGroup != null ? "this group" : "'" + selectedChain.name + "'") + ". Save to keep it");
        }
    }
}
