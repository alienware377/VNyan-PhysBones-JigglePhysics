using System;
using System.Collections.Generic;
using UnityEngine;

namespace JigglePhysics
{
    // The extra effects of a jiggle bone, added on top of the normal solver (JiggleBone.cs).
    //
    // Two kinds of effect, and the split matters:
    //  - "direction extras" (shakes, idle sway, settle bounce, the rope's wave at this bone) only tilt
    //    the direction the bone is aimed at after the spring has been solved. They never feed the
    //    spring, so they cannot make it run away, and they are clamped as a whole.
    //  - "spring pushes" (the big jerk) add a short push to the simulated tip inside the normal
    //    substep, so the bone follows through like a real knock. The solver's own speed and cone
    //    limits then hold it.
    // The rope also moves the bones BELOW this one (a delayed, damped copy of this bone's swing, an
    // echo coming back from the tip and a travelling wave). Mix with animation, move with the avatar
    // and swing directions change how much of the normal result is used.
    //
    // With every effect off none of this runs: FxPre sets every flag false and returns.
    public partial class JiggleBone
    {
        const int ROPE_MAX = 10;          // bones below this one that a rope can carry
        const int RING_N = 256;           // delay line: 256 samples of 1/60 s = 4.2 s
        const float RING_DT = 1f / 60f;
        const float SPEED_MAX = 3f;       // metres per second, the right end of the range slider
        const float TILT_MAX = 0.45f;     // all direction extras together, about 26 degrees
        const float TWO_PI = 6.2831853f;

        // ----- inputs from the plugin, set every frame before Solve -----
        public Quaternion AvatarRot = Quaternion.identity;   // the model's own rotation (up, side, front)
        public float RealDt;                                 // unclamped frame time, for the speed reading
        public bool WatchSpeed;                              // the window is showing this bone: measure its speed
        public HashSet<Transform> OtherBones;                // the other jiggle bones (a rope line stops at them)

        // ----- readings for the window -----
        public float LiveSpeed { get { return fxSpeed; } }              // smoothed movement speed, m/s
        public bool LiveInRange { get { return fxInRange; } }           // effects fire at this speed
        public int RopeBoneCount { get { return ropeBuilt ? ropeCount : -1; } }
        public bool FxStopped { get { return fxBroken; } }
        public JiggleBoneConfig Config { get { return cfg; } }
        public Quaternion BindLocalRotation { get { return bindLocalRot; } }

        // How many bones lie below this one (a rope line stops at another jiggle bone). Cheap enough for the window.
        public int LineBelow()
        {
            if (t == null) return 0;
            int n = 0;
            Transform cur = t;
            for (; n < ROPE_MAX; n++)
            {
                Transform next = DeepestChild(cur);
                if (next == null || (OtherBones != null && OtherBones.Contains(next))) break;
                cur = next;
            }
            return n;
        }

        // ----- per frame flags and values (all false / zero with every effect off) -----
        float curDt = 1f / 60f;
        bool fxAny, fxExtras, fxAxis, fxJerk, fxRopeOn, fxMixOn, fxBroken, fxInRange, fxWasAny, fxPanicLogged;
        Vector3 fxTilt, fxJerkAcc;
        float fxMixAmt = 1f;
        Quaternion fxAvInv = Quaternion.identity;
        float fxAxUD = 1f, fxAxLR = 1f, fxAxFB = 1f;

        // movement measurement
        Vector3 lastPivot, fxVel, fxDelta;
        bool pivotValid;
        float fxSpeed;

        // log state (one line per change, never per frame)
        bool wasRope, wasShake, wasSway, wasSettle, wasMix, wasFollow, wasAxes;
        readonly bool[] szLogged = new bool[3];
        readonly int[] szCount = new int[3];
        public int ShakeFires(int size) { return size >= 0 && size < 3 ? szCount[size] : 0; }
        public int SettleFires { get { return settleCount; } }
        int settleCount;
        bool settleLogged;

        // shakes: small, medium, big
        uint rng = 2463534242u;
        readonly float[] szTimer = new float[3], szT = new float[3], szDur = new float[3], szAmp = new float[3], szPhase = new float[3];
        readonly bool[] szActive = new bool[3];
        readonly Vector3[] szDir = new Vector3[3];

        // idle sway and settle bounce
        float swayPhase;
        Vector3 settleX, settleV, settleDir;
        bool settleArmed;
        float settlePeak;

