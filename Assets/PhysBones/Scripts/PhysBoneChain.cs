using System.Collections.Generic;
using UnityEngine;

namespace PhysBones
{
    // What a chain needs to know about a bone to follow a pose given to it from outside.
    public class PoseSlot
    {
        // The pose the bone had before the solver bent it: its bind pose, or what an animation
        // or another plugin has posed onto it since. Chains are pulled back to this.
        public Quaternion rest;
        // What the solver left on the bone, to tell next frame whether anyone else posed it.
        public Quaternion lastOut;
    }

    // A simulated bone chain. Implements a PhysBone-style solver:
    // each bone with exactly one included child becomes a "joint" that aims at the
    // simulated position of that child (VRChat multiChildType = Ignore behaviour, so
    // a bone with several children is treated as a fixed split point and each branch
    // is solved independently). Verlet integration + position constraints give the
    // pull / spring / stiffness / gravity / immobile / limit / collider behaviours.
    public class PhysBoneChain
    {
        class Joint
        {
            public Transform t;            // bone that gets rotated
            public Vector3 childLocalPos;  // child.localPosition at bind (defines the aim axis + rest length)
            public Vector3 tip;            // simulated world position of the child
            public Vector3 prevTip;
        }

        public string name;
        public int substeps = 2;
        public Vector3 gravityDir = Vector3.down;

        // Wind push for this frame as a world-space acceleration (m/s^2), set by the plugin before
        // Solve. Zero means no wind; the solver then does exactly what it did before wind existed.
        public Vector3 wind = Vector3.zero;

        readonly ChainConfig cfg;
        Transform root;
        List<PhysBoneCollider> colliders;

        readonly List<Joint> joints = new List<Joint>();
        readonly List<Transform> allBones = new List<Transform>();      // every included bone, for per-frame rest reset
        readonly List<Quaternion> bindLocalRot = new List<Quaternion>();

        // One per bone, shared by every chain that moves that bone (see PoseSlot).
        readonly List<PoseSlot> slots = new List<PoseSlot>();

        // False keeps the bind pose as the rest pose whatever is written to the bones. Set while
        // the model's own physics moves the same bones: its output is not a pose to follow.
        public bool FollowPose = true;

        Vector3 prevRootPos;
        bool bound;

        // Runaway motion the safety checks caught this frame (the plugin reads and clears it).
        public bool Runaway;
        public bool RunawayLogged;
        public bool RunawayReported;
        float bindTime = -100f, winStart;
        int winCount;

        // True when the limits keep catching this chain: not in the first 2 seconds after it was
        // bound (an avatar load moves the whole model), then only when it happens in at least 10
        // frames within one second. Call once per frame, after Solve.
        public bool RunawayPersistent(float now)
        {
            if (!Runaway) return false;
            Runaway = false;
            if (now - bindTime < 2f) return false;
            if (now - winStart > 1f) { winStart = now; winCount = 0; }
            winCount++;
            return winCount >= 10;
        }

        public bool IsBound { get { return bound; } }
        public bool IgnoresWind { get { return cfg.ignoreWind; } }
        public int JointCount { get { return joints.Count; } }
        public Transform Root { get { return root; } }

        static bool Same(Quaternion a, Quaternion b)
        {
            return a.x == b.x && a.y == b.y && a.z == b.z && a.w == b.w;
        }

        // Every bone this chain rotates (for telling which colliders can be measured once per frame).
        public void AddMovedBones(HashSet<Transform> into)
        {
            for (int i = 0; i < allBones.Count; i++) into.Add(allBones[i]);
        }

        public PhysBoneChain(ChainConfig c)
        {
            cfg = c;
            name = c.name;
        }

        public bool Bind(Transform rootBone, HashSet<string> ignoreLower, List<PhysBoneCollider> cols)
        {
            return Bind(rootBone, ignoreLower, cols, null);
        }

