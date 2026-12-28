using System;
using System.Collections.Generic;
using UnityEngine;

namespace PhysBones
{
    // Following a pose given from outside.
    //
    // A chain used to put its bones back to the bind pose on every frame before solving, which
    // threw away whatever an animation or a pose plugin had written to them: a tail could not
    // be wagged by turning its first bone, the chain undid it at once.
    //
    // Now a chain takes what is on its bones when its turn comes as that frame's rest pose. For
    // the others to see the bones unbent, the plugin puts them back first thing in LateUpdate
    // (PhysBoneEarly), before any pose plugin runs.
    public partial class PhysBonePlugin
    {
        // One slot per bone, shared by every chain that moves that bone.
        readonly Dictionary<Transform, PoseSlot> poseBook = new Dictionary<Transform, PoseSlot>();

        // Chain roots the model's own physics still moves. What it writes to those bones is not
        // a pose to follow, so the chains there keep the bind pose as before.
        readonly HashSet<Transform> nativeRoots = new HashSet<Transform>();

        int earlyFrame = -1;
        bool earlyMissLogged, earlyErrorLogged;

        void SetupPoseFollow()
        {
            PhysBoneEarly early = gameObject.GetComponent<PhysBoneEarly>();
            if (early == null) early = gameObject.AddComponent<PhysBoneEarly>();
            early.plugin = this;
        }

        bool FollowsPose(Transform chainRoot)
        {
            if (config == null || config.settings == null || config.settings.ignorePoses) return false;
            return chainRoot != null && !nativeRoots.Contains(chainRoot);
        }

        void RefreshPoseFollow()
        {
            for (int i = 0; i < chains.Count; i++) chains[i].FollowPose = FollowsPose(chains[i].Root);
        }

        // One line in the log when some chains cannot follow poses, so it can be looked up later.
        void LogPoseFollow()
        {
            if (config == null || config.settings == null || config.settings.ignorePoses) return;
            int kept = 0;
            for (int i = 0; i < chains.Count; i++) if (!chains[i].FollowPose) kept++;
            if (kept > 0)
                Debug.Log("[PhysBones] " + kept + " chain(s) share bones with the model's own physics and keep their bind pose there (poses from other plugins are not followed)");
        }

        // Old chains let go of their bones before new ones are bound.
        void RestoreChainBones()
        {
            for (int i = 0; i < chains.Count; i++)
            {
                try { chains[i].RestoreBind(); }
                catch (Exception) { /* the model is gone */ }
            }
        }

        // Called before every other LateUpdate of the frame.
        internal void EarlyPass()
        {
            earlyFrame = Time.frameCount;
            if (config == null || config.settings == null || !config.settings.enabled) return;
            if (boundAvatar == null) return;
            try
            {
                for (int i = 0; i < chains.Count; i++) chains[i].PutBackRest();
            }
            catch (Exception e)
            {
                if (!earlyErrorLogged)
                {
                    earlyErrorLogged = true;
                    Debug.LogWarning("[PhysBones] early pass skipped (" + e.Message + ")");
                }
            }
        }

        // Said once if the early pass did not come before the solve: poses from other plugins
        // would then be picked up bent.
        void CheckEarlyPass()
        {
            if (earlyMissLogged || earlyFrame == Time.frameCount) return;
            earlyMissLogged = true;
            Debug.LogWarning("[PhysBones] the early pass did not run before the solve; poses from other plugins may not be followed cleanly");
        }
    }

    // Runs ahead of every pose plugin (Pose Studio poses at -100).
    [DefaultExecutionOrder(-30000)]
    public class PhysBoneEarly : MonoBehaviour
    {
        public PhysBonePlugin plugin;
        void LateUpdate() { if (plugin != null) plugin.EarlyPass(); }
    }
}
