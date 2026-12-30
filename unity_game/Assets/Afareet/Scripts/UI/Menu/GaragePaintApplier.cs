using Afareet.CareerRuntime.Modes;
using Afareet.Vehicle;
using UnityEngine;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Applies garage upgrades + paint to the player's spawned car.
    /// - Performance: the shared ArcadeCarConfig asset is cloned and its
    ///   fields scaled by the owned upgrade levels; rivals keep the stock
    ///   asset, so upgrades are a real, earned advantage.
    /// - Paint/visual: body materials are cloned (shared cached materials
    ///   are never mutated), body/accent colours set from the selected
    ///   paint, and the spirit underglow grows with the visual level.
    /// </summary>
    public static class GaragePaintApplier
    {
        /// <summary>Returns a config clone scaled by garage effects.
        /// Caller owns it and should Destroy it on teardown.</summary>
        public static ArcadeCarConfig CreateUpgradedConfig(ArcadeCarConfig stock)
        {
            if (stock == null)
                return null;
            var effects = CareerModesStore.Effects;
            var config = Object.Instantiate(stock);
            config.name = stock.name + " (Garage)";
            config.acceleration *= effects.AccelerationScale;
            config.maxSpeedMetersPerSecond *= effects.MaxSpeedScale;
            config.grip *= effects.GripScale;
            config.driftGrip *= effects.DriftGripScale;
            config.steerStrengthDegrees *= effects.SteerScale;
            config.nitroForce *= effects.NitroForceScale;
            config.nitroConsumptionPerSecond = Mathf.Clamp(
                config.nitroConsumptionPerSecond * effects.NitroConsumptionScale,
                0.01f, 1f);
            config.nitroRechargePerSecond = Mathf.Clamp(
                config.nitroRechargePerSecond * effects.NitroRechargeScale,
                0.01f, 1f);
            return config;
        }

        public static void ApplyPaintAndVisual(ArcadeCarController player)
        {
            if (player == null)
                return;
            // Performance upgrades must reach BOTH drive models: the
            // legacy config clone (CreateUpgradedConfig) and the
            // default authority adapter profile, which otherwise
            // ignores the config entirely.
            var adapter = player.HandlingAdapter;
            if (adapter != null && adapter.Profile != null)
            {
                var effects = CareerModesStore.Effects;
                adapter.Configure(adapter.Profile.WithGarageScales(
                    effects.AccelerationScale, effects.MaxSpeedScale,
                    effects.GripScale, effects.DriftGripScale,
                    effects.SteerScale, effects.NitroForceScale,
                    effects.NitroConsumptionScale,
                    effects.NitroRechargeScale));
            }
            var paint = CareerModesStore.SelectedPaint;
            var bodyColor = new Color(paint.BodyR, paint.BodyG, paint.BodyB);
            var accentColor = new Color(paint.AccentR, paint.AccentG, paint.AccentB);

            // All body LODs share one cloned set so paint never pops
            // back to the stock colour when the LODGroup steps down.
            // Submesh layout from MaterialLibrary.CarBodySet:
            // 0 paint, 1 dark, 2 glass, 3 accent, 4 headlamp, 5 tail,
            // 6 interior, 7 bright trim.
            Material[] clones = null;
            foreach (var lodName in new[] { "Body", "Body_LOD1", "Body_LOD2" })
            {
                var body = player.transform.Find("BodyVisual/" + lodName);
                var renderer = body != null ? body.GetComponent<MeshRenderer>() : null;
                if (renderer == null || renderer.sharedMaterials.Length == 0)
                    continue;
                if (clones == null)
                {
                    var materials = renderer.sharedMaterials;
                    clones = new Material[materials.Length];
                    for (var i = 0; i < materials.Length; i++)
                        clones[i] = materials[i] != null
                            ? new Material(materials[i])
                            : null;
                    SetMaterialColor(clones[0], bodyColor, 0.22f);
                    if (clones.Length > 3)
                        // Matches MaterialLibrary.CarAccentEmissive.
                        SetMaterialColor(clones[3], accentColor, 1.15f);
                }
                renderer.sharedMaterials = clones;
            }

            var underglow = player.transform.Find("Spirit Underglow");
            var light = underglow != null ? underglow.GetComponent<Light>() : null;
            if (light != null)
            {
                var visual = CareerModesStore.LevelOf(UpgradeTrack.Visual);
                light.color = accentColor;
                light.intensity = 5.2f + 1.2f * visual;
                light.range = 6.5f + 0.7f * visual;
            }
            Debug.Log(
                $"AFAREET_GARAGE_APPLIED paint={paint.Id} " +
                $"engine={CareerModesStore.LevelOf(UpgradeTrack.Engine)} " +
                $"tires={CareerModesStore.LevelOf(UpgradeTrack.Tires)} " +
                $"nitro={CareerModesStore.LevelOf(UpgradeTrack.Nitro)} " +
                $"visual={CareerModesStore.LevelOf(UpgradeTrack.Visual)} verified=false");
        }

        private static void SetMaterialColor(
            Material material, Color color, float emissionStrength)
        {
            if (material == null)
                return;
            material.color = color;
            if (material.HasProperty("_BaseColor"))
                material.SetColor("_BaseColor", color);
            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * emissionStrength);
            }
        }
    }
}
