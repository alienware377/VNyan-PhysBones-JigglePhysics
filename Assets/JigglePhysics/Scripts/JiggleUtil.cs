using System;
using UnityEngine;

namespace JigglePhysics
{
    public static class JiggleUtil
    {
        // Resolves a bone by Unity humanoid enum name first (e.g. "Chest"), then falls back
        // to a case-insensitive transform-name search over the avatar hierarchy.
        public static Transform Find(Transform root, Animator anim, string name)
        {
            if (string.IsNullOrEmpty(name) || root == null) return null;

            if (anim != null && anim.isHuman)
            {
                HumanBodyBones hb;
                if (Enum.TryParse(name, true, out hb) && hb != HumanBodyBones.LastBone)
                {
                    Transform t = anim.GetBoneTransform(hb);
                    if (t != null) return t;
                }
            }

            return FindRecursive(root, name.ToLowerInvariant());
        }

        static Transform FindRecursive(Transform t, string lowerName)
        {
            if (t.name.ToLowerInvariant() == lowerName) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform r = FindRecursive(t.GetChild(i), lowerName);
                if (r != null) return r;
            }
            return null;
        }

        // The humanoid body bones a jiggle (or a chain) must never start at: shaking one moves the
        // whole body below it.
        static readonly HumanBodyBones[] BodyBones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest,
            HumanBodyBones.Neck, HumanBodyBones.Head,
            HumanBodyBones.LeftShoulder, HumanBodyBones.RightShoulder,
            HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm,
            HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
            HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg,
            HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot
        };

        static readonly string[] BodyNames = { "hips", "spine", "chest", "upperchest", "neck", "head" };

        // Is this bone one of the model's body bones (by the Animator's humanoid map), or a parent of
        // one (like the Armature root), so that moving it moves the body? Returns the humanoid name
        // ("Chest"), or null when the bone is safe. holdsOnly is true when the bone is not a body bone
        // itself but has one below it. Without a humanoid map it falls back to the plain bone names.
        public static string BodyBoneName(Transform bone, Animator anim, out bool holdsOnly)
        {
            holdsOnly = false;
            if (bone == null) return null;

            if (anim != null && anim.isHuman)
            {
                string holds = null;
                for (int i = 0; i < BodyBones.Length; i++)
                {
                    Transform t = anim.GetBoneTransform(BodyBones[i]);
                    if (t == null) continue;
                    if (t == bone) return BodyBones[i].ToString();
                    if (holds == null && IsAncestor(bone, t)) holds = BodyBones[i].ToString();
                }
                if (holds != null) holdsOnly = true;
                return holds;
            }

            string n = bone.name.ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", "");
            for (int i = 0; i < BodyNames.Length; i++)
                if (n == BodyNames[i]) return bone.name;
            return null;
        }

        static bool IsAncestor(Transform ancestor, Transform t)
        {
            for (Transform p = t.parent; p != null; p = p.parent)
                if (p == ancestor) return true;
            return false;
        }

        public static bool IsFinite(Vector3 v)
        {
            return !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) ||
                     float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));
        }

        public static bool IsFinite(Quaternion q)
        {
            return !(float.IsNaN(q.x) || float.IsNaN(q.y) || float.IsNaN(q.z) || float.IsNaN(q.w) ||
                     float.IsInfinity(q.x) || float.IsInfinity(q.y) || float.IsInfinity(q.z) || float.IsInfinity(q.w));
        }

        public static Vector3 ToVector3(float[] a, Vector3 fallback)
        {
            if (a == null || a.Length < 3) return fallback;
            return new Vector3(a[0], a[1], a[2]);
        }
    }
}
