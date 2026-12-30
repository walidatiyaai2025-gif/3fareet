using Afareet.Rendering.NeonNight;
using UnityEngine;

namespace Afareet.Vehicle.Presentation
{
    /// <summary>
    /// Per-car presentation rig: neon underglow ground pool, full-width
    /// taillight bar + spoiler edge light (rear readability from chase cam
    /// without touching the car mesh), brake halo brightening, reverse
    /// lamp, layered nitro exhaust flames, and — only when the existing
    /// HeadlightGlowPass has not claimed this car — headlight glow sprites
    /// + volumetric cones. Paint/rim/tire materials are swapped via
    /// CarPaintMaterialFactory by the pass.
    ///
    /// Lamp/exhaust anchor constants follow CarFactory's hero contract
    /// (lamps ±0.56, 0.62, 2.25); rear anchors are tunable here if the
    /// defect-fix wave reshapes the rear fascia/spoiler.
    /// All glow quads/cones use the additive textured glow material
    /// (soft sprite bound) — no untextured grey squares.
    /// </summary>
    public sealed class CarPresentationRig : MonoBehaviour
    {
        // Tunable anchors (local space, +Z forward).
        public static readonly Vector3 TailBarPosition = new Vector3(0f, 0.795f, -2.165f); // on the mesh bar
        public static readonly Vector3 SpoilerEdgePosition = new Vector3(0f, 1.185f, -2.185f); // wing trailing edge
        public static readonly Vector3 ReverseLampPosition = new Vector3(0f, 0.52f, -2.26f);
        public static readonly Vector3 ExhaustLeft = new Vector3(-0.53f, 0.315f, -2.30f); // between quad tips
        public static readonly Vector3 ExhaustRight = new Vector3(0.53f, 0.315f, -2.30f);

        private ArcadeCarController car;
        private bool isHero;
        private int tier = CarPresentationPolicy.TierMid;
        private Color accent = CarPresentationPolicy.HeroUnderglow;

        private MeshRenderer underglow;
        private MeshRenderer brakeGlow;
        private MeshRenderer reverseGlow;
        private Material tailBarMaterial;
        private Material spoilerMaterial;
        private Transform[] flameCores;
        private Transform[] flameShells;
        private GameObject ownHeadlights;
        private float headlightCheckAt;
        private float flameEnvelope;
        private float groundY;
        private float nextGroundProbe;
        private MaterialPropertyBlock block;

        private static Mesh quadMesh;
        private static Mesh coneMesh;

        public void Configure(bool hero, int qualityTier, Color accentColor)
        {
            isHero = hero;
            tier = CarPresentationPolicy.ClampTier(qualityTier);
            accent = accentColor;
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            block = new MaterialPropertyBlock();
        }

        // Build in Start, not Awake: the pass calls Configure() right after
        // AddComponent (which fires Awake immediately), so tier/accent are
        // only correct by Start.
        private void Start() => Build();

