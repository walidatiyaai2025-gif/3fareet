using UnityEngine;
using Afareet.Vehicle.Presentation;

namespace Afareet.Vehicle
{
    /// <summary>
    /// Exhaust heat detail only. 95% wave: the pink/cyan "spirit halo"
    /// discs (the huge glowing orbs at the tail in playtest screenshots),
    /// the cyan brow cubes, gold chin cube, intake cube and diffuser
    /// fang cubes are DELETED — fascia detail now lives in the sculpted
    /// ProceduralCarMeshBuilder mesh (dark exhaust tips, segmented light
    /// bar, diffuser) and the clearcoat/gold materials.
    ///
    /// What remains: two small additive heat glows seated inside the
    /// exhaust tip bores, alpha 0 off-nitro and policy-capped at 0.32
    /// on nitro (CarPresentationPolicy.ExhaustHeatAlpha). No standing
    /// glow, no per-frame allocation (cached property block).
    /// </summary>
    public sealed class HeroFasciaDetailPass : MonoBehaviour
    {
        private ArcadeCarController car;
        private MeshRenderer leftHeat;
        private MeshRenderer rightHeat;
        private MaterialPropertyBlock block;
        private float nitroBlend;
        private bool built;
        private float nextScan;

        private static readonly Color HeatColor = new Color(1f, 0.42f, 0.10f);
        private static Mesh quadMesh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<HeroFasciaDetailPass>() != null) return;
            var host = new GameObject("AFAREET HERO FASCIA DETAIL PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<HeroFasciaDetailPass>();
        }

        private void Update()
        {
            if (built && car == null)
                built = false; // hero destroyed on stage teardown
            if (!built)
            {
                if (Time.unscaledTime < nextScan) return;
                nextScan = Time.unscaledTime + 0.5f;
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero == null) return;
                car = hero.GetComponent<ArcadeCarController>();
                if (car == null) return;
                Build(hero.transform);
                built = true;
            }

            if (leftHeat == null || rightHeat == null || car == null) return;
            var active = car.NitroActive && car.NitroEnergy > 0f;
            nitroBlend = Mathf.MoveTowards(nitroBlend, active ? 1f : 0f,
                Time.deltaTime * (active ? 6f : 3f));
            var alpha = CarPresentationPolicy.ExhaustHeatAlpha(active, nitroBlend);
            SetHeat(leftHeat, alpha);
            SetHeat(rightHeat, alpha);
        }

        private void Build(Transform hero)
        {
            block = new MaterialPropertyBlock();
            var glow = CarPaintMaterialFactory.AdditiveGlow();
            if (glow == null) return; // shader missing: dark tips only
            // Seated in the quad-tip bores (tips at x=±0.44/±0.625,
            // y=0.315, face z=-2.28 in the body mesh).
            leftHeat = HeatQuad(hero, "Left Exhaust Heat", -0.53f, glow);
            rightHeat = HeatQuad(hero, "Right Exhaust Heat", 0.53f, glow);
            SetHeat(leftHeat, 0f);
            SetHeat(rightHeat, 0f);
        }

        private void SetHeat(MeshRenderer renderer, float alpha)
        {
            if (renderer == null) return;
            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", HeatColor * alpha);
            block.SetFloat("_Softness", 1.8f);
            renderer.SetPropertyBlock(block);
            renderer.enabled = alpha > 0.003f;
        }

        private static MeshRenderer HeatQuad(Transform parent, string name,
            float x, Material material)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = new Vector3(x, 0.315f, -2.295f);
            obj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            var size = CarPresentationPolicy.ExhaustTipGlowSize;
            obj.transform.localScale = new Vector3(size * 2.4f, size, 1f);
            obj.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            return renderer;
        }

        private static Mesh QuadMesh()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "AFAREET_EXHAUST_HEAT_QUAD" };
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
            };
            quadMesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(1f, 1f), new Vector2(0f, 1f),
            };
            quadMesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quadMesh.RecalculateBounds();
            return quadMesh;
        }
    }
}