        // book: the slots of bones other chains already took, so chains that share a bone agree
        // on what was posed onto it. Null gives this chain slots of its own.
        public bool Bind(Transform rootBone, HashSet<string> ignoreLower, List<PhysBoneCollider> cols,
            Dictionary<Transform, PoseSlot> book)
        {
            joints.Clear();
            allBones.Clear();
            bindLocalRot.Clear();
            slots.Clear();

            root = rootBone;
            colliders = cols;
            if (root == null) return false;

            BuildJoints(root, ignoreLower, book);

            prevRootPos = root.position;
            bindTime = Time.unscaledTime;
            bound = joints.Count > 0;
            return bound;
        }

        void BuildJoints(Transform t, HashSet<string> ignoreLower, Dictionary<Transform, PoseSlot> book)
        {
            List<Transform> kids = new List<Transform>();
            for (int i = 0; i < t.childCount; i++)
            {
                Transform c = t.GetChild(i);
                if (ignoreLower != null && ignoreLower.Contains(c.name.ToLowerInvariant())) continue;
                kids.Add(c);
            }

            Quaternion bindRot = t.localRotation;
            allBones.Add(t);
            bindLocalRot.Add(bindRot);
            PoseSlot slot = null;
            if (book == null || !book.TryGetValue(t, out slot))
            {
                slot = new PoseSlot();
                slot.rest = bindRot;
                slot.lastOut = bindRot;
                if (book != null) book[t] = slot;
            }
            slots.Add(slot);

            if (kids.Count == 1)
            {
                Joint j = new Joint();
                j.t = t;
                j.childLocalPos = kids[0].localPosition;
                j.tip = kids[0].position;
                j.prevTip = j.tip;
                joints.Add(j);
            }
            // kids.Count == 0 (leaf) or > 1 (split point): t is a fixed anchor, not aimed.

            for (int i = 0; i < kids.Count; i++)
                BuildJoints(kids[i], ignoreLower, book);
        }

        // Every bone back to its rest pose and every tip at rest, with no speed left.
        public void Calm()
        {
            if (!bound) return;
            for (int i = 0; i < allBones.Count; i++)
            {
                allBones[i].localRotation = bindLocalRot[i];
                slots[i].rest = bindLocalRot[i];
                slots[i].lastOut = allBones[i].localRotation;
            }
            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                j.tip = j.t.TransformPoint(j.childLocalPos);
                j.prevTip = j.tip;
            }
            if (root != null) prevRootPos = root.position;
            Runaway = false;
            RunawayLogged = false;
            RunawayReported = false;
            winCount = 0;
            bindTime = Time.unscaledTime;
        }

        // Before the chain is thrown away and bound again: the bones go back to their bind pose,
        // so the new chain does not take a bent or posed bone for its rest.
        public void RestoreBind()
        {
            if (!bound) return;
            for (int i = 0; i < allBones.Count; i++)
                if (allBones[i] != null) allBones[i].localRotation = bindLocalRot[i];
        }

        // Early in the frame, before anything poses the model. A bone that still holds what the
        // solver left on it goes back to the pose it had before, so whatever poses it next sees
        // the model as if this plugin was not there. A bone somebody already posed is left alone.
        public void PutBackRest()
        {
            if (!bound || !FollowPose) return;
            for (int i = 0; i < allBones.Count; i++)
            {
                PoseSlot slot = slots[i];
                if (Same(slot.lastOut, slot.rest)) continue;    // not bent: nothing to put back
                Quaternion have = allBones[i].localRotation;
                if (Same(have, slot.lastOut)) allBones[i].localRotation = slot.rest;
            }
        }

