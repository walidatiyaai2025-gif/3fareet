using System.Collections.Generic;
using Afareet.World;
using UnityEngine;
using UnityEngine.Rendering;

namespace Afareet.Vehicle
{
    /// <summary>
    /// G95 rival visual installer. Authored production prefabs still win
    /// when present and valid; otherwise EVERY build (not just Editor /
    /// trial APK) gets the sculpted concept rival immediately: lofted
    /// hero-tier body (taper, haunches, glasshouse) from the shared
    /// procedural builder, glossy per-variant livery with clearcoat
    /// paint, full-width front/rear light bars, accent stripes, spoiler,
    /// proper tire+rim wheels (no emissive star hubs) and a soft
    /// underglow pool. Previously a missing prefab hid every renderer
    /// in player builds and the fallback kept muted paint + emissive
    /// wheel accents — the boxy slab with yellow star wheels.
    ///
    /// Perf: body/wheel/overlay/underglow meshes and all materials are
    /// cached and shared across rivals; the overlay joins LOD0/LOD1 of
    /// the car's existing LODGroup only; the scan allocates nothing
    /// once the grid is dressed.
    /// </summary>
    public sealed class RivalVariantPass : MonoBehaviour
    {
        public const string OverlayName = "Rival G95 Concept Visual";
        public const string UnderglowName = "Rival G95 Underglow Pool";

        private const int SubAccent = 0;
        private const int SubHeadlight = 1;
        private const int SubTaillight = 2;
        private const int SubDark = 3;
        private const int OverlaySubmeshCount = 4;