        // rope
        bool ropeBuilt;
        int ropeCount;
        Transform[] ropeT;
        Quaternion[] ropeBind, ropeLast;
        bool[] ropeLastValid;
        Vector3[] ring;
        int ringHead;
        float ringAcc, ropeClock, lastSwingMag;
        float rpStr, rpDd, rpDb, rpAmp, rpTen, rpTw, rpTau, rpFreq, rpLam, rpMod, rpAvgA;
        Vector3 rpFwd, rpRight;

        // ------------------------------------------------------------------ set-up and clean-up

        void FxBind()
        {
            FxClear();
            fxBroken = false;
            fxPanicLogged = false;
            ropeBuilt = false;
            ropeCount = 0;
            uint h = 2166136261u;
            string n = cfg.name ?? "";
            for (int i = 0; i < n.Length; i++) h = (h ^ n[i]) * 16777619u;
            rng = h | 1u;
            wasRope = wasShake = wasSway = wasSettle = wasMix = wasFollow = wasAxes = false;
            for (int i = 0; i < 3; i++) szLogged[i] = false;
            settleLogged = false;
        }

        // Back to nothing in flight: called by Restore (Calm down, disabling the plugin, a rebind).
        void FxRestore()
        {
            FxIdle();
            FxClear();
        }

        void FxClear()
        {
            fxAny = fxExtras = fxAxis = fxJerk = fxRopeOn = fxMixOn = false;
            fxTilt = Vector3.zero;
            fxJerkAcc = Vector3.zero;
            fxVel = Vector3.zero;
            fxDelta = Vector3.zero;
            fxSpeed = 0f;
            fxInRange = false;
            pivotValid = false;
            for (int i = 0; i < 3; i++) { szActive[i] = false; szTimer[i] = 0f; szT[i] = 0f; }
            swayPhase = 0f;
            settleX = Vector3.zero;
            settleV = Vector3.zero;
            settleArmed = false;
            settlePeak = 0f;
            if (ring != null) Array.Clear(ring, 0, ring.Length);
            ringHead = 0;
            ringAcc = 0f;
            lastSwingMag = 0f;
        }

        // An effect that was running was switched off: put the bones the rope moved back.
        void FxIdle()
        {
            RopeRelease();
        }

        void RopeRelease()
        {
            if (ropeT == null) return;
            for (int j = 0; j < ropeCount; j++)
            {
                Transform b = ropeT[j];
                if (b == null || !ropeLastValid[j]) continue;
                if (SameRot(b.localRotation, ropeLast[j])) b.localRotation = ropeBind[j];
                ropeLastValid[j] = false;
            }
        }

        static bool SameRot(Quaternion a, Quaternion b)
        {
            return Mathf.Abs(a.x - b.x) < 1e-6f && Mathf.Abs(a.y - b.y) < 1e-6f
                && Mathf.Abs(a.z - b.z) < 1e-6f && Mathf.Abs(a.w - b.w) < 1e-6f;
        }

        void FxFail(string where, Exception e)
        {
            if (!fxBroken)
                Debug.Log("[Jiggle] extra effects on '" + cfg.name + "' were stopped after an error in " + where + ": " + e.Message);
            fxBroken = true;
            fxAny = fxExtras = fxAxis = fxJerk = fxRopeOn = fxMixOn = false;
            try { RopeRelease(); } catch { }
        }

        // The numbers went bad (a silly slider mix): drop what is in flight, say so once.
        void FxPanic(string what)
        {
            if (!fxPanicLogged)
            {
                fxPanicLogged = true;
                Debug.Log("[Jiggle] an extra effect on '" + cfg.name + "' gave a bad number in " + what + " and was reset");
            }
            Runaway = true;
            fxTilt = Vector3.zero;
            fxJerkAcc = Vector3.zero;
            settleX = Vector3.zero;
            settleV = Vector3.zero;
            for (int i = 0; i < 3; i++) szActive[i] = false;
            if (ring != null) Array.Clear(ring, 0, ring.Length);
            fxExtras = false;
            fxJerk = false;
        }

        // ------------------------------------------------------------------ start of the frame

        void FxPre(float dt)
        {
            fxAny = false; fxExtras = false; fxAxis = false; fxJerk = false; fxRopeOn = false; fxMixOn = false;
            curDt = dt;
            fxTilt = Vector3.zero;
            fxJerkAcc = Vector3.zero;
            if (fxBroken) return;
            try { FxPreInner(dt); }
            catch (Exception e) { FxFail("the start of the frame", e); }
        }

