using System;
using System.Reflection;

namespace JigglePhysics
{
    // The extra effects of a jiggle bone. Every one is off until it is ticked, and a config that never
    // mentions them loads and saves exactly as before (the fields on JiggleBoneConfig stay null and
    // are left out of the file until a control is touched).

    // Motion travels down the line of bones below this one like a wave in a rope or a whip.
    [Serializable]
    public class RopeConfig
    {
        public bool on = false;
        public float strength = 0.8f;        // 0..2 how much of the motion is passed down the line
        public float dampDown = 0.25f;       // 0..1 loss per bone going from root to tip
        public float dampBack = 0.5f;        // 0..1 loss per bone on the way back from tip to root
        public float waveAmplitude = 6f;     // 0..30 degrees, size of the wave rolling down the line
        public float waveSpeed = 0.5f;       // 0..1
        public float waveLength = 0.4f;      // 0..1
        public float tension = 0.3f;         // 0..1 tight rope: quick, small and straight
        public float tipWeight = 0.3f;       // 0..1 heavy end: wider and slower swing near the tip

        public RopeConfig Clone() { return (RopeConfig)MemberwiseClone(); }
    }

    // One size of shake or jerk.
    [Serializable]
    public class ShakeSize
    {
        public bool on = true;
        public float strength = 0.5f;        // 0..1
        public float often = 3f;             // times per second while movement is in range
        public float seconds = 0.2f;         // how long one lasts

        public ShakeSize() { }
        public ShakeSize(float strength, float often, float seconds)
        {
            this.strength = strength; this.often = often; this.seconds = seconds;
        }
        public ShakeSize Clone() { return (ShakeSize)MemberwiseClone(); }
    }

    // Small shakes, medium shakes and big jerks that fire while the bone's movement speed is inside
    // (or, with outside on, outside) the range between the two markers.
    [Serializable]
    public class ShakeConfig
    {
        public bool on = false;
        public float rangeLow = 0.2f;        // metres per second, the left marker
        public float rangeHigh = 1.5f;       // metres per second, the right marker
        public bool outside = false;         // true: below the left marker and above the right one
        public ShakeSize small = new ShakeSize(0.5f, 5f, 0.15f);
        public ShakeSize medium = new ShakeSize(0.5f, 1.5f, 0.3f);
        public ShakeSize big = new ShakeSize(0.5f, 0.5f, 0.5f);

        public ShakeConfig Clone()
        {
            ShakeConfig c = (ShakeConfig)MemberwiseClone();
            c.small = small != null ? small.Clone() : new ShakeSize(0.5f, 5f, 0.15f);
            c.medium = medium != null ? medium.Clone() : new ShakeSize(0.5f, 1.5f, 0.3f);
            c.big = big != null ? big.Clone() : new ShakeSize(0.5f, 0.5f, 0.5f);
            return c;
        }
    }

    // A gentle breathing motion that never stops.
    [Serializable]
    public class SwayConfig
    {
        public bool on = false;
        public float strength = 0.4f;        // 0..1
        public float speed = 0.4f;           // 0..1
        public float upDown = 0.7f;          // 0 = side to side only, 1 = up and down only
        public bool calmWhenMoving = true;   // fade out while the bone is moving

        public SwayConfig Clone() { return (SwayConfig)MemberwiseClone(); }
    }

    // A springy overshoot when movement stops.
    [Serializable]
    public class SettleConfig
    {
        public bool on = false;
        public float strength = 0.5f;        // 0..1
        public float springiness = 0.5f;     // 0..1 how many wobbles before it calms
        public float speed = 0.5f;           // 0..1 how quick the wobble is
        public float sensitivity = 0.5f;     // 0..1 how easily a stop is noticed

        public SettleConfig Clone() { return (SettleConfig)MemberwiseClone(); }
    }

    // How much of the jiggle is used: 0 = the plain animation, 1 = all of it.
    [Serializable]
    public class MixConfig
    {
        public bool on = false;
        public float amount = 1f;            // 0..1

        public MixConfig Clone() { return (MixConfig)MemberwiseClone(); }
    }

    // How much of the whole model's movement (walking, hopping, turning) the bone feels.
    [Serializable]
    public class FollowConfig
    {
        public bool on = false;
        public float amount = 1f;            // 0..2, 1 = the normal amount

        public FollowConfig Clone() { return (FollowConfig)MemberwiseClone(); }
    }

    // Which ways the bone may swing, measured along the model's own up, side and front.
    [Serializable]
    public class AxesConfig
    {
        public bool on = false;
        public float upDown = 1f;            // 0..1, 1 = free, 0 = blocked
        public float sideToSide = 1f;        // 0..1
        public float frontBack = 1f;         // 0..1

        public AxesConfig Clone() { return (AxesConfig)MemberwiseClone(); }
    }

    // Helpers for copy / paste of the effect settings: values are copied by field, never shared.
    public static class JiggleFx
    {
        public static T CloneOf<T>(T src) where T : class
        {
            if (src == null) return null;
            RopeConfig r = src as RopeConfig; if (r != null) return (T)(object)r.Clone();
            ShakeConfig s = src as ShakeConfig; if (s != null) return (T)(object)s.Clone();
            SwayConfig w = src as SwayConfig; if (w != null) return (T)(object)w.Clone();
            SettleConfig e = src as SettleConfig; if (e != null) return (T)(object)e.Clone();
            MixConfig m = src as MixConfig; if (m != null) return (T)(object)m.Clone();
            FollowConfig f = src as FollowConfig; if (f != null) return (T)(object)f.Clone();
            AxesConfig a = src as AxesConfig; if (a != null) return (T)(object)a.Clone();
            return null;
        }

        // True when two effect objects hold the same values (two nulls are the same).
        public static bool Same(object a, object b)
        {
            if (a == null && b == null) return true;
            if (a == null || b == null) return false;
            if (a.GetType() != b.GetType()) return false;
            FieldInfo[] fields = a.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                object x = fields[i].GetValue(a), y = fields[i].GetValue(b);
                if (fields[i].FieldType.IsClass && fields[i].FieldType != typeof(string))
                {
                    if (!Same(x, y)) return false;
                }
                else if (!object.Equals(x, y)) return false;
            }
            return true;
        }
    }
}
