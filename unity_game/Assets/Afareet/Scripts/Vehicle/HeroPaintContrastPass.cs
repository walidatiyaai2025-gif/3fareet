using UnityEngine;
using Afareet.Vehicle.Presentation;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Concept material safeguard for the hero. 95% wave: the matte
    /// hood/roof slab cubes, purple shoulder cubes and gold micro-stripe
    /// cube are DELETED — flat boxes laid over curved panels were a core
    /// reason the car read as a blocky slab. Contrast now comes from the
    /// sculpted mesh + clearcoat purple / brushed-gold / glass-canopy
    /// materials (CarPaintMaterialFactory).
    ///
    /// This pass now only guarantees those materials are applied to the
    /// default hero once per spawn (idempotent; CarPresentationPass does
    /// the same, this covers scan-order races). An equipped/custom
    /// livery is never recoloured: only the stock factory paint maps to
    /// the concept palette.
    /// </summary>
    public sealed class HeroPaintContrastPass : MonoBehaviour
    {
        private Transform builtForHero;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeroPaintContrastPass>() != null) return;
            var host = new GameObject("AFAREET HERO PAINT CONTRAST PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<HeroPaintContrastPass>();
        }

        private void Update()
        {
            if (builtForHero != null) return;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var hero = GameObject.Find("PLAYER HERO — AFAREET");
            if (hero == null) return;

            var existing = ReadExistingPaint(hero.transform);
            var conceptHero = CarPresentationPolicy.IsDefaultHeroPaint(existing);
            // Already concept paint (presentation pass ran first): still
            // apply once so glass/dark/lamp slots are guaranteed.
            var paint = conceptHero || existing == CarPresentationPolicy.HeroPaint
                ? CarPresentationPolicy.HeroPaint
                : existing;
            CarPaintMaterialFactory.ApplyToCar(
                hero.transform, paint, QualityTierBridge.VfxTier,
                conceptHero || paint == CarPresentationPolicy.HeroPaint);
            builtForHero = hero.transform;
        }

        private static Color ReadExistingPaint(Transform carRoot)
        {
            foreach (var renderer in carRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!renderer.name.StartsWith("Body")) continue;
                var materials = renderer.sharedMaterials;
                if (materials == null ||
                    materials.Length <= ProceduralCarMeshBuilder.SubmeshPaint) continue;
                var material = materials[ProceduralCarMeshBuilder.SubmeshPaint];
                if (material != null && material.HasProperty("_Color"))
                    return material.GetColor("_Color");
            }
            return CarPresentationPolicy.FactoryHeroPaint;
        }
    }
}