        void FxPreInner(float dt)
        {
            RopeConfig rope = cfg.rope; ShakeConfig sh = cfg.shakes; SwayConfig sw = cfg.sway;
            SettleConfig se = cfg.settle; MixConfig mx = cfg.mix; FollowConfig fo = cfg.follow; AxesConfig ax = cfg.axes;
            // A body bone (allowed on purpose) is shaken only a little, and never carries a rope: the
            // bones below it are the arms, the legs or the head.
            bool rOn = rope != null && rope.on && !BodyBone, shOn = sh != null && sh.on, swOn = sw != null && sw.on;
            bool seOn = se != null && se.on, mxOn = mx != null && mx.on, foOn = fo != null && fo.on, axOn = ax != null && ax.on;

            // The words of each line are only built when a switch really changed (no garbage per frame).
            if (!rOn && wasRope) FxLogChange(ref wasRope, false, "rope", null);
            if (shOn != wasShake)
                FxLogChange(ref wasShake, shOn, "shakes and jerks", shOn ? "range " + F2(sh.rangeLow) + " to " + F2(sh.rangeHigh) + " m/s" + (sh.outside ? " (outside it)" : " (inside it)") : null);
            if (swOn != wasSway) FxLogChange(ref wasSway, swOn, "idle sway", swOn ? "gentle breathing motion" : null);
            if (seOn != wasSettle) FxLogChange(ref wasSettle, seOn, "settle bounce", seOn ? "overshoot when movement stops" : null);
            if (mxOn != wasMix)
                FxLogChange(ref wasMix, mxOn, "mix with animation", mxOn ? Mathf.RoundToInt(Mathf.Clamp01(mx.amount) * 100f) + "% of the jiggle" : null);
            if (foOn != wasFollow)
                FxLogChange(ref wasFollow, foOn, "move with the avatar", foOn ? Mathf.RoundToInt(Mathf.Clamp(fo.amount, 0f, 2f) * 100f) + "% of the model's movement" : null);
            if (axOn != wasAxes) FxLogChange(ref wasAxes, axOn, "swing directions", axOn ? AxesWords(ax) : null);

            bool any = rOn || shOn || swOn || seOn || mxOn || foOn || axOn;
            if (!any)
            {
                if (fxWasAny) { FxIdle(); FxClear(); fxWasAny = false; }
                if (WatchSpeed) FxMeasure(dt); else pivotValid = false;
                return;
            }
            if (!fxWasAny) { fxWasAny = true; pivotValid = false; }

            bool needSpeed = rOn || shOn || seOn || WatchSpeed || (swOn && sw.calmWhenMoving);
            if (needSpeed || foOn) FxMeasure(dt); else pivotValid = false;

            fxAny = true;
            fxMixOn = mxOn;
            fxMixAmt = mxOn ? Mathf.Clamp01(mx.amount) : 1f;

            // Move with the avatar: the tip is dragged along with the part of the model's own movement
            // that is not wanted. 1 = the normal amount (no change), 0 = none of it, 2 = twice as much.
            if (foOn && pivotValid)
            {
                float k = Mathf.Clamp(fo.amount, 0f, 2f);
                if (k != 1f)
                {
                    Vector3 shift = fxDelta * (1f - k);
                    float sm = shift.magnitude;
                    if (sm > 0.5f) shift *= 0.5f / sm;
                    tip += shift;
                    prevTip += shift;
                }
            }

            if (axOn)
            {
                fxAxUD = Mathf.Clamp01(ax.upDown); fxAxLR = Mathf.Clamp01(ax.sideToSide); fxAxFB = Mathf.Clamp01(ax.frontBack);
                if (fxAxUD < 1f || fxAxLR < 1f || fxAxFB < 1f)
                {
                    fxAxis = true;
                    fxAvInv = Quaternion.Inverse(AvatarRot);
                }
            }

            Vector3 restN = restTip0 - parentPos0;
            float rm = restN.magnitude;
            if (rm > 1e-6f) restN /= rm; else restN = Vector3.down;

            if (rOn)
            {
                if (!ropeBuilt) RopeBuildLine();
                if (!wasRope) FxLogChange(ref wasRope, true, "rope", ropeCount + " bone(s) below it");
                RopePrep(dt, rope);
                fxRopeOn = true;
            }
            else if (ropeBuilt && ropeCount > 0 && wasRopeApplied) { RopeRelease(); wasRopeApplied = false; }

            if (shOn) FxShakes(dt, sh, restN);
            else { fxInRange = false; for (int i = 0; i < 3; i++) szActive[i] = false; }
            if (swOn) FxSway(dt, sw);
            if (seOn) FxSettle(dt, se, restN);
            else { settleX = Vector3.zero; settleV = Vector3.zero; settleArmed = false; }

            fxExtras = rOn || shOn || swOn || seOn;
        }

