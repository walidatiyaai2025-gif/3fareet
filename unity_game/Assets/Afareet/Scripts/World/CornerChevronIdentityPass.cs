using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Q1-TRACK-001 (Programmer 11) corner chevron contract.
    ///
    /// Before Q1 the cluster sat AT the corner waypoint with its centre
    /// 9.7 m from the route centre; the rotated bars reached in to roughly
    /// 9.0 m, i.e. inside the 7..9.5 m shoulder corridor, floating with no
    /// backing board or post and only readable at the apex. Now: three
    /// backed boards on posts, innermost extent beyond the 9.5 m guardrail
    /// face, spread along the approach so the turn reads before the braking
    /// point, board faces square to approaching traffic, arrow pointing in
    /// the turn direction (toward the route centre from the outside board).
    /// Visual only: every primitive's collider is destroyed immediately, so
    /// no chevron part is ever collidable, even for one frame.
    /// </summary>
    public static class CornerChevronPolicy
    {
        public const float RoadHalfWidth = 7f;
        public const float GuardrailInnerOffset = 9.5f;

        // Board centre lateral offset; board half-width keeps the innermost
        // extent at 9.8 m, clear of the guardrail face and the corridor.
        public const float ClusterOffset = 10.6f;
        public const float BoardWidth = 1.6f;
        public const float BoardHeight = .9f;
        public const float BoardThickness = .08f;
        public const float BoardCenterHeight = 1.35f;
        public const float PostHalfWidth = .07f;

        // Boards sit this far before the corner waypoint (centre board),
        // spaced along the approach tangent: readable before turn-in.
        public const float ApproachLead = 16f;
        public const float BoardSpacing = 4.5f;
        public const int BoardCount = 3;

        public static float BoardInnerExtent => ClusterOffset - BoardWidth * .5f;
        public static float PostInnerExtent => ClusterOffset - PostHalfWidth;

        /// <summary>Longitudinal offset of board i from the cluster root.</summary>
        public static float BoardLongitudinalOffset(int index) =>
            (index - (BoardCount - 1) * .5f) * BoardSpacing;

        /// <summary>
        /// Arrow direction in board-local x: boards stand on the outside of
        /// the turn (side), so the arrow points back toward the route centre,
        /// which is the direction the road turns.
        /// </summary>
        public static float ArrowDirection(float side) => side > 0f ? -1f : 1f;

        public static void ValidateContract()
        {
            if (BoardInnerExtent <= GuardrailInnerOffset)
                throw new System.InvalidOperationException(
                    "Chevron board extent must stay behind the guardrail face.");
            if (PostInnerExtent <= GuardrailInnerOffset)
                throw new System.InvalidOperationException(
                    "Chevron post extent must stay behind the guardrail face.");
            if (ApproachLead - BoardLongitudinalOffset(BoardCount - 1) <= 0f)
                throw new System.InvalidOperationException(
                    "Every chevron board must sit before the corner waypoint.");
            if (BoardCenterHeight - BoardHeight * .5f <= 0f)
                throw new System.InvalidOperationException(
                    "Chevron board must clear the ground on its post.");
        }
    }

    public sealed class CornerChevronIdentityPass : MonoBehaviour
    {
        private bool built;
        private Transform builtForAnchor;
        private float nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<CornerChevronIdentityPass>() != null) return;
            var host = new GameObject("CAIRO CORNER CHEVRON IDENTITY PASS");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<CornerChevronIdentityPass>();
        }

        private void Update()
        {
            if (built && builtForAnchor != null) return;
            built = false;
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 0.5f;
            var a = Waypoint(14);
            var b = Waypoint(31);
            var c = Waypoint(49);
            var d = Waypoint(67);
            if (a == null || b == null || c == null || d == null) return;

            CornerChevronPolicy.ValidateContract();

            var purple = RuntimeMaterials.Lit(new Color(.52f, .02f, 1f), .18f, .9f, 4f);
            var cyan = RuntimeMaterials.Lit(new Color(.02f, .78f, 1f), .16f, .9f, 3.6f);
            var gold = RuntimeMaterials.Lit(new Color(1f, .48f, .035f), .22f, .9f, 3f);
            var backing = RuntimeMaterials.Lit(new Color(.015f, .015f, .03f), .3f, .7f);
            var post = RuntimeMaterials.Lit(new Color(.05f, .05f, .065f), .45f, .6f);

            Cluster(a, -1f, purple, gold, backing, post);
            Cluster(b, 1f, cyan, gold, backing, post);
            Cluster(c, -1f, gold, purple, backing, post);
            Cluster(d, 1f, purple, cyan, backing, post);
            builtForAnchor = a;
            built = true;
        }

        private static Transform Waypoint(int index)
        {
            var obj = GameObject.Find($"Waypoint {index:00}");
            return obj == null ? null : obj.transform;
        }

        private static void Cluster(
            Transform wp, float side, Material primary, Material accent,
            Material backing, Material post)
        {
            // Rebuilds must not stack duplicate clusters on a live waypoint.
            for (var i = wp.childCount - 1; i >= 0; i--)
            {
                var child = wp.GetChild(i);
                if (child.name == "Corner Spirit Chevron Cluster")
                    Object.Destroy(child.gameObject);
            }

            var root = new GameObject("Corner Spirit Chevron Cluster").transform;
            // Approach side of the corner, behind the guardrail, facing the
            // approaching driver (board normal = -waypoint forward).
            root.position = wp.position
                            - wp.forward * CornerChevronPolicy.ApproachLead
                            + wp.right * side * CornerChevronPolicy.ClusterOffset;
            root.rotation = wp.rotation;
            root.SetParent(wp, true);

            for (var i = 0; i < CornerChevronPolicy.BoardCount; i++)
            {
                var z = CornerChevronPolicy.BoardLongitudinalOffset(i);
                Board(root, z, side, i == 1 ? accent : primary, backing, post);
            }
        }

        private static void Board(
            Transform parent, float z, float side, Material arrow,
            Material backing, Material post)
        {
            var centerY = CornerChevronPolicy.BoardCenterHeight;
            // Post behind the board centre, ground to board.
            Part(parent, new Vector3(0f, centerY * .5f, z + .1f),
                new Vector3(CornerChevronPolicy.PostHalfWidth * 2f, centerY, .14f),
                post, Quaternion.identity);
            // Backing board, face square to approaching traffic.
            Part(parent, new Vector3(0f, centerY, z),
                new Vector3(CornerChevronPolicy.BoardWidth,
                    CornerChevronPolicy.BoardHeight,
                    CornerChevronPolicy.BoardThickness),
                backing, Quaternion.identity);
            Chevron(parent, new Vector3(0f, centerY, z), side, arrow);
        }

        private static void Chevron(
            Transform parent, Vector3 boardCenter, float side, Material material)
        {
            // Two bars forming an arrowhead in the board plane, on the
            // approach face, tip toward the turn direction.
            var dir = CornerChevronPolicy.ArrowDirection(side);
            var faceZ = boardCenter.z - CornerChevronPolicy.BoardThickness * .5f - .03f;
            var barLength = .68f;
            var angle = 42f;
            foreach (var vertical in new[] { 1f, -1f })
            {
                // Bar centre halfway between tip (dir*.3, 0) and tail
                // (-dir*.18, vertical*.44) relative to the board centre.
                var center = new Vector3(
                    boardCenter.x + dir * .06f,
                    boardCenter.y + vertical * .22f,
                    faceZ);
                Part(parent, center, new Vector3(barLength, .15f, .05f), material,
                    Quaternion.Euler(0f, 0f, dir * vertical * -angle));
            }
        }

        private static void Part(
            Transform parent, Vector3 localPosition, Vector3 scale,
            Material material, Quaternion localRotation)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = "Spirit Corner Chevron";
            // Immediate: deferred Destroy would leave a live collider in the
            // corridor for the rest of the frame. Chevrons are visual only.
            Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = localRotation;
            obj.transform.localScale = scale;
            var renderer = obj.GetComponent<Renderer>();
            renderer.material = material;
            renderer.shadowCastingMode =
                UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }
}
