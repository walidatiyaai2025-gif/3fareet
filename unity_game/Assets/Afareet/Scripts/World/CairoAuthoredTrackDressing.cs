using System;
using UnityEngine;

namespace Afareet.World
{
    /// <summary>
    /// Q1-TRACK-001 corridor policy for authored track dressing. Common standard:
    /// drivable half-width 7m, non-collidable shoulder 7m to 9.5m, guardrail inner
    /// face at 9.5m. Dressing is therefore either behind 9.5m, overhead with clear
    /// clearance, or a flat non-collidable road marking at the road edge. Every
    /// authored instance created here has its colliders stripped: decoration must
    /// never narrow the racing line or add a surprise collision (NFS section 1).
    /// Authored extents below are measured from the tracked OBJ sources in
    /// docs/assets/02_tracks_environments/cairo_track_dressing/source/.
    /// </summary>
    public static class CairoAuthoredTrackDressing
    {
        public const float DrivableHalfWidth = 7f;
        public const float GuardrailInnerFaceOffset = 9.5f;

        // Sector beacon (SM_Track_SectorBeacon_A): authored half-width 1.23m, so at
        // the 15m offset its inner face sits at 13.77m, behind the guardrail.
        public const float SectorBeaconLateralOffset = 15f;
        public const float SectorBeaconAuthoredHalfWidth = 1.23f;

        // Finish gate (SM_Track_FinishGate_A): as authored, the pylon inner faces
        // are at +/-5.88m, inside the 7m drivable half-width. The gate is stretched
        // laterally (height/depth untouched, so arch clearance is preserved) until
        // the pylon inner faces clear the guardrail inner face plus margin.
        public const float FinishGateAuthoredPylonInnerHalfWidth = 5.88f;
        public const float FinishGatePylonClearanceMargin = .25f;
        public const float FinishGatePylonInnerTargetOffset =
            GuardrailInnerFaceOffset + FinishGatePylonClearanceMargin;
        public const float FinishGateLateralScale =
            FinishGatePylonInnerTargetOffset / FinishGateAuthoredPylonInnerHalfWidth;
        // Lowest authored arch point is 4.55m at the pylon; lateral stretching only
        // moves that point outward, so clearance over the corridor is >= 4.55m.
        public const float FinishGateAuthoredArchMinClearance = 4.55f;
        public const float MinOverheadClearance = 4.5f;

        // Spirit rune (SM_Track_SpiritRune_A): flat 2.5m x 3.8m plate, 0.06m thick.
        // Placed as an edge marking with its outer edge flush with the 7m road edge,
        // base just above the 0.20m road surface, never on the racing line.
        public const float RoadRuneAuthoredHalfWidth = 1.25f;
        public const float RoadRuneAuthoredThickness = .06f;
        public const float RoadRuneEdgeLateralOffset = DrivableHalfWidth - RoadRuneAuthoredHalfWidth;
        public const float RoadSurfaceY = .20f;
        public const float RoadRuneBaseY = RoadSurfaceY + .01f;

        // Desert ground (SM_Track_DesertGround_A): surface top is at/below y=0 near
        // the track and every dune ridge starts at least 15m from the centerline;
        // the -0.15m sink keeps it below the road surface inside the corridor.
        public const float GroundYOffset = -.15f;

        private const string ResourceRoot = "Art/TracksEnvironments/CairoTrackDressing/Generated";
        private const string FinishGatePath = ResourceRoot + "/SM_Track_FinishGate_A";
        private const string RunePath = ResourceRoot + "/SM_Track_SpiritRune_A";
        private const string GroundPath = ResourceRoot + "/SM_Track_DesertGround_A";
        private const string SectorBeaconPath = ResourceRoot + "/SM_Track_SectorBeacon_A";
        private static bool activationLogged;
        private static bool editorMaterialOverrideLogged;

