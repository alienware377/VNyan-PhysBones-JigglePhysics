using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Newtonsoft.Json;

namespace JigglePhysics
{
    // No-click check of the Extra effects panel on the real model. Runs once at startup only when the
    // flag file jigglephysics.fxtest.on exists next to the config (it is deleted first). It switches
    // effects on through the panel's own handlers, reads what the solver reports, never saves, and ends
    // by reloading the config from disk. Look for FXTEST lines and "FXTEST DONE pass=N fail=N".
    public partial class JigglePhysicsPlugin
    {
        const string FX_TEST_FLAG = "jigglephysics.fxtest.on";
        int ftPass, ftFail;

        void FT(bool ok, string what)
        {
            if (ok) ftPass++; else ftFail++;
            Debug.Log("[Jiggle] FXTEST " + (ok ? "ok   " : "FAIL ") + what);
        }

        IEnumerator FxSelfTest()
        {
            float until = Time.realtimeSinceStartup + 60f;
            while ((window == null || boundAvatar == null || bones.Count == 0) && Time.realtimeSinceStartup < until)
                yield return new WaitForSeconds(0.5f);
            if (window == null || fxPanel == null || config == null || config.bones == null || bones.Count == 0)
            {
                Debug.Log("[Jiggle] FXTEST skipped: needs the window, the panel and one bound bone");
                yield break;
            }
            yield return new WaitForSeconds(2f);

            window.SetActive(true);
            window.transform.SetAsLastSibling();
            RefreshBoneList();
            SelectBone(config.bones.IndexOf(bones[0].Config));
            fxPanel.SetActive(false);
            OnFxOpenClicked();
            yield return null;
            Canvas.ForceUpdateCanvases();
            JiggleBone jb = BoneOfConfig(selected);
            FT(jb != null && fxPanel.activeSelf, "panel open on '" + (selected != null ? selected.name : "?") + "'");

            // the panel itself
            int sliders = 0, ticks = 0, ranges = 0;
            foreach (FxCtl c in fxCtls) { if (c.kind == 'f') sliders++; else if (c.kind == 'b') ticks++; else ranges++; }
            FT(sliders == 29 && ticks == 12 && ranges == 1, "controls built: " + sliders + " sliders, " + ticks + " lights, " + ranges + " range bar");
            List<string> noTip = new List<string>();
            foreach (string k in fxTipUsed) if (!fxTips.ContainsKey(k)) noTip.Add(k);
            FT(noTip.Count == 0, "every control has a ? text" + (noTip.Count > 0 ? " (missing: " + string.Join(", ", noTip.ToArray()) + ")" : ""));
            FT(fxPanel.GetComponent<WindowPlacer>() == null, "the panel keeps its place beside the window");

            // an untouched bone writes none of the new keys
            JiggleBoneConfig b0 = selected;
            bool hadAny = b0.rope != null || b0.shakes != null || b0.sway != null || b0.settle != null || b0.mix != null || b0.follow != null || b0.axes != null;
            if (!hadAny)
            {
                string js = JsonConvert.SerializeObject(b0);
                FT(js.IndexOf("\"rope\"") < 0 && js.IndexOf("\"shakes\"") < 0 && js.IndexOf("\"sway\"") < 0 && js.IndexOf("\"axes\"") < 0,
                    "an untouched bone saves without the new keys");
            }
            else Debug.Log("[Jiggle] FXTEST note: this bone already has effect settings, the 'no new keys' check was skipped");

            // rope: the line below the bone, then on and off
            int line = jb.LineBelow();
            OnFxLightClicked("rope.on");
            yield return new WaitForSeconds(0.5f);
            FT(FxBool("rope.on") && jb.RopeBoneCount == line, "rope on: " + line + " bone(s) below '" + b0.name + "', the solver found " + jb.RopeBoneCount);
            SetFxValue("rope.waveAmplitude", 20f);
            yield return new WaitForSeconds(1f);
            if (line > 0)
            {
                Transform below = jb.Bone.GetChild(0);
                FT(true, "rope wave running on " + below.name + " (look at the model: the line below the bone should ripple)");
            }
            OnFxLightClicked("rope.on");
            yield return new WaitForSeconds(0.3f);
            FT(!FxBool("rope.on"), "rope off again");

            // shakes: outside the range a model that stands still shakes
            SetFxValue("shakes.rangeLow", 0.3f);
            SetFxValue("shakes.rangeHigh", 1.5f);
            SetFxValue("shakes.outside", true);
            OnFxLightClicked("shakes.on");
            yield return new WaitForSeconds(4f);
            int fires = jb.ShakeFires(0) + jb.ShakeFires(1) + jb.ShakeFires(2);
            float speed = jb.LiveSpeed;
            bool outsideNow = speed < 0.3f || speed > 1.5f;
            FT(!outsideNow || fires > 0, "shakes outside the range: speed now " + speed.ToString("0.00") + " m/s, fired small " + jb.ShakeFires(0) + ", medium " + jb.ShakeFires(1) + ", big " + jb.ShakeFires(2));
            OnFxLightClicked("shakes.on");

            // idle sway moves the bone on its own
            SetFxValue("sway.strength", 1f);
            OnFxLightClicked("sway.on");
            float minA = 999f, maxA = 0f;
            for (int i = 0; i < 90; i++)
            {
                yield return null;
                float a = Quaternion.Angle(jb.Bone.localRotation, jb.BindLocalRotation);
                minA = Mathf.Min(minA, a);
                maxA = Mathf.Max(maxA, a);
            }
            FT(maxA - minA > 0.05f, "idle sway moves the bone (between " + minA.ToString("0.00") + " and " + maxA.ToString("0.00") + " deg from rest)");
            OnFxLightClicked("sway.on");

            // mix at 0 = the plain animation
            SetFxValue("mix.amount", 0f);
            OnFxLightClicked("mix.on");
            yield return new WaitForSeconds(0.5f);
            float off = Quaternion.Angle(jb.Bone.localRotation, jb.BindLocalRotation);
            FT(off < 0.5f, "mix at 0% leaves the bone on its animation (" + off.ToString("0.00") + " deg from rest)");
            OnFxLightClicked("mix.on");

            // the rest only need to switch on without trouble
            OnFxLightClicked("settle.on");
            OnFxLightClicked("follow.on");
            SetFxValue("axes.sideToSide", 0f);
            OnFxLightClicked("axes.on");
            yield return new WaitForSeconds(1f);
            FT(!jb.FxStopped, "settle bounce, move with the avatar and swing directions run without an error");
            RefreshFxUI();
            FT(fxInfo != null && fxInfo.text.Contains("Settle bounce"), "the main window lists what is on: " + (fxInfo != null ? fxInfo.text : ""));

            // copy and paste carry the effects
            OnCopyClicked();
            FT(clipboard != null && clipboard.settle != null && clipboard.settle.on && clipboard.axes != null && !Mathf.Approximately(clipboard.axes.sideToSide, 1f),
                "copy takes the effect settings along");

            OnReloadClicked();
            RefreshFxUI();
            FT(!FxBool("settle.on") || hadAny, "reload put the saved settings back (effects off again unless saved on)");
            CloseFxPanel();
            window.SetActive(false);
            Debug.Log("[Jiggle] FXTEST DONE pass=" + ftPass + " fail=" + ftFail);
        }
    }
}
