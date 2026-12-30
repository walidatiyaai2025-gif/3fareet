using UnityEngine;

namespace Afareet.Vehicle
{
    public sealed class HeroCarProductionVisualInstaller : MonoBehaviour
    {
        private bool complete;
        private GameObject completedForHero;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeroCarProductionVisualInstaller>() != null) return;
            var host = new GameObject("AFAREET HERO PRODUCTION VISUAL INSTALLER");
            DontDestroyOnLoad(host);
            host.AddComponent<HeroCarProductionVisualInstaller>();
        }

        private void Update()
        {
            // The hero is rebuilt per stage; a forever-latched complete
            // left race 2+ on the procedural blockout (or, in release,
            // with no production visual installed at all).
            if (complete && completedForHero != null) return;
            complete = false;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var hero = GameObject.Find("PLAYER HERO — AFAREET");
            completedForHero = hero;
            if (hero == null || hero.GetComponent<ArcadeCarController>() == null) return;

            var proceduralRenderers = hero.GetComponentsInChildren<MeshRenderer>(true);
            // The procedural car carries an LODGroup (CarFactory v2); it
            // must stop driving renderer.enabled before we hide the
            // procedural body, or it would resurrect it over the
            // production visual.
            var proceduralLodGroup = hero.GetComponent<LODGroup>();
            if (proceduralLodGroup != null) proceduralLodGroup.enabled = false;
            foreach (var renderer in proceduralRenderers)
                renderer.enabled = false;

            if (HeroCarProductionVisual.TryAttach(hero.transform))
            {
                Debug.Log($"AFAREET_HERO_PRODUCTION_VISUAL_ACTIVE hiddenProceduralRenderers={proceduralRenderers.Length}");
                complete = true;
                return;
            }

            if (Application.isEditor && HeroCarProductionVisual.TryAttachGeneratedPreview(hero.transform))
            {
                Debug.Log($"AFAREET_HERO_EDITOR_GENERATED_PREVIEW_ACTIVE hiddenProceduralRenderers={proceduralRenderers.Length} production=false");
                complete = true;
                return;
            }

#if AFAREET_EXPERIMENTAL_APK
            foreach (var renderer in proceduralRenderers)
                if (renderer != null) renderer.enabled = true;
            if (proceduralLodGroup != null) proceduralLodGroup.enabled = true;
            Debug.LogWarning(
                $"AFAREET_HERO_EXPERIMENTAL_BLOCKOUT_FALLBACK_ACTIVE " +
                $"renderers={proceduralRenderers.Length} production=false"
            );
            complete = true;
            return;
#endif

            if (Application.isEditor)
            {
                foreach (var renderer in proceduralRenderers)
                    if (renderer != null) renderer.enabled = true;
                if (proceduralLodGroup != null) proceduralLodGroup.enabled = true;
                Debug.LogWarning("AFAREET_HERO_EDITOR_BLOCKOUT_FALLBACK_ACTIVE");
            }
            else
            {
                Debug.LogError("AFAREET_HERO_PRODUCTION_REQUIRED blockout-fallback-disabled");
            }

            complete = true;
        }
    }
}
