using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// UART-004 runtime installer. Player builds accept only authored production rival prefabs.
    /// Historical primitive/material treatment remains Editor-only for gameplay work.
    /// </summary>
    public sealed class RivalVariantPass : MonoBehaviour
    {
        private readonly bool[] processed = new bool[RivalProductionPolicy.VariantCount];
        private readonly GameObject[] processedRivals =
            new GameObject[RivalProductionPolicy.VariantCount];
        private bool built;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<RivalVariantPass>() != null) return;
            var host = new GameObject("AFAREET RIVAL PRODUCTION VISUAL PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<RivalVariantPass>();
        }

        private void Update()
        {
            // Rivals are rebuilt per stage; forget variants whose rival
            // was destroyed so the new grid gets its production visuals.
            for (var i = 0; i < RivalProductionPolicy.VariantCount; i++)
            {
                if (processed[i] && processedRivals[i] == null)
                {
                    processed[i] = false;
                    built = false;
                }
            }
            if (built) return;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var ready = 0;
            for (var i = 0; i < RivalProductionPolicy.VariantCount; i++)
            {
                if (processed[i]) { ready++; continue; }
                var rival = GameObject.Find($"RIVAL {i + 1}");
                if (rival == null) continue;
                InstallProductionOrFallback(rival.transform, i);
                processed[i] = true;
                processedRivals[i] = rival;
                ready++;
            }
            built = ready == RivalProductionPolicy.VariantCount;
            if (built) Debug.Log("AFAREET_UART004_RIVAL_PRODUCTION_PASS_COMPLETE variants=3");
        }

        private static void InstallProductionOrFallback(Transform rival, int index)
        {
            var primitiveRenderers = rival.GetComponentsInChildren<MeshRenderer>(true);
            // Procedural rivals carry an LODGroup (CarFactory v2); stop it
            // driving renderer.enabled before hiding the procedural body,
            // or it would resurrect it over the production visual.
            var proceduralLodGroup = rival.GetComponent<LODGroup>();
            if (proceduralLodGroup != null) proceduralLodGroup.enabled = false;
            foreach (var renderer in primitiveRenderers) renderer.enabled = false;

            var path = RivalProductionPolicy.ResourcePath(index);
            var prefab = Resources.Load<GameObject>(path);
            var reason = "missing-production-prefab";
            if (prefab != null && RivalProductionPolicy.ValidateProductionPrefab(prefab, index, out reason))
            {
                var metadata = prefab.GetComponent<RivalProductionAssetMetadata>();
                var instance = Instantiate(prefab, rival, false);
                instance.name = "Rival Authored Production Visual";
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
                instance.transform.localScale = Vector3.one;
                Debug.Log(
                    $"AFAREET_UART004_AUTHORED_RIVAL_ACTIVE variant={index + 1} source={metadata.SourceAssetId} " +
                    $"version={metadata.AssetVersion} fingerprint={metadata.SourceFingerprint} path={path} " +
                    $"hiddenBlockoutRenderers={primitiveRenderers.Length} physicsRootPreserved=true");
                return;
            }

#if UNITY_EDITOR || AFAREET_EXPERIMENTAL_APK
            // Editor and trial-APK builds fall back to the authored
            // procedural rival from CarFactory (distinct silhouette +
            // livery per variant). Without this the trial APK hid every
            // rival renderer and left only underglow/trails on track.
            foreach (var renderer in primitiveRenderers)
                if (renderer != null) renderer.enabled = true;
            if (proceduralLodGroup != null) proceduralLodGroup.enabled = true;
            Debug.LogWarning(
                $"AFAREET_UART004_PROCEDURAL_RIVAL_FALLBACK_ACTIVE variant={index + 1} " +
                $"reason={reason} production=false");
#else
            Debug.LogError(
                $"AFAREET_UART004_PRODUCTION_RIVAL_REQUIRED variant={index + 1} reason={reason} " +
                "primitive-fallback-disabled physicsRootPreserved=true");
#endif
        }
    }
}