        bool wasRopeApplied;

        static string F2(float v) { return v.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture); }

        void FxLogChange(ref bool was, bool now, string what, string detail)
        {
            if (was == now) return;
            was = now;
            Debug.Log("[Jiggle] " + what + (now ? " ON" : " OFF") + " for '" + cfg.name + "'" + (now && detail != null ? ": " + detail : ""));
        }

        float Rand01()
        {
            rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
            return (rng & 0xFFFFFFu) / 16777216f;
        }

        // ------------------------------------------------------------------ movement speed

        // How fast this bone's pivot moves through the world, smoothed over about 0.06 s. A jump of more
        // than 12 m/s is the model being placed somewhere else, not movement, and is ignored.
        void FxMeasure(float dt)
        {
            float fd = RealDt > 1e-5f ? RealDt : dt;
            Vector3 p = parentPos0;
            if (pivotValid && fd > 1e-5f)
            {
                Vector3 delta = p - lastPivot;
                Vector3 v = delta / fd;
                float m = v.magnitude;
                bool jump = m > 12f || float.IsNaN(m);
                if (jump) { v = Vector3.zero; m = 0f; }
                float k = 1f - Mathf.Exp(-fd / 0.06f);
                fxVel = Vector3.Lerp(fxVel, v, k);
                fxSpeed += (m - fxSpeed) * k;
                fxDelta = jump ? Vector3.zero : delta;
            }
            else
            {
                fxVel = Vector3.zero;
                fxSpeed = 0f;
                fxDelta = Vector3.zero;
            }
            lastPivot = p;
            pivotValid = true;
        }

        // ------------------------------------------------------------------ swing directions

        // What the log says when swing directions are switched on: which directions are really held back.
        static string AxesWords(AxesConfig ax)
        {
            float ud = Mathf.Clamp01(ax.upDown), lr = Mathf.Clamp01(ax.sideToSide), fb = Mathf.Clamp01(ax.frontBack);
            string s = "";
            if (ud < 0.995f) s += (s.Length > 0 ? ", " : "") + "up and down " + Mathf.RoundToInt(ud * 100f) + "%";
            if (lr < 0.995f) s += (s.Length > 0 ? ", " : "") + "side to side " + Mathf.RoundToInt(lr * 100f) + "%";
            if (fb < 0.995f) s += (s.Length > 0 ? ", " : "") + "forward and back " + Mathf.RoundToInt(fb * 100f) + "%";
            return s.Length > 0 ? "limited: " + s : "no direction is limited (all at 100%)";
        }

        Vector3 FxAxisLock(Vector3 next, Vector3 restTip)
        {
            Vector3 d = fxAvInv * (next - restTip);
            d.x *= fxAxLR;
            d.y *= fxAxUD;
            d.z *= fxAxFB;
            return restTip + AvatarRot * d;
        }

        // ------------------------------------------------------------------ shakes and jerks

        static Vector3 PerpTo(Vector3 n)
        {
            Vector3 u = Mathf.Abs(n.y) < 0.9f ? Vector3.Cross(n, Vector3.up) : Vector3.Cross(n, Vector3.right);
            float m = u.magnitude;
            return m > 1e-6f ? u / m : Vector3.right;
        }