        private void Build()
        {
            var glow = CarPaintMaterialFactory.AdditiveGlow();
            if (glow == null) return; // shader missing: keep stock look, never magenta

            // Underglow ground pool: flat additive quad under the car,
            // sized from policy (concept spill for the hero), shifted
            // slightly rearward so the pool trails the bumper on wet road.
            var pool = CarPresentationPolicy.UnderglowPoolSize(isHero);
            underglow = CreateQuad("Presentation Underglow", transform,
                new Vector3(0f, 0.04f, -0.3f), new Vector3(pool.x, pool.y, 1f),
                Quaternion.Euler(90f, 0f, 0f), glow);
            // High softness = feathered edge; intensity is policy-capped
            // (0.55 base) so the pool reads as wet-road light spill.
            underglow.GetPropertyBlock(block);
            block.SetFloat("_Softness", 2.2f); // soft pool, not a neon blob
            underglow.SetPropertyBlock(block);
            groundY = transform.position.y;

            // Full-width taillight bar + spoiler edge light: thin emissive
            // boxes that give the rear a readable silhouette line.
            tailBarMaterial = EmissiveMaterial(new Color(1f, 0.06f, 0.1f));
            CreateBox("Presentation Taillight Bar", TailBarPosition,
                new Vector3(1.56f, 0.095f, 0.03f), tailBarMaterial);
            spoilerMaterial = EmissiveMaterial(accent);
            CreateBox("Presentation Spoiler Edge Light", SpoilerEdgePosition,
                new Vector3(1.84f, 0.018f, 0.025f), spoilerMaterial);

            // Brake halo + reverse lamp (rear-facing glow quads).
            brakeGlow = CreateQuad("Presentation Brake Glow", transform,
                TailBarPosition + new Vector3(0f, 0f, -0.06f),
                new Vector3(1.7f, 0.38f, 1f), Quaternion.Euler(0f, 180f, 0f), glow);
            reverseGlow = CreateQuad("Presentation Reverse Light", transform,
                ReverseLampPosition, new Vector3(0.7f, 0.4f, 1f),
                Quaternion.Euler(0f, 180f, 0f), glow);

            // Layered exhaust flames: blue-white core, orange shell.
            var layers = CarPresentationPolicy.ExhaustLayers(tier);
            flameCores = new Transform[2];
            flameShells = new Transform[layers > 1 ? 2 : 0];
            var tips = new[] { ExhaustLeft, ExhaustRight };
            for (var i = 0; i < 2; i++)
            {
                // Small cones inside the tip bore; nitro-only (envelope
                // is 0 off-nitro). No standing glow orbs at the exhaust.
                flameCores[i] = CreateFlameCone("Presentation Exhaust Core", tips[i],
                    0.045f, glow, CarPresentationPolicy.ExhaustFlameColor(0f));
                if (layers > 1)
                    flameShells[i] = CreateFlameCone("Presentation Exhaust Shell", tips[i],
                        0.075f, glow, CarPresentationPolicy.ExhaustFlameColor(1f));
            }

            // Headlight hookup is deferred: HeadlightGlowPass auto-boots and
            // usually claims the car within ~0.5 s. Only build our own
            // glow sprites + volumetric cones if it has not.
            headlightCheckAt = Time.unscaledTime + 1.2f;
        }

        private void Update()
        {
            if (car == null || underglow == null) return;
            var reducedMotion = PlayerPrefs.GetInt("afareet.camera.reduced_motion", 0) == 1;
            var braking = CarPresentationPolicy.IsBraking(
                car.CurrentBrakeInput, car.SpeedKph, car.CurrentThrottleInput);

            // Underglow: hero colour is the persisted player choice;
            // with no saved choice it follows the per-stage neon
            // underglow (the _NeonNightUnderglow* globals' source —
            // violet corniche, cyan downtown, gold Giza). Rivals use
            // their accent. Stage intensity scales the pool for all.
            ProbeGround();
            var neon = NeonNightBootstrap.Current;
            var glowColor = isHero && UnderglowSettings.Enabled
                ? UnderglowSettings.HasSavedChoice
                    ? UnderglowSettings.CurrentColor
                    : new Color(neon.UnderglowR, neon.UnderglowG,
                        neon.UnderglowB)
                : accent;
            var height = transform.position.y - groundY;
            var intensity = (isHero && !UnderglowSettings.Enabled)
                ? 0f
                : CarPresentationPolicy.UnderglowIntensity(Time.time, tier, reducedMotion)
                  * CarPresentationPolicy.UnderglowHeightFade(height)
                  * CarPresentationPolicy.UnderglowCarScale(isHero)
                  * neon.UnderglowIntensity;
            SetGlowColor(underglow, glowColor * intensity);
            var rearShift = transform.forward * -0.3f;
            underglow.transform.position = new Vector3(
                transform.position.x + rearShift.x, groundY + 0.04f,
                transform.position.z + rearShift.z);
            underglow.transform.rotation =
                Quaternion.Euler(0f, transform.eulerAngles.y, 0f) * Quaternion.Euler(90f, 0f, 0f);

            // Rear readability.
            if (tailBarMaterial != null)
                tailBarMaterial.SetColor("_EmissionColor",
                    new Color(1f, 0.06f, 0.1f) * CarPresentationPolicy.TaillightIntensity(braking));
            if (spoilerMaterial != null)
                spoilerMaterial.SetColor("_EmissionColor",
                    accent * CarPresentationPolicy.SpoilerEdgeIntensity(braking));
            SetGlowColor(brakeGlow, new Color(1f, 0.1f, 0.12f) *
                CarPresentationPolicy.BrakeGlowAlpha(braking));
            SetGlowColor(reverseGlow, new Color(0.9f, 0.95f, 1f) *
                CarPresentationPolicy.ReverseLightAlpha(car.SpeedKph, car.CurrentThrottleInput));

            UpdateFlames(reducedMotion);
            UpdateHeadlightHookup();
        }

