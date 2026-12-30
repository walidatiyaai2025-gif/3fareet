using System.Collections.Generic;
using UnityEngine;

namespace Afareet.World
{
    public sealed class CairoAmbientPulse : MonoBehaviour
    {
        private Light[] lights;
        private readonly Dictionary<ulong, float> baseIntensityById = new();
        private float nextCaptureAt;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Attach()
        {
            if (FindFirstObjectByType<CairoAmbientPulse>() != null) return;
            var host = new GameObject("Cairo Ambient Pulse");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<CairoAmbientPulse>();
        }

        private void Update()
        {
            // Recapture periodically: the first capture happens in the
            // menu before any track exists, and each stage rebuilds its
            // lights. Base intensity is remembered per light so a
            // recapture mid-pulse cannot ratchet brightness.
            if (Time.unscaledTime >= nextCaptureAt)
            {
                nextCaptureAt = Time.unscaledTime + 2f;
                CaptureLights();
            }
            if (lights == null) return;

            var pulse = 1f + Mathf.Sin(Time.time * 1.65f) * .08f;
            for (var i = 0; i < lights.Length; i++)
            {
                var light = lights[i];
                if (light == null || light.type == LightType.Directional || IsVehicleLight(light)) continue;
                if (baseIntensityById.TryGetValue(EntityId.ToULong(light.GetEntityId()), out var baseIntensity))
                    light.intensity = baseIntensity * pulse;
            }
        }

        private void CaptureLights()
        {
            lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
            var seen = new HashSet<ulong>();
            for (var i = 0; i < lights.Length; i++)
            {
                var id = EntityId.ToULong(lights[i].GetEntityId());
                seen.Add(id);
                if (!baseIntensityById.ContainsKey(id))
                    baseIntensityById[id] = lights[i].intensity;
            }
            // Forget destroyed lights so the table cannot grow per stage.
            var stale = new List<ulong>();
            foreach (var id in baseIntensityById.Keys)
                if (!seen.Contains(id)) stale.Add(id);
            foreach (var id in stale)
                baseIntensityById.Remove(id);
        }

        private static bool IsVehicleLight(Light light)
        {
            var rootName = light.transform.root.name;
            return rootName.Contains("PLAYER HERO") || rootName.StartsWith("RIVAL ");
        }
    }
}