        private static readonly Mesh[] OverlayCache =
            new Mesh[RivalProductionPolicy.VariantCount];
        private static readonly Material[][] OverlayMaterials =
            new Material[RivalProductionPolicy.VariantCount][];
        private static Mesh underglowMesh;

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
                EnsureInstalled(rival, i);
                processed[i] = true;
                processedRivals[i] = rival;
                ready++;
            }
            built = ready == RivalProductionPolicy.VariantCount;
            if (built) Debug.Log("AFAREET_G95_RIVAL_PASS_COMPLETE variants=3");
        }

        /// <summary>
        /// Dress one rival now (AiRacer.Configure calls this at spawn so
        /// the first rendered frame is already the concept car; the scan
        /// above is only a backstop). Idempotent per rival instance.
        /// </summary>
        public static void EnsureInstalled(GameObject rival, int index)
        {
            if (rival == null) return;
            var variant = RivalProductionPolicy.NormalizeVariant(index);
            if (rival.transform.Find(UnderglowName) != null) return;

            var accent = RivalProductionPolicy.AccentForVariant(variant);
            var path = RivalProductionPolicy.ResourcePath(variant);
            var prefab = Resources.Load<GameObject>(path);
            var reason = "missing-production-prefab";
            if (prefab != null &&
                RivalProductionPolicy.ValidateProductionPrefab(prefab, variant, out reason))
            {
                InstallAuthored(rival, variant, prefab, path, accent);
                return;
            }
            InstallSculpted(rival, variant, accent);
            Debug.Log(
                $"AFAREET_G95_RIVAL_SCULPTED_ACTIVE variant={variant + 1} " +
                $"reason={reason} production=false lightBars=true underglow=true");
        }

        private static void InstallAuthored(
            GameObject rival, int variant, GameObject prefab, string path, Color accent)
        {
            var primitiveRenderers = rival.GetComponentsInChildren<MeshRenderer>(true);
            var lodGroup = rival.GetComponent<LODGroup>();
            if (lodGroup != null) lodGroup.enabled = false;
            foreach (var renderer in primitiveRenderers) renderer.enabled = false;

            var metadata = prefab.GetComponent<RivalProductionAssetMetadata>();
            var instance = Instantiate(prefab, rival.transform, false);
            instance.name = "Rival Authored Production Visual";
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            InstallUnderglow(rival.transform, accent);
            Debug.Log(
                $"AFAREET_UART004_AUTHORED_RIVAL_ACTIVE variant={variant + 1} " +
                $"source={metadata.SourceAssetId} version={metadata.AssetVersion} " +
                $"fingerprint={metadata.SourceFingerprint} path={path} " +
                $"hiddenBlockoutRenderers={primitiveRenderers.Length} physicsRootPreserved=true");
        }

        private static void InstallSculpted(GameObject rival, int variant, Color accent)
        {
            var paint = RivalProductionPolicy.PaintForVariant(variant);
            var style = (ProceduralCarMeshBuilder.CarStyle)
                RivalProductionPolicy.StyleIndexForVariant(variant);
            var bodyMaterials = MaterialLibrary.CarBodySet(
                paint, accent, false, ProceduralCarMeshBuilder.BodySubmeshCount);
            // Proper wheels: tire / rim / brake steel. The builder's
            // accent slot is remapped to rim metal so spokes can never
            // glow as a coloured star again.
            var wheelMaterials = new[]
            {
                MaterialLibrary.CarTire(),
                MaterialLibrary.CarRim(false),
                MaterialLibrary.CarRim(false),
                MaterialLibrary.CarBrakeSteel(),
            };

            Transform bodyVisual = null;
            foreach (var renderer in rival.GetComponentsInChildren<MeshRenderer>(true))
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter == null) continue;
                var name = renderer.gameObject.name;
                if (name == "Body" || name == "Body_LOD1" || name == "Body_LOD2")
                {
                    var lod = name == "Body" ? 0 : name == "Body_LOD1" ? 1 : 2;
                    filter.sharedMesh = ProceduralCarMeshBuilder.BodyMesh(
                        style, (ProceduralCarMeshBuilder.CarLod)lod);
                    renderer.sharedMaterials = bodyMaterials;
                    renderer.enabled = true;
                    bodyVisual = renderer.transform.parent;
                }
                else if (name == "Wheel" || name == "Wheel_LOD1" || name == "Wheel_LOD2")
                {
                    var lod = name == "Wheel" ? 0 : name == "Wheel_LOD1" ? 1 : 2;
                    filter.sharedMesh = ProceduralCarMeshBuilder.WheelMesh(
                        (ProceduralCarMeshBuilder.CarLod)lod);
                    renderer.sharedMaterials = wheelMaterials;
                    renderer.enabled = true;
                }
            }

            var overlay = new GameObject(OverlayName);
            overlay.transform.SetParent(
                bodyVisual != null ? bodyVisual : rival.transform, false);
            overlay.AddComponent<MeshFilter>().sharedMesh = OverlayMesh(variant);
            var overlayRenderer = overlay.AddComponent<MeshRenderer>();
            overlayRenderer.sharedMaterials = OverlayMaterialSet(variant, accent);
            overlayRenderer.shadowCastingMode = ShadowCastingMode.Off;
            overlayRenderer.receiveShadows = false;

            var lodGroup = rival.GetComponent<LODGroup>();
            if (lodGroup != null)
            {
                lodGroup.enabled = true;
                var lods = lodGroup.GetLODs();
                for (var lod = 0; lod < lods.Length && lod < 2; lod++)
                {
                    var renderers = new List<Renderer>(lods[lod].renderers)
                    {
                        overlayRenderer
                    };
                    lods[lod] = new LOD(lods[lod].screenRelativeTransitionHeight,
                        renderers.ToArray());
                }
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();
            }

            InstallUnderglow(rival.transform, accent);
            RetintTrails(rival.transform, accent);
        }

        private static void InstallUnderglow(Transform rival, Color accent)
        {
            var pool = new GameObject(UnderglowName);
            pool.transform.SetParent(rival, false);
            pool.transform.localPosition = new Vector3(0f, .04f, 0f);
            pool.AddComponent<MeshFilter>().sharedMesh = UnderglowMesh();
            var renderer = pool.AddComponent<MeshRenderer>();
            // Faint: rivals also get a CarPresentationRig pool, so this
            // pool + that pool + the point light stacked into a neon blob.
            var glow = Color.Lerp(accent, Color.white, .25f);
            glow.a = .22f;
            renderer.sharedMaterial = RuntimeMaterials.Trail(glow);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var lightTransform = rival.Find("Spirit Underglow");
            var light = lightTransform != null
                ? lightTransform.GetComponent<Light>() : null;
            if (light != null)
            {
                light.color = accent;
                light.range = 3.2f;
                light.intensity = 1.0f;
                light.renderMode = LightRenderMode.ForceVertex;
            }
        }

        private static void RetintTrails(Transform rival, Color accent)
        {
            // Defect fix: this re-saturated rival trails to alpha 1 in
            // both material and vertex colour. Keep them short, narrow,
            // desaturated and faint (policy rival caps); white material
            // so alpha is applied once by the additive trail shader.
            var tint = Color.Lerp(accent, Color.white, .30f);
            tint.a = Presentation.CarPresentationPolicy.RivalTrailAlpha;
            foreach (var trail in rival.GetComponentsInChildren<TrailRenderer>(true))
            {
                trail.material = RuntimeMaterials.Trail(Color.white);
                trail.startColor = tint;
                trail.endColor = new Color(tint.r, tint.g, tint.b, 0f);
                trail.time = Presentation.CarPresentationPolicy.RivalTrailTime;
                trail.startWidth = Presentation.CarPresentationPolicy.RivalTrailWidth;
                trail.endWidth = 0f;
            }
        }

        private static Material[] OverlayMaterialSet(int variant, Color accent)
        {
            var cached = OverlayMaterials[variant];
            if (cached != null) return cached;
            cached = new[]
            {
                MaterialLibrary.CarAccentEmissive(accent),
                MaterialLibrary.CarHeadlight(),
                MaterialLibrary.CarTaillight(),
                MaterialLibrary.CarDarkTrim(),
            };
            OverlayMaterials[variant] = cached;
            return cached;
        }

        private static Mesh OverlayMesh(int variant)
        {
            var cached = OverlayCache[variant];
            if (cached != null) return cached;
            var b = new OverlayBuilder();
            var muscle = variant == 1;
            var roofY = muscle ? 1.385f : 1.335f;

            // Full-width front light bar, wrap-around ends, splitter.
            b.Box(SubHeadlight, new Vector3(0f, .63f, 2.14f),
                new Vector3(1.28f, .07f, .06f), Vector3.zero);
            for (var side = -1; side <= 1; side += 2)
            {
                b.Box(SubHeadlight, new Vector3(side * .76f, .63f, 2.06f),
                    new Vector3(.44f, .07f, .06f), new Vector3(0f, side * -30f, 0f));
                b.Box(SubAccent, new Vector3(side * .97f, .99f, .58f),
                    new Vector3(.10f, .09f, .20f), Vector3.zero);
                b.Box(SubAccent, new Vector3(side * .945f, .33f, -.10f),
                    new Vector3(.03f, .06f, 2.55f), Vector3.zero);
                b.Box(SubAccent, new Vector3(side * .935f, .60f, -.55f),
                    new Vector3(.03f, .07f, 1.45f), new Vector3(-9f, 0f, 0f));
                b.Box(SubAccent, new Vector3(side * .23f, .845f, 1.42f),
                    new Vector3(.13f, .02f, 1.10f), new Vector3(5f, 0f, 0f));
            }
            b.Box(SubDark, new Vector3(0f, .19f, 2.10f),
                new Vector3(1.72f, .06f, .30f), Vector3.zero);
            b.Box(SubAccent, new Vector3(0f, .26f, 2.16f),
                new Vector3(1.56f, .045f, .06f), Vector3.zero);

            // Full-width rear light bar + diffuser accent/fins.
            b.Box(SubTaillight, new Vector3(0f, .81f, -2.155f),
                new Vector3(1.40f, .08f, .06f), Vector3.zero);
            for (var side = -1; side <= 1; side += 2)
                b.Box(SubTaillight, new Vector3(side * .80f, .81f, -2.09f),
                    new Vector3(.36f, .08f, .06f), new Vector3(0f, side * 30f, 0f));
            b.Box(SubAccent, new Vector3(0f, .35f, -2.16f),
                new Vector3(1.42f, .05f, .06f), Vector3.zero);
            for (var fin = -1; fin <= 1; fin++)
                b.Box(SubDark, new Vector3(fin * .42f, .24f, -2.12f),
                    new Vector3(.04f, .20f, .22f), Vector3.zero);

            b.Box(SubAccent, new Vector3(0f, roofY, -.32f),
                new Vector3(.34f, .02f, 1.25f), Vector3.zero);

            if (muscle)
            {
                b.Box(SubDark, new Vector3(0f, 1.03f, -2.06f),
                    new Vector3(1.72f, .06f, .34f), new Vector3(14f, 0f, 0f));
                b.Box(SubAccent, new Vector3(0f, 1.07f, -2.20f),
                    new Vector3(1.72f, .035f, .06f), new Vector3(14f, 0f, 0f));
            }
            else
            {
                b.Box(SubDark, new Vector3(0f, 1.19f, -2.02f),
                    new Vector3(1.78f, .05f, .34f), new Vector3(10f, 0f, 0f));
                b.Box(SubAccent, new Vector3(0f, 1.16f, -2.19f),
                    new Vector3(1.78f, .03f, .05f), new Vector3(10f, 0f, 0f));
                for (var side = -1; side <= 1; side += 2)
                {
                    b.Box(SubDark, new Vector3(side * .89f, 1.13f, -2.02f),
                        new Vector3(.04f, .22f, .42f), Vector3.zero);
                    b.Box(SubDark, new Vector3(side * .45f, 1.03f, -1.96f),
                        new Vector3(.07f, .28f, .10f), Vector3.zero);
                }
            }

            var mesh = b.ToMesh($"AFAREET_RIVAL_G95_OVERLAY_{variant}");
            OverlayCache[variant] = mesh;
            return mesh;
        }

        /// <summary>Soft elliptical glow pool, alpha fading to the rim,
        /// shared by every rival (tinted per variant by material).</summary>
        private static Mesh UnderglowMesh()
        {
            if (underglowMesh != null) return underglowMesh;
            const int segments = 24;
            const int rings = 3;
            var vertices = new List<Vector3> { Vector3.zero };
            var colors = new List<Color> { new Color(1f, 1f, 1f, .8f) };
            var uvs = new List<Vector2> { new Vector2(.5f, .5f) };
            var triangles = new List<int>();
            for (var ring = 1; ring <= rings; ring++)
            {
                var t = ring / (float)rings;
                var alpha = .8f * (1f - t) * (1f - t);
                for (var i = 0; i < segments; i++)
                {
                    var a = i / (float)segments * Mathf.PI * 2f;
                    vertices.Add(new Vector3(
                        Mathf.Cos(a) * 1.30f * t, 0f, Mathf.Sin(a) * 2.50f * t));
                    colors.Add(new Color(1f, 1f, 1f, alpha));
                    uvs.Add(new Vector2(.5f + Mathf.Cos(a) * .5f * t,
                        .5f + Mathf.Sin(a) * .5f * t));
                }
            }
            for (var i = 0; i < segments; i++)
            {
                var next = (i + 1) % segments;
                triangles.Add(0); triangles.Add(1 + next); triangles.Add(1 + i);
            }
            for (var ring = 0; ring < rings - 1; ring++)
            {
                var inner = 1 + ring * segments;
                var outer = inner + segments;
                for (var i = 0; i < segments; i++)
                {
                    var next = (i + 1) % segments;
                    triangles.Add(inner + i); triangles.Add(outer + next);
                    triangles.Add(outer + i);
                    triangles.Add(inner + i); triangles.Add(inner + next);
                    triangles.Add(outer + next);
                }
            }
            underglowMesh = new Mesh { name = "AFAREET_RIVAL_G95_UNDERGLOW" };
            underglowMesh.SetVertices(vertices);
            underglowMesh.SetColors(colors);
            underglowMesh.SetUVs(0, uvs);
            underglowMesh.SetTriangles(triangles, 0);
            underglowMesh.RecalculateBounds();
            return underglowMesh;
        }

        private sealed class OverlayBuilder
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<Vector3> normals = new();
            private readonly List<Color> colors = new();
            private readonly List<Vector2> uvs = new();
            private readonly List<int>[] triangles = new List<int>[OverlaySubmeshCount];

            public OverlayBuilder()
            {
                for (var i = 0; i < OverlaySubmeshCount; i++)
                    triangles[i] = new List<int>();
            }

            public void Box(int submesh, Vector3 center, Vector3 size, Vector3 euler)
            {
                var rotation = Quaternion.Euler(euler);
                var h = size * .5f;
                Face(submesh, center, rotation, new Vector3(0, 0, 1),
                    new Vector3(-h.x, -h.y, h.z), new Vector3(h.x, -h.y, h.z),
                    new Vector3(h.x, h.y, h.z), new Vector3(-h.x, h.y, h.z));
                Face(submesh, center, rotation, new Vector3(0, 0, -1),
                    new Vector3(h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, -h.z),
                    new Vector3(-h.x, h.y, -h.z), new Vector3(h.x, h.y, -h.z));
                Face(submesh, center, rotation, new Vector3(1, 0, 0),
                    new Vector3(h.x, -h.y, h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(h.x, h.y, h.z));
                Face(submesh, center, rotation, new Vector3(-1, 0, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(-h.x, -h.y, h.z),
                    new Vector3(-h.x, h.y, h.z), new Vector3(-h.x, h.y, -h.z));
                Face(submesh, center, rotation, new Vector3(0, 1, 0),
                    new Vector3(-h.x, h.y, h.z), new Vector3(h.x, h.y, h.z),
                    new Vector3(h.x, h.y, -h.z), new Vector3(-h.x, h.y, -h.z));
                Face(submesh, center, rotation, new Vector3(0, -1, 0),
                    new Vector3(-h.x, -h.y, -h.z), new Vector3(h.x, -h.y, -h.z),
                    new Vector3(h.x, -h.y, h.z), new Vector3(-h.x, -h.y, h.z));
            }

            private void Face(int submesh, Vector3 center, Quaternion rotation,
                Vector3 normal, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var start = vertices.Count;
                Add(center + rotation * a, rotation * normal);
                Add(center + rotation * b, rotation * normal);
                Add(center + rotation * c, rotation * normal);
                Add(center + rotation * d, rotation * normal);
                var tris = triangles[submesh];
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            private void Add(Vector3 vertex, Vector3 normal)
            {
                vertices.Add(vertex);
                normals.Add(normal);
                colors.Add(Color.white);
                uvs.Add(new Vector2(vertex.x * .25f + .5f, vertex.z * .12f + .5f));
            }

            public Mesh ToMesh(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.SetColors(colors);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = OverlaySubmeshCount;
                for (var i = 0; i < OverlaySubmeshCount; i++)
                    mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