        void FxShakes(float dt, ShakeConfig sh, Vector3 restN)
        {
            float lo = Mathf.Clamp(sh.rangeLow, 0f, SPEED_MAX);
            float hi = Mathf.Clamp(sh.rangeHigh, lo + 0.02f, SPEED_MAX + 0.02f);
            bool inside = fxSpeed >= lo && fxSpeed <= hi;
            bool was = fxInRange;
            fxInRange = sh.outside ? !inside : inside;
            if (fxInRange && !was)
            {
                // Just got in range: the first one comes after part of a gap, so a quick pass through
                // the range (speeding up or braking) does not set one off.
                for (int i = 0; i < 3; i++)
                {
                    ShakeSize zz = i == 0 ? sh.small : (i == 1 ? sh.medium : sh.big);
                    if (zz != null) szTimer[i] = Mathf.Max(szTimer[i], 0.5f / Mathf.Clamp(zz.often, 0.05f, 15f) * (0.5f + Rand01()));
                }
            }
            // Inside the range the shakes grow from half to full strength as the speed climbs to the
            // right marker. Outside it they are all the same strength.
            float drive = 1f;
            if (!sh.outside && fxInRange) drive = 0.5f + 0.5f * Mathf.Clamp01((fxSpeed - lo) / (hi - lo));

            for (int s = 0; s < 3; s++)
            {
                ShakeSize z = s == 0 ? sh.small : (s == 1 ? sh.medium : sh.big);
                if (z == null || !z.on) { szActive[s] = false; continue; }
                float often = Mathf.Clamp(z.often, 0.05f, 15f);
                float secs = Mathf.Clamp(z.seconds, 0.04f, 2f);

                if (szActive[s])
                {
                    szT[s] += dt;
                    if (szT[s] >= szDur[s]) szActive[s] = false;
                }
                if (!szActive[s] && fxInRange)
                {
                    szTimer[s] -= dt;
                    if (szTimer[s] <= 0f)
                    {
                        szActive[s] = true;
                        szT[s] = 0f;
                        szDur[s] = secs;
                        szAmp[s] = Mathf.Clamp01(z.strength) * drive;
                        szPhase[s] = Rand01() * TWO_PI;
                        Vector3 u = PerpTo(restN);
                        Vector3 w = Vector3.Cross(restN, u);
                        float a = Rand01() * TWO_PI;
                        Vector3 dir = u * Mathf.Cos(a) + w * Mathf.Sin(a);
                        if (s == 2)
                        {
                            // A jerk pulls against the way the bone is moving, when it moves.
                            Vector3 mv = fxVel - restN * Vector3.Dot(fxVel, restN);
                            float mm = mv.magnitude;
                            if (mm > 0.05f)
                            {
                                dir = (dir * 0.3f - mv * (0.7f / mm));
                                float dm = dir.magnitude;
                                dir = dm > 1e-6f ? dir / dm : u;
                            }
                        }
                        szDir[s] = dir;
                        szTimer[s] = (1f / often) * (0.6f + 0.8f * Rand01());
                        szCount[s]++;
                        if (!szLogged[s])
                        {
                            szLogged[s] = true;
                            Debug.Log("[Jiggle] " + (s == 0 ? "small shake" : (s == 1 ? "medium shake" : "big jerk"))
                                + " fired for the first time on '" + cfg.name + "' at " + F2(fxSpeed) + " m/s");
                        }
                    }
                }
                if (!szActive[s]) continue;

                float u01 = Mathf.Clamp01(szT[s] / szDur[s]);
                if (s < 2)
                {
                    // A burst of quick wobbles that dies away.
                    float freq = s == 0 ? 17f : 9f;
                    float maxRad = (s == 0 ? 4f : 10f) * Mathf.Deg2Rad;
                    float env = (1f - u01) * (1f - u01) * Mathf.Min(1f, u01 * 10f);
                    float th = szAmp[s] * maxRad * env * Mathf.Sin(TWO_PI * freq * szT[s] + szPhase[s]);
                    fxTilt += szDir[s] * th;
                }
                else
                {
                    // One yank lasting "seconds": the tip is pulled a fixed distance away in that time
                    // (a bump shaped like half a sine), and the spring brings it back.
                    float bump = Mathf.Sin(Mathf.PI * u01);
                    float rate = szAmp[s] * JERK_LEN * boneLen0 * 1.5707964f / szDur[s];
                    fxJerkAcc += szDir[s] * (rate * bump * (BodyBone ? 0.2f : 1f));
                    fxJerk = true;
                }
            }
        }

        // How far the biggest jerk pulls the tip at strength 1, as a share of the bone's length.
        const float JERK_LEN = 2.2f;

        // ------------------------------------------------------------------ idle sway

        void FxSway(float dt, SwayConfig sw)
        {
            float amp = Mathf.Clamp01(sw.strength) * 4f * Mathf.Deg2Rad;
            float f = Mathf.Lerp(0.15f, 1.2f, Mathf.Clamp01(sw.speed));
            swayPhase += dt * TWO_PI * f;
            if (swayPhase > 6283f) swayPhase -= 6283f;
            float mix = Mathf.Clamp01(sw.upDown);
            float calm = sw.calmWhenMoving ? 1f - Mathf.Clamp01(fxSpeed / 0.4f) : 1f;
            float ud = amp * Mathf.Min(1f, 2f * mix);
            float lr = amp * Mathf.Min(1f, 2f * (1f - mix));
            float a = Mathf.Sin(swayPhase) + 0.35f * Mathf.Sin(swayPhase * 2.17f + 0.8f);
            float b = Mathf.Sin(swayPhase * 0.71f + 1.9f);
            Vector3 up = AvatarRot * Vector3.up;
            Vector3 right = AvatarRot * Vector3.right;
            fxTilt += up * (ud * a * calm) + right * (lr * b * calm);
        }