        private void UpdateFlames(bool reducedMotion)
        {
            var target = CarPresentationPolicy.ExhaustFlameScale(car.NitroActive, car.SpeedKph);
            var rate = target > flameEnvelope ? 14f : 6f; // fast attack, afterglow decay
            flameEnvelope = Mathf.MoveTowards(flameEnvelope, target, rate * Time.deltaTime);
            var flicker = reducedMotion
                ? 1f
                : 1f + 0.08f * Mathf.Sin(Time.time * 47f) + 0.05f * Mathf.Sin(Time.time * 83f + 1.7f);
            var length = flameEnvelope * flicker;
            ApplyFlame(flameCores, length);
            ApplyFlame(flameShells, length * 1.1f);
        }

        private void ApplyFlame(Transform[] cones, float length)
        {
            if (cones == null) return;
            foreach (var cone in cones)
            {
                if (cone == null) continue;
                cone.gameObject.SetActive(length > 0.02f);
                var width = cone.localScale.x; // baked at build; only length animates
                cone.localScale = new Vector3(width, width, Mathf.Max(0.001f, length));
            }
        }

        private void UpdateHeadlightHookup()
        {
            if (ownHeadlights != null)
            {
                // Existing pass claimed the car after all: retire ours.
                if (GetComponent<VehicleHeadlightGlow>() != null)
                {
                    Destroy(ownHeadlights);
                    ownHeadlights = null;
                }
                return;
            }
            if (Time.unscaledTime < headlightCheckAt) return;
            headlightCheckAt = float.PositiveInfinity;
            if (GetComponent<VehicleHeadlightGlow>() != null) return; // pass owns it
            if (!CarPresentationPolicy.ConesAllowed(tier, isHero)) return;

            var coneMaterial = VfxMaterials.LightCone();
            var glowMaterial = VfxMaterials.GlowSprite();
            if (coneMaterial == null || glowMaterial == null) return;
            ownHeadlights = new GameObject("Presentation Headlights");
            ownHeadlights.transform.SetParent(transform, false);
            var lamp = new Color(0.82f, 0.92f, 1f);
            foreach (var side in new[] { -0.56f, 0.56f })
            {
                var cone = new GameObject("Presentation Headlight Cone");
                cone.transform.SetParent(ownHeadlights.transform, false);
                cone.transform.localPosition = new Vector3(side, 0.62f, 2.25f);
                // Cone mesh already jets along +Z; scale z is beam length.
                cone.transform.localRotation = Quaternion.identity;
                cone.transform.localScale = new Vector3(1.5f, 1.5f, 7f);
                var coneRenderer = cone.AddComponent<MeshRenderer>();
                cone.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
                coneRenderer.sharedMaterial = coneMaterial;
                coneRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                SetGlowColor(coneRenderer, lamp * 0.25f);

                var halo = CreateQuad("Presentation Headlight Glow", ownHeadlights.transform,
                    new Vector3(side, 0.62f, 2.34f), new Vector3(0.55f, 0.55f, 1f),
                    Quaternion.identity, glowMaterial);
                SetGlowColor(halo, lamp * 0.35f);
            }
        }