        public static bool TryCreateGround(Transform parent, Material ground, Material accent)
        {
            var source = Resources.Load<GameObject>(GroundPath);
            if (source == null) return Missing(GroundPath);
            var instance = UnityEngine.Object.Instantiate(source, parent, false);
            instance.name = "AUTHORED Cairo Desert Ground";
            instance.transform.localPosition = new Vector3(0f, GroundYOffset, 0f);
            StripColliders(instance);
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one;
            ApplyByNameForEditorPreview(instance, ground, accent, accent, accent);
            LogActivation();
            return true;
        }

        public static bool TryCreateRoadRune(Transform parent, Vector3 position, Quaternion rotation, Material primary, Material secondary)
        {
            var source = Resources.Load<GameObject>(RunePath);
            if (source == null) return Missing(RunePath);
            var instance = UnityEngine.Object.Instantiate(source, parent, false);
            instance.name = "AUTHORED Asphalt Spirit Rune";
            // Flat edge marking only: pin the base to the road surface regardless of
            // the caller's Y (waypoint transforms sit 0.3m above the road).
            position.y = RoadRuneBaseY;
            instance.transform.SetPositionAndRotation(position, rotation);
            StripColliders(instance);
            instance.transform.localScale = Vector3.one;
            ApplyByNameForEditorPreview(instance, primary, secondary, secondary, primary);
            LogActivation();
            return true;
        }

        public static bool TryCreateFinishGate(Transform parent, Transform start, Material cyan, Material purple, Material gold)
        {
            var source = Resources.Load<GameObject>(FinishGatePath);
            if (source == null) return Missing(FinishGatePath);
            var instance = UnityEngine.Object.Instantiate(source, parent, false);
            instance.name = "AUTHORED Cairo Finish Gate";
            var gatePosition = start.position;
            gatePosition.y = 0f;
            instance.transform.SetPositionAndRotation(gatePosition, start.rotation);
            instance.transform.localScale = new Vector3(FinishGateLateralScale, 1f, 1f);
            StripColliders(instance);
            ApplyByNameForEditorPreview(instance, cyan, purple, gold, cyan);
            LogActivation();
            return true;
        }

        public static bool TryCreateSectorBeacon(
            Transform parent,
            Transform anchor,
            Material primary,
            Material secondary,
            Material dark,
            Material gold)
        {
            var source = Resources.Load<GameObject>(SectorBeaconPath);
            if (source == null) return Missing(SectorBeaconPath);
            var instance = UnityEngine.Object.Instantiate(source, parent, false);
            instance.name = "AUTHORED Cairo Sector Beacon";

            // Keep the 2.45m-wide authored beacon outside the 14m road/rail envelope while
            // retaining safe clearance from CairoTrackBuilder's +right roadside buildings,
            // whose closest centers are 22m from the racing line. The former 18m placement
            // could overlap a rotated 5m building footprint at waypoint 36.
            var beaconPosition = anchor.position + anchor.right * SectorBeaconLateralOffset;
            beaconPosition.y = 0f;
            instance.transform.SetPositionAndRotation(beaconPosition, anchor.rotation);
            instance.transform.localScale = Vector3.one;
            StripColliders(instance);
            ApplySectorBeaconMaterialsForEditorPreview(instance, primary, secondary, dark, gold);

            LogActivation();
            return true;
        }

        /// <summary>Decoration is never collidable, wherever the source model put it.</summary>
        public static void StripColliders(GameObject instance)
        {
            if (instance == null) return;
            foreach (var collider in instance.GetComponentsInChildren<Collider>(true))
            {
                if (collider == null) continue;
                collider.enabled = false;
                if (Application.isPlaying) UnityEngine.Object.Destroy(collider);
                else UnityEngine.Object.DestroyImmediate(collider);
            }
        }