        // ------------------------------------------------------------------ settle bounce

        void FxSettle(float dt, SettleConfig se, Vector3 restN)
        {
            float need = Mathf.Lerp(1.2f, 0.25f, Mathf.Clamp01(se.sensitivity));
            if (fxSpeed > need)
            {
                settleArmed = true;
                if (fxSpeed > settlePeak)
                {
                    settlePeak = fxSpeed;
                    float vm = fxVel.magnitude;
                    if (vm > 0.05f) settleDir = fxVel / vm;
                }
            }
            else if (settleArmed && fxSpeed < 0.15f)
            {
                // Movement just stopped: carry on a little in the direction it was going.
                Vector3 d = settleDir - restN * Vector3.Dot(settleDir, restN);
                float dm = d.magnitude;
                if (dm > 1e-4f)
                {
                    float kick = Mathf.Clamp01(se.strength) * Mathf.Clamp(settlePeak / 1.5f, 0.3f, 1.5f) * 6f;
                    settleV += (d / dm) * kick;
                    settleCount++;
                    if (!settleLogged)
                    {
                        settleLogged = true;
                        Debug.Log("[Jiggle] settle bounce fired for the first time on '" + cfg.name + "' after " + F2(settlePeak) + " m/s");
                    }
                }
                settleArmed = false;
                settlePeak = 0f;
            }

            float omega = TWO_PI * Mathf.Lerp(1.5f, 5f, Mathf.Clamp01(se.speed));
            float zeta = Mathf.Lerp(0.5f, 0.08f, Mathf.Clamp01(se.springiness));
            int n = Mathf.Max(1, Mathf.CeilToInt(dt * 90f));
            float h = dt / n;
            for (int i = 0; i < n; i++)
            {
                Vector3 acc = settleX * (-omega * omega) - settleV * (2f * zeta * omega);
                settleV += acc * h;
                settleX += settleV * h;
            }
            float xm = settleX.magnitude;
            if (xm > 0.4f) { settleX *= 0.4f / xm; settleV *= 0.5f; }
            if (float.IsNaN(xm)) { settleX = Vector3.zero; settleV = Vector3.zero; }
            fxTilt += settleX;
        }

        // ------------------------------------------------------------------ rope

        void RopeBuildLine()
        {
            ropeBuilt = true;
            List<Transform> line = new List<Transform>();
            Transform cur = t;
            for (int n = 0; n < ROPE_MAX; n++)
            {
                Transform next = DeepestChild(cur);
                if (next == null) break;
                if (OtherBones != null && OtherBones.Contains(next)) break;
                line.Add(next);
                cur = next;
            }
            ropeCount = line.Count;
            ropeT = line.ToArray();
            ropeBind = new Quaternion[ropeCount];
            ropeLast = new Quaternion[ropeCount];
            ropeLastValid = new bool[ropeCount];
            for (int j = 0; j < ropeCount; j++) ropeBind[j] = ropeT[j].localRotation;
            if (ring == null) ring = new Vector3[RING_N];
            Debug.Log("[Jiggle] rope line of '" + cfg.name + "': " + ropeCount + " bone(s) below it"
                + (ropeCount > 0 ? " (" + ropeT[0].name + (ropeCount > 1 ? " to " + ropeT[ropeCount - 1].name : "") + ")" : ""));
        }

        static int Depth(Transform x)
        {
            int best = 0;
            for (int i = 0; i < x.childCount; i++) best = Mathf.Max(best, 1 + Depth(x.GetChild(i)));
            return best;
        }

        static Transform DeepestChild(Transform x)
        {
            Transform best = null;
            int bd = -1;
            for (int i = 0; i < x.childCount; i++)
            {
                int d = Depth(x.GetChild(i));
                if (d > bd) { bd = d; best = x.GetChild(i); }
            }
            return best;
        }

