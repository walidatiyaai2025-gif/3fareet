using System.Collections.Generic;
using UnityEngine;

namespace Afareet.Vehicle.Presentation
{
    /// <summary>
    /// Boot/scanner for the car presentation layer + camera speed-line
    /// overlay. Self-installs like the other vehicle passes
    /// (RuntimeInitializeOnLoadMethod), so no scene/HUD/controller edits
    /// are needed to merge: hero always gets a rig + clearcoat paint,
    /// nearest rivals up to the tier budget. Re-scans twice a second so
    /// stage teardown/respawn is handled (rigs die with their car).
    ///
    /// Speed lines are one camera-parented quad with the procedural
    /// radial-streak shader (Resources/CarPresentationSpeedLines) —
    /// complements, and is alpha-capped below, the existing post-FX speed
    /// lines; reduced-motion and Low tier force it fully off.
    /// </summary>
    public sealed class CarPresentationPass : MonoBehaviour
    {
        private float nextScan;
        private MeshRenderer speedLines;
        private Material speedLineMaterial;
        private ArcadeCarController hero;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CarPresentationPass>() != null) return;
            var host = new GameObject("AFAREET CAR PRESENTATION PASS");
            DontDestroyOnLoad(host);
            host.AddComponent<CarPresentationPass>();
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + 0.5f;
                Scan();
            }
            UpdateSpeedLines();
        }

        private void Scan()
        {
            var tier = QualityTierBridge.VfxTier;
            var camera = Camera.main;
            var cars = FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None);
            var ranked = new List<ArcadeCarController>(cars);
            ranked.Sort((a, b) =>
            {
                var heroA = a.CompareTag("Player") ? 0 : 1;
                var heroB = b.CompareTag("Player") ? 0 : 1;
                if (heroA != heroB) return heroA - heroB;
                if (camera == null) return 0;
                var da = (a.transform.position - camera.transform.position).sqrMagnitude;
                var db = (b.transform.position - camera.transform.position).sqrMagnitude;
                return da.CompareTo(db);
            });

            var rivalBudget = CarPresentationPolicy.RivalRigBudget(tier);
            var rivalsServed = 0;
            hero = null;
            for (var i = 0; i < ranked.Count; i++)
            {
                var car = ranked[i];
                var isHero = car.CompareTag("Player");
                if (isHero) hero = car;
                else if (rivalsServed++ >= rivalBudget) continue;
                if (car.GetComponent<CarPresentationRig>() != null) continue;

                // Concept default: the stock hero (deep-violet factory
                // paint) gets the full target palette — concept paint,
                // gold accents/rims, gold spoiler line. An equipped or
                // rival livery keeps its own colours under the clearcoat.
                var existing = ReadExistingPaint(car.transform);
                var conceptHero = isHero &&
                    CarPresentationPolicy.IsDefaultHeroPaint(existing);
                var paint = conceptHero ? CarPresentationPolicy.HeroPaint : existing;
                CarPaintMaterialFactory.ApplyToCar(car.transform, paint, tier, conceptHero);
                var rig = car.gameObject.AddComponent<CarPresentationRig>();
                rig.Configure(isHero, tier,
                    conceptHero ? CarPresentationPolicy.GoldAccent
                    : isHero ? UnderglowSettings.CurrentColor : paint);
            }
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

        private void UpdateSpeedLines()
        {
            var camera = Camera.main;
            if (camera == null || hero == null)
            {
                if (speedLines != null) speedLines.enabled = false;
                return;
            }
            var reducedMotion = PlayerPrefs.GetInt("afareet.camera.reduced_motion", 0) == 1;
            var alpha = CarPresentationPolicy.SpeedLineAlpha(
                hero.SpeedKph, hero.NitroActive, QualityTierBridge.VfxTier, reducedMotion);
            if (alpha <= 0.003f)
            {
                if (speedLines != null) speedLines.enabled = false;
                return;
            }
            if (speedLines == null && !BuildSpeedLines(camera)) return;
            if (speedLines.transform.parent != camera.transform)
                speedLines.transform.SetParent(camera.transform, false);

            // Size the quad to the frustum at its distance so streaks hug
            // the screen edges at any FOV (nitro FOV punch included).
            const float distance = 1.1f;
            var height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            speedLines.transform.localPosition = new Vector3(0f, 0f, distance);
            speedLines.transform.localRotation = Quaternion.identity;
            speedLines.transform.localScale = new Vector3(height * camera.aspect, height, 1f);
            speedLines.enabled = true;
            speedLineMaterial.SetFloat("_Alpha", alpha);
            speedLineMaterial.SetFloat("_Scroll",
                CarPresentationPolicy.SpeedLineScroll(hero.SpeedKph));
        }

        private bool BuildSpeedLines(Camera camera)
        {
            var shader = Resources.Load<Shader>("CarPresentationSpeedLines");
            if (shader == null) return false;
            speedLineMaterial = new Material(shader) { name = "AFAREET_SPEED_LINES" };
            speedLineMaterial.renderQueue = 3200;
            var obj = new GameObject("Presentation Speed Lines");
            obj.transform.SetParent(camera.transform, false);
            var mesh = new Mesh { name = "AFAREET_SPEED_LINE_QUAD" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f),
            };
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            speedLines = obj.AddComponent<MeshRenderer>();
            speedLines.sharedMaterial = speedLineMaterial;
            speedLines.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            speedLines.receiveShadows = false;
            return true;
        }
    }
}