        public static void ValidateContract()
        {
            if (SectorBeaconLateralOffset - SectorBeaconAuthoredHalfWidth <= GuardrailInnerFaceOffset)
                throw new InvalidOperationException("Q1 sector beacon must sit behind the guardrail.");
            if (FinishGateAuthoredPylonInnerHalfWidth * FinishGateLateralScale < GuardrailInnerFaceOffset)
                throw new InvalidOperationException("Q1 finish gate pylons must sit behind the guardrail.");
            if (FinishGateAuthoredArchMinClearance < MinOverheadClearance)
                throw new InvalidOperationException("Q1 finish gate arch clearance is too low.");
            if (RoadRuneEdgeLateralOffset + RoadRuneAuthoredHalfWidth > DrivableHalfWidth)
                throw new InvalidOperationException("Q1 road rune must stay inside the road edge.");
            if (RoadRuneBaseY < RoadSurfaceY || RoadRuneAuthoredThickness > .1f)
                throw new InvalidOperationException("Q1 road rune must be a flat marking on the surface.");
            if (GroundYOffset > 0f)
                throw new InvalidOperationException("Q1 authored ground must stay below the road surface.");
        }

        private static void ApplySectorBeaconMaterialsForEditorPreview(
            GameObject instance,
            Material primary,
            Material secondary,
            Material dark,
            Material gold)
        {
            if (!Application.isEditor)
                return;

            LogEditorMaterialOverride();
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null) continue;
                var name = renderer.gameObject.name ?? string.Empty;
                var selected = dark;
                if (Contains(name, "Primary")) selected = primary ?? dark;
                else if (Contains(name, "Secondary")) selected = secondary ?? dark;
                else if (Contains(name, "Gold") || Contains(name, "Spire")) selected = gold ?? dark;
                else if (Contains(name, "Crown") || Contains(name, "Lantern")) selected = primary ?? dark;
                SetAllMaterials(renderer, selected);
            }
        }

        private static void ApplyByNameForEditorPreview(GameObject instance, Material baseMaterial, Material spirit, Material gold, Material cyan)
        {
            if (!Application.isEditor)
                return;

            LogEditorMaterialOverride();
            foreach (var renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer == null) continue;
                var name = renderer.gameObject.name ?? string.Empty;
                var selected = baseMaterial;
                if (Contains(name, "Gold") || Contains(name, "Crest") || Contains(name, "Crown")) selected = gold ?? baseMaterial;
                else if (Contains(name, "Spirit") || Contains(name, "Rune") || Contains(name, "Dune")) selected = spirit ?? baseMaterial;
                else if (Contains(name, "Arch") || Contains(name, "Pylon") || Contains(name, "Edge")) selected = cyan ?? baseMaterial;
                SetAllMaterials(renderer, selected);
            }
        }

        private static void SetAllMaterials(Renderer renderer, Material selected)
        {
            if (renderer == null || selected == null) return;
            var count = Mathf.Max(1, renderer.sharedMaterials == null ? 0 : renderer.sharedMaterials.Length);
            var materials = new Material[count];
            for (var i = 0; i < materials.Length; i++) materials[i] = selected;
            renderer.sharedMaterials = materials;
        }

        private static void LogEditorMaterialOverride()
        {
            if (editorMaterialOverrideLogged) return;
            editorMaterialOverrideLogged = true;
            Debug.Log("AFAREET_UART007_EDITOR_PREVIEW_MATERIAL_OVERRIDE production=false player-preserves-source-materials=true");
        }

        private static bool Contains(string value, string token) => value.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;

        private static bool Missing(string path)
        {
            Debug.LogError($"AFAREET_UART007_AUTHORED_RESOURCE_MISSING path={path}");
            return false;
        }

        private static void LogActivation()
        {
            if (activationLogged) return;
            activationLogged = true;
            Debug.Log(
                $"AFAREET_UART007_AUTHORED_TRACK_DRESSING_ACTIVE geometry=tracked-obj resources=staged " +
                $"playerMaterials=source-authored sectorBeaconOffset={SectorBeaconLateralOffset:F1}");
        }
    }
}
