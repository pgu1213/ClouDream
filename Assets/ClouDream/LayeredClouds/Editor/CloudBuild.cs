using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClouDream.LayeredClouds.Editor
{
    // Work on the player's scene copy only. Editor comparisons keep using
    // lazy lookup so the six older textures stay off the default load path.
    internal sealed class CloudBuild : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
            foreach (var world in root.GetComponentsInChildren<LayeredCloudWorld>(true))
            {
                if (world.field == null) continue;
                if (world.column && !world.includeBakedFallback)
                {
                    world.field = null;
                    continue;
                }
                var baked = Object.Instantiate(world.field);
                baked.BindBakedAtlases();
                world.field = baked;
            }
        }
    }
}
