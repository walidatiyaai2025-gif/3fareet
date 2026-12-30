using UnityEngine;

namespace Afareet.World
{
    public sealed class CairoSkylineSilhouettePass : MonoBehaviour
    {
        private bool built;
        private Transform builtForAnchor;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CairoSkylineSilhouettePass>() != null) return;
            var host = new GameObject("CAIRO SKYLINE SILHOUETTES");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<CairoSkylineSilhouettePass>();
        }

        private void Update()
        {
            if (built && builtForAnchor != null) return;
            built = false;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var a = Waypoint(9);
            var b = Waypoint(33);
            var c = Waypoint(57);
            if (a == null || b == null || c == null) return;

            // G95: near-black teal-violet silhouettes so towers read
            // against the orange horizon/fog, with HDR accent crowns
            // and warm window strips that bloom (concept skyline).
            var dark = RuntimeMaterials.Lit(new Color(.035f, .05f, .10f), .05f, .2f);
            var purple = RuntimeMaterials.Lit(new Color(.55f, .05f, 1f), .08f, .65f, 2.4f);
            var cyan = RuntimeMaterials.Lit(new Color(.02f, .75f, 1f), .08f, .65f, 2.1f);
            var windows = RuntimeMaterials.Lit(new Color(1f, .72f, .38f), .05f, .5f, 1.6f);
            var palmDark = RuntimeMaterials.Lit(new Color(.02f, .045f, .05f), .05f, .3f);

            Cluster(a, -1f, 44f, dark, purple, windows, palmDark, true);
            Cluster(b, 1f, 50f, dark, cyan, windows, palmDark, false);
            Cluster(c, -1f, 48f, dark, purple, windows, palmDark, false);
            builtForAnchor = a;
            built = true;
        }

        private static Transform Waypoint(int index)
        {
            var obj = GameObject.Find($"Waypoint {index:00}");
            return obj == null ? null : obj.transform;
        }

        private static void Cluster(Transform anchor, float side, float distance,
            Material body, Material accent, Material windows, Material palmDark, bool spire)
        {
            var root = new GameObject("Cairo Skyline Cluster").transform;
            root.position = anchor.position + anchor.right * side * distance;
            root.rotation = anchor.rotation;
            root.SetParent(anchor, true);

            for (var i = -2; i <= 2; i++)
            {
                var h = 14f + (i + 2) * 3.5f;
                var z = i % 2 == 0 ? 4f : -3f;
                Part(root, new Vector3(i * 6f, h * .5f, z), new Vector3(4.5f, h, 4.5f), body);
                Part(root, new Vector3(i * 6f, h + .15f, z), new Vector3(3.2f, .22f, 3.2f), accent);
                // Warm lit-window strips up the road-facing side.
                for (var w = 0; w < 3; w++)
                    Part(root, new Vector3(i * 6f - side * 2.28f,
                            h * (0.3f + w * 0.25f), z),
                        new Vector3(.06f, .28f, 2.6f), windows);
            }

            if (spire)
            {
                // Cairo-Tower-like lattice spire silhouette with a
                // violet-lit crown (original geometry, concept anchor).
                Part(root, new Vector3(16f, 19f, 6f), new Vector3(2.2f, 38f, 2.2f), body);
                Part(root, new Vector3(16f, 39.5f, 6f), new Vector3(3.4f, 3f, 3.4f), accent);
                Part(root, new Vector3(16f, 43f, 6f), new Vector3(.35f, 4.5f, .35f), accent);
            }

            // Palm silhouettes between road and skyline (concept
            // corniche): dark trunk + drooping frond cones.
            for (var i = 0; i < 3; i++)
            {
                var x = -side * 16f;
                var z = -12f + i * 12f;
                Palm(root, new Vector3(x, 0f, z), 7.5f + i * 1.2f, palmDark);
            }
        }

        private static void Palm(Transform parent, Vector3 basePos, float height, Material material)
        {
            var trunk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.Destroy(trunk.GetComponent<Collider>());
            trunk.transform.SetParent(parent, false);
            trunk.transform.localPosition = basePos + Vector3.up * height * .5f;
            trunk.transform.localRotation = Quaternion.Euler(4f, 0f, 3f);
            trunk.transform.localScale = new Vector3(.32f, height * .5f, .32f);
            trunk.GetComponent<Renderer>().material = material;

            var crown = basePos + Vector3.up * height;
            for (var i = 0; i < 7; i++)
            {
                var frond = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(frond.GetComponent<Collider>());
                frond.transform.SetParent(parent, false);
                var yaw = i * (360f / 7f);
                frond.transform.localPosition = crown +
                    Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.5f, .25f, 0f);
                frond.transform.localRotation = Quaternion.Euler(0f, yaw, -32f);
                frond.transform.localScale = new Vector3(3.4f, .07f, .55f);
                frond.GetComponent<Renderer>().material = material;
            }
        }

        private static void Part(Transform parent, Vector3 position, Vector3 scale, Material material)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(obj.GetComponent<Collider>());
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.GetComponent<Renderer>().material = material;
        }
    }
}