        // The settings turned into the numbers one frame needs.
        void RopePrep(float dt, RopeConfig rc)
        {
            if (ring == null) ring = new Vector3[RING_N];
            rpStr = Mathf.Clamp(rc.strength, 0f, 2f);
            rpDd = Mathf.Clamp01(rc.dampDown);
            rpDb = Mathf.Clamp01(rc.dampBack);
            rpAmp = Mathf.Clamp(rc.waveAmplitude, 0f, 30f) * Mathf.Deg2Rad;
            rpTen = Mathf.Clamp01(rc.tension);
            rpTw = Mathf.Clamp01(rc.tipWeight);
            float v = Mathf.Lerp(2f, 14f, Mathf.Clamp01(rc.waveSpeed)) * (1f + 1.5f * rpTen);   // bones per second
            rpLam = Mathf.Lerp(1.5f, 8f, Mathf.Clamp01(rc.waveLength));
            rpTau = 1f / v;
            rpFreq = v / rpLam;
            ropeClock += dt;
            if (ropeClock > 3600f) ropeClock -= 3600f;
            float energy = Mathf.Clamp01(Mathf.Max(fxSpeed / 1f, lastSwingMag / 0.3f));
            rpMod = 0.5f + 0.5f * energy;
            if (fxMixOn) { rpStr *= fxMixAmt; rpAmp *= fxMixAmt; }
            rpFwd = AvatarRot * Vector3.forward;
            rpRight = AvatarRot * Vector3.right;
            int M = Mathf.Max(1, ropeCount);
            rpAvgA = RopeGain(M, M);   // the gain at the tip, used by the echo
        }

        // Gain of the line at bone j of m: it falls by dampDown per bone, and a heavy tip swings wider.
        float RopeGain(int j, int m)
        {
            float jf = m > 0 ? (float)j / m : 0f;
            float a = Mathf.Pow(1f - rpDd, j) * (1f + 1.5f * rpTw * jf * jf);
            return Mathf.Min(a, 3f);
        }

        Vector3 RingLookup(float delay)
        {
            float p = Mathf.Clamp(delay / RING_DT, 0f, RING_N - 3f);
            int i0 = (int)p;
            float fr = p - i0;
            int a = (ringHead - 1 - i0 + 2 * RING_N) % RING_N;
            int b = (a - 1 + RING_N) % RING_N;
            return Vector3.Lerp(ring[a], ring[b], fr);
        }

        void RingPush(Vector3 v, float dt)
        {
            ringAcc += dt;
            int guard = 0;
            while (ringAcc >= RING_DT && guard++ < 4)
            {
                ring[ringHead] = v;
                ringHead = (ringHead + 1) % RING_N;
                ringAcc -= RING_DT;
            }
            if (ringAcc > RING_DT) ringAcc = 0f;
        }

        // The rotation vector (axis times angle, radians, world space) that turns a into b.
        static Vector3 RotVec(Vector3 a, Vector3 b)
        {
            Vector3 c = Vector3.Cross(a, b);
            float s = c.magnitude;
            if (s < 1e-6f) return Vector3.zero;
            float ang = Mathf.Atan2(s, Vector3.Dot(a, b));
            return c * (ang / s);
        }

        // What the rope adds at this bone itself: the echo coming back up the line and a little of the
        // wave. Returned as a rotation vector.
        Vector3 RopeRootRv()
        {
            int M = Mathf.Max(1, ropeCount);
            Vector3 rv = Vector3.zero;
            if (ropeCount > 0)
            {
                float eg = rpStr * rpAvgA * Mathf.Pow(1f - rpDb, M + 1) * (1f - 0.35f * rpTen);
                if (eg > 1e-4f) rv += RingLookup(2f * M * rpTau * (1f + 0.5f * rpTw)) * eg;
            }
            float ph = TWO_PI * rpFreq * ropeClock;
            float wa = rpAmp * rpMod * (1f - 0.5f * rpTen) / (ropeCount + 1f);
            rv += (rpFwd * Mathf.Sin(ph) + rpRight * (0.5f * Mathf.Cos(ph))) * wa;
            return rv;
        }

        // ------------------------------------------------------------------ the tilt, applied to the aim

        // Called after the last substep: the shakes, sway, settle bounce and rope turn the aimed direction
        // a little, and the bone is aimed from that. The solver's own tip is never touched.
        void FxApplyTilt()
        {
            if (fxBroken) return;
            try { FxApplyTiltInner(); }
            catch (Exception e) { FxFail("the aim", e); }
        }