        private void ProbeGround()
        {
            if (Time.unscaledTime < nextGroundProbe) return;
            nextGroundProbe = Time.unscaledTime + 0.2f;
            var origin = transform.position + Vector3.up * 1.5f;
            if (Physics.Raycast(origin, Vector3.down, out var hit, 6f,
                    ~0, QueryTriggerInteraction.Ignore) &&
                !hit.transform.IsChildOf(transform))
                groundY = hit.point.y;
            else
                groundY = transform.position.y - 0.35f;
        }

        private void SetGlowColor(MeshRenderer renderer, Color color)
        {
            if (renderer == null) return;
            renderer.GetPropertyBlock(block);
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
            renderer.enabled = color.maxColorComponent > 0.003f;
        }

        private Material EmissiveMaterial(Color color)
        {
            // Own Resources paint shader (never stripped, unlike a bare
            // Shader.Find("Standard")); black albedo + HDR emission.
            var shader = CarPaintMaterialFactory.PaintShader;
            if (shader == null) return null;
            var material = new Material(shader) { name = "AFAREET_PRESENTATION_EMISSIVE" };
            material.SetColor("_Color", Color.black);
            material.SetFloat("_VertexColorStrength", 0f);
            material.SetFloat("_EnvReflection", 0f);
            material.SetColor("_EmissionColor", color);
            return material;
        }

        private MeshRenderer CreateQuad(string name, Transform parent, Vector3 localPosition,
            Vector3 scale, Quaternion localRotation, Material material)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = localRotation;
            obj.transform.localScale = scale;
            obj.AddComponent<MeshFilter>().sharedMesh = QuadMesh();
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void CreateBox(string name, Vector3 localPosition, Vector3 scale, Material material)
        {
            if (material == null) return;
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            Destroy(obj.GetComponent<Collider>());
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localScale = scale;
            var renderer = obj.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private Transform CreateFlameCone(string name, Vector3 tip, float radius,
            Material material, Color color)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(transform, false);
            obj.transform.localPosition = tip;
            // Cone mesh points +Z with base at origin; flame jets backwards.
            obj.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            obj.transform.localScale = new Vector3(radius, radius, 0.001f);
            obj.AddComponent<MeshFilter>().sharedMesh = ConeMesh();
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            SetGlowColor(renderer, color * 0.9f);
            obj.SetActive(false);
            return obj.transform;
        }

        /// <summary>Unit quad in XY, centred, UV 0..1 (soft-sprite friendly).</summary>
        private static Mesh QuadMesh()
        {
            if (quadMesh != null) return quadMesh;
            quadMesh = new Mesh { name = "AFAREET_PRESENTATION_QUAD" };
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

        /// <summary>Open cone, base radius 1 at z=0 tapering to a point at
        /// z=1, UV v along length so the soft sprite feathers the tip.</summary>
        private static Mesh ConeMesh()
        {
            if (coneMesh != null) return coneMesh;
            const int segments = 14;
            var vertices = new Vector3[segments + 1];
            var uvs = new Vector2[segments + 1];
            for (var i = 0; i < segments; i++)
            {
                var angle = i / (float)segments * Mathf.PI * 2f;
                vertices[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                uvs[i] = new Vector2(i / (float)segments, 0f);
            }
            vertices[segments] = new Vector3(0f, 0f, 1f);
            uvs[segments] = new Vector2(0.5f, 1f);
            var triangles = new int[segments * 3];
            for (var i = 0; i < segments; i++)
            {
                triangles[i * 3] = i;
                triangles[i * 3 + 1] = segments;
                triangles[i * 3 + 2] = (i + 1) % segments;
            }
            coneMesh = new Mesh { name = "AFAREET_PRESENTATION_CONE" };
            coneMesh.vertices = vertices;
            coneMesh.uv = uvs;
            coneMesh.triangles = triangles;
            coneMesh.RecalculateBounds();
            return coneMesh;
        }
    }
}