        public void Solve(float dt)
        {
            if (!bound) return;

            Vector3 rootNow = root.position;
            Vector3 rootDelta = rootNow - prevRootPos;
            prevRootPos = rootNow;

            // A jump this large is a teleport (avatar reload, seat change, scene reset), not
            // motion. Carrying it into the Verlet history whips every chain; shift the whole
            // sim state along instead so the chain arrives already settled.
            if (rootDelta.magnitude > 1f)
            {
                for (int i = 0; i < joints.Count; i++)
                {
                    joints[i].tip += rootDelta;
                    joints[i].prevTip += rootDelta;
                }
                rootDelta = Vector3.zero;
            }

            float immobile = Mathf.Clamp01(cfg.immobile);
            if (immobile > 0f)
            {
                // Shift history along with the avatar so root motion is partly ignored.
                for (int i = 0; i < joints.Count; i++)
                    joints[i].prevTip += rootDelta * immobile;
            }

            int sub = Mathf.Clamp(substeps, 1, 8);
            float sdt = dt / sub;
            for (int s = 0; s < sub; s++)
                Substep(sdt, s == 0);

            if (FollowPose)
                for (int i = 0; i < allBones.Count; i++) slots[i].lastOut = allBones[i].localRotation;
        }

        void Substep(float dt, bool first)
        {
            float damping = Mathf.Lerp(0.20f, 0.02f, Mathf.Clamp01(cfg.spring));
            float pullStrength = Mathf.Clamp01(cfg.pull) * 0.4f;
            float stiffBlend = Mathf.Clamp01(cfg.stiffness) * 0.3f;
            float gPow = cfg.gravity * 9.8f;
            float falloff = Mathf.Clamp01(cfg.gravityFalloff);
            float maxStretch = Mathf.Max(0f, cfg.maxStretch);
            bool limit = cfg.limitType == "angle";
            float boneRadius = Mathf.Max(0f, cfg.radius);

            // Wind is one more small push on every tip, like gravity. Skipped completely when it is
            // off, not finite, or this chain ignores it.
            bool useWind = !cfg.ignoreWind && BoneUtil.IsFinite(wind)
                && (wind.x != 0f || wind.y != 0f || wind.z != 0f);
            float wdx = 0f, wdy = 0f, wdz = 0f;
            if (useWind)
            {
                wdx = (float)((float)(wind.x * dt) * dt);
                wdy = (float)((float)(wind.y * dt) * dt);
                wdz = (float)((float)(wind.z * dt) * dt);
            }

            // Reset every included bone to its rest pose so each joint's rest direction
            // is measured from its (already-aimed) parent this substep.
            if (FollowPose)
            {
                for (int i = 0; i < allBones.Count; i++)
                {
                    PoseSlot slot = slots[i];
                    Quaternion have = allBones[i].localRotation;
                    // On the frame's first substep, a bone that no longer holds what the solver
                    // left on it was posed from outside: that is its rest pose from now on.
                    if (first && !Same(have, slot.lastOut) && BoneUtil.IsFinite(have)) slot.rest = have;
                    Quaternion want = slot.rest;
                    if (have.x != want.x || have.y != want.y || have.z != want.z || have.w != want.w)
                        allBones[i].localRotation = want;
                }
            }
            else
            {
                for (int i = 0; i < allBones.Count; i++)
                {
                    Quaternion want = bindLocalRot[i];
                    Quaternion have = allBones[i].localRotation;
                    if (have.x != want.x || have.y != want.y || have.z != want.z || have.w != want.w)
                        allBones[i].localRotation = want;
                }
            }

            for (int i = 0; i < joints.Count; i++)
            {
                Joint j = joints[i];
                Vector3 parentPos;
                Quaternion jointRot;
                j.t.GetPositionAndRotation(out parentPos, out jointRot);
                Vector3 restTip = j.t.TransformPoint(j.childLocalPos);

                // The vector maths below is written out per component instead of ~30 Vector3
                // operator calls. Each (float) cast sits where a Vector3 operator or a float
                // argument would round, so every value is identical to the operator version
                // (Mono keeps unrounded intermediates otherwise).
                float rx = (float)(restTip.x - parentPos.x), ry = (float)(restTip.y - parentPos.y), rz = (float)(restTip.z - parentPos.z);
                float boneLen = (float)System.Math.Sqrt(rx * rx + ry * ry + rz * rz);
                if (boneLen < 1e-6f) continue;

                // Verlet inertia, capped: a tip can carry at most two bone-lengths of motion
                // per substep. Anything above that is an artifact (teleport remnant, constraint
                // fight), and uncapped it feeds back through the length constraint as whip.
                Vector3 tip = j.tip, prevTip = j.prevTip;
                if (!BoneUtil.IsFinite(tip) || !BoneUtil.IsFinite(prevTip))
                {
                    // A tip that is not a number goes back to rest.
                    tip = restTip;
                    prevTip = restTip;
                    j.tip = restTip;
                    j.prevTip = restTip;
                    Runaway = true;
                }
                float keep = (float)(1f - damping);
                float vx = (float)((float)(tip.x - prevTip.x) * keep);
                float vy = (float)((float)(tip.y - prevTip.y) * keep);
                float vz = (float)((float)(tip.z - prevTip.z) * keep);
                float maxVel = boneLen * 2f;
                if ((float)(vx * vx + vy * vy + vz * vz) > maxVel * maxVel)
                {
                    Runaway = true;
                    float vm = (float)System.Math.Sqrt(vx * vx + vy * vy + vz * vz);
                    if (vm > 1E-05f) { vx = (float)(vx / vm); vy = (float)(vy / vm); vz = (float)(vz / vm); }
                    else { vx = 0f; vy = 0f; vz = 0f; }
                    vx = (float)(vx * maxVel); vy = (float)(vy * maxVel); vz = (float)(vz * maxVel);
                }

                // Gravity with rest-pose falloff.
                float gFactor = 1f;
                if (falloff > 0f)
                {
                    float ex = (float)(tip.x - restTip.x), ey = (float)(tip.y - restTip.y), ez = (float)(tip.z - restTip.z);
                    float disp = Mathf.Clamp01((float)System.Math.Sqrt(ex * ex + ey * ey + ez * ez) / boneLen);
                    gFactor = Mathf.Lerp(1f, disp, falloff);
                }
                float gk = (float)(gPow * gFactor);
                float gx = (float)((float)((float)(gravityDir.x * gk) * dt) * dt);
                float gy = (float)((float)((float)(gravityDir.y * gk) * dt) * dt);
                float gz = (float)((float)((float)(gravityDir.z * gk) * dt) * dt);

                float nx = (float)((float)(tip.x + vx) + gx);
                float ny = (float)((float)(tip.y + vy) + gy);
                float nz = (float)((float)(tip.z + vz) + gz);
                if (useWind)
                {
                    nx = (float)(nx + wdx);
                    ny = (float)(ny + wdy);
                    nz = (float)(nz + wdz);
                }

                // Pull back toward the animated rest position (Vector3.Lerp, written out).
                float pt = Mathf.Clamp01(pullStrength);
                nx = (float)(nx + (restTip.x - nx) * pt);
                ny = (float)(ny + (restTip.y - ny) * pt);
                nz = (float)(nz + (restTip.z - nz) * pt);

                // Length constraint (allow stretch up to maxStretch, no squish).
                float dx = (float)(nx - parentPos.x), dy = (float)(ny - parentPos.y), dz = (float)(nz - parentPos.z);
                float dlen = (float)System.Math.Sqrt(dx * dx + dy * dy + dz * dz);
                float L = Mathf.Clamp(dlen, boneLen, boneLen * (1f + maxStretch));
                Vector3 next;
                if (dlen > 1e-6f)
                {
                    float q = (float)(L / dlen);
                    next = new Vector3((float)(parentPos.x + (float)(dx * q)), (float)(parentPos.y + (float)(dy * q)), (float)(parentPos.z + (float)(dz * q)));
                }
                else next = restTip;

                // Stiffness: bend the bone back toward its rest direction.
                if (stiffBlend > 0f)
                {
                    // (next - parentPos).normalized and (restTip - parentPos).normalized, written out;
                    // the rest direction's length is boneLen, computed the same way above.
                    float ax = (float)(next.x - parentPos.x), ay = (float)(next.y - parentPos.y), az = (float)(next.z - parentPos.z);
                    float am = (float)System.Math.Sqrt(ax * ax + ay * ay + az * az);
                    Vector3 nd = am > 1E-05f ? new Vector3((float)(ax / am), (float)(ay / am), (float)(az / am)) : Vector3.zero;
                    Vector3 rd = boneLen > 1E-05f ? new Vector3((float)(rx / boneLen), (float)(ry / boneLen), (float)(rz / boneLen)) : Vector3.zero;
                    Vector3 sl = Vector3.Slerp(nd, rd, stiffBlend);
                    float bm = (float)System.Math.Sqrt(sl.x * sl.x + sl.y * sl.y + sl.z * sl.z);
                    float bx = 0f, by = 0f, bz = 0f;
                    if (bm > 1E-05f) { bx = (float)(sl.x / bm); by = (float)(sl.y / bm); bz = (float)(sl.z / bm); }
                    next = new Vector3((float)(parentPos.x + (float)(bx * L)), (float)(parentPos.y + (float)(by * L)), (float)(parentPos.z + (float)(bz * L)));
                }

                // Angle limit cone.
                if (limit)
                {
                    Vector3 rd = restTip - parentPos;
                    Vector3 nd = next - parentPos;
                    float ang = Vector3.Angle(rd, nd);
                    if (ang > cfg.maxAngle && ang > 1e-4f)
                    {
                        Vector3 cd = Vector3.Slerp(rd.normalized, nd.normalized, cfg.maxAngle / ang).normalized;
                        next = parentPos + cd * L;
                    }
                }

                // Colliders + length, iterated. One pass is not enough: restoring the bone
                // length after a push-out can re-embed the tip in the collider it just left,
                // so the pair is relaxed twice and a final collider pass guarantees the tip is
                // handed back outside every volume (the tiny length error this leaves does not
                // matter, because only the tip's direction drives the bone rotation below).
                Vector3 beforeCollision = next;
                if (colliders != null && colliders.Count > 0)
                {
                    for (int iter = 0; iter < 2; iter++)
                    {
                        for (int ci = 0; ci < colliders.Count; ci++)
                            colliders[ci].Resolve(ref next, boneRadius);

                        Vector3 d2 = next - parentPos;
                        float l2 = d2.magnitude;
                        if (l2 > 1e-6f) next = parentPos + d2 * (L / l2);
                    }
                    for (int ci = 0; ci < colliders.Count; ci++)
                        colliders[ci].Resolve(ref next, boneRadius);
                }

                if (!BoneUtil.IsFinite(next)) { next = restTip; Runaway = true; }

                j.prevTip = j.tip;
                j.tip = next;

                // The push-out must not read as motion on the next substep. Without this, the
                // whole collider correction lands in (tip - prevTip) and Verlet re-injects it
                // as velocity every frame, so a rest pose inside a collider oscillates forever
                // instead of settling on the surface (the "exploding hair" failure).
                j.prevTip += next - beforeCollision;

                // Aim the bone so its rest child-direction points at the solved tip.
                float wx = (float)(next.x - parentPos.x), wy = (float)(next.y - parentPos.y), wz = (float)(next.z - parentPos.z);
                if ((float)(rx * rx + ry * ry + rz * rz) > 1e-12f && (float)(wx * wx + wy * wy + wz * wz) > 1e-12f)
                {
                    Quaternion aim = Quaternion.FromToRotation(new Vector3(rx, ry, rz), new Vector3(wx, wy, wz)) * jointRot;
                    if (BoneUtil.IsFinite(aim)) j.t.rotation = aim;
                    else { j.tip = restTip; j.prevTip = restTip; Runaway = true; }
                }
            }
        }
    }
}