        void FxApplyTiltInner()
        {
            Vector3 rest = restTip0 - parentPos0;
            Vector3 nd = tip - parentPos0;
            float rm = rest.magnitude, nm = nd.magnitude;
            if (rm < 1e-9f || nm < 1e-9f) return;
            Vector3 restN = rest / rm;
            Vector3 d = nd / nm;

            Vector3 tl = fxTilt;
            float tm = tl.magnitude;
            float tmax = BodyBone ? 0.1f : TILT_MAX;
            if (tm > tmax) tl *= tmax / tm;
            tl -= d * Vector3.Dot(tl, d);
            Vector3 d2 = (d + tl).normalized;

            if (fxRopeOn)
            {
                Vector3 swing = RotVec(restN, d2);
                lastSwingMag = swing.magnitude;
                // The delay line holds the swing before the echo is added, so the echo cannot feed itself.
                RingPush(swing, curDt);
                Vector3 e = RopeRootRv();
                float em = e.magnitude;
                if (em > 0.45f) e *= 0.45f / em;
                Vector3 t2 = Vector3.Cross(e, d2);
                d2 = (d2 + t2).normalized;
            }

            if (!JiggleUtil.IsFinite(d2)) { FxPanic("the aim"); return; }

            // The same cone as the solver's own limit.
            bool limit = cfg.limitType == "angle";
            float capDeg = limit ? Mathf.Min(cfg.maxAngle, 150f) : 120f;
            float ang = Vector3.Angle(restN, d2);
            if (ang > capDeg && ang > 1e-4f)
                d2 = Vector3.Slerp(restN, d2, capDeg / ang).normalized;

            aimRot = Quaternion.FromToRotation(rest, d2) * restRot0;
        }

        // ------------------------------------------------------------------ end of the frame

        void FxPost(float dt)
        {
            if (fxBroken) return;
            try
            {
                if (fxMixOn && fxMixAmt < 0.9999f)
                {
                    t.rotation = Quaternion.Slerp(restRot0, t.rotation, fxMixAmt);
                    t.localScale = Vector3.Lerp(bindLocalScale, t.localScale, fxMixAmt);
                }
                if (fxRopeOn && ropeCount > 0) RopeApply();
            }
            catch (Exception e) { FxFail("the end of the frame", e); }
        }

        // Turns every bone below this one by a delayed, damped copy of this bone's swing, plus the echo
        // that bounced off the tip and the travelling wave.
        void RopeApply()
        {
            int M = ropeCount;
            float cum = 0f;
            for (int j = 1; j <= M; j++)
            {
                Transform b = ropeT[j - 1];
                if (b == null || b.parent == null) continue;
                float aj = RopeGain(j, M);
                float jf = (float)j / M;
                float delay = j * rpTau * (1f + 0.5f * rpTw * jf);
                float tight = 1f - 0.35f * rpTen;

                Vector3 rv = RingLookup(delay) * (rpStr * aj * tight);
                float eg = rpStr * rpAvgA * Mathf.Pow(1f - rpDb, M - j + 1) * tight;
                if (eg > 1e-4f) rv += RingLookup((2 * M - j) * rpTau * (1f + 0.5f * rpTw)) * eg;

                float ph = TWO_PI * (rpFreq * ropeClock - j / rpLam);
                float wa = rpAmp * aj * rpMod * (1f - 0.5f * rpTen) * ((j + 1f) / (M + 1f));
                rv += (rpFwd * Mathf.Sin(ph) + rpRight * (0.5f * Mathf.Cos(ph))) * wa;

                float ang = rv.magnitude;
                if (float.IsNaN(ang) || float.IsInfinity(ang)) { FxPanic("the rope"); RopeRelease(); return; }
                if (ang > 0.52f) { rv *= 0.52f / ang; ang = 0.52f; }
                if (cum + ang > 1.75f) { float room = Mathf.Max(0f, 1.75f - cum); if (ang > 1e-6f) rv *= room / ang; ang = room; }
                cum += ang;

                // The rotation the bone would have without us: the one we last wrote means "nobody else
                // moved it", so its bind rotation is the start; anything else is an animation to keep.
                Quaternion cur = b.localRotation;
                Quaternion baseRot = (ropeLastValid[j - 1] && SameRot(cur, ropeLast[j - 1])) ? ropeBind[j - 1] : cur;
                if (!(ropeLastValid[j - 1] && SameRot(cur, ropeLast[j - 1]))) ropeBind[j - 1] = cur;

                Quaternion q = ang > 1e-6f ? Quaternion.AngleAxis(ang * Mathf.Rad2Deg, rv / ang) : Quaternion.identity;
                b.rotation = q * (b.parent.rotation * baseRot);
                ropeLast[j - 1] = b.localRotation;
                ropeLastValid[j - 1] = true;
            }
            wasRopeApplied = true;
        }
    }
}
