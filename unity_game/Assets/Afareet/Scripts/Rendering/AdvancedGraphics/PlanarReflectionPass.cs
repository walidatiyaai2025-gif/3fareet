using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Planar reflections for wet road / Nile water / building glass:
    /// mirrored camera + oblique near-plane clipping rendered into a
    /// tier-scaled RT, published as global _AfareetPlanarReflection with
    /// _AfareetReflectionMatrix for projective sampling in Afareet/Pbr.
    /// SINGLE OWNER of reflection amount: the material
    /// _ReflectionStrength (NeonNightPolicy road targets) is the only
    /// strength. _AfareetReflectionStrength is now an availability flag
    /// (1 = planar RT live, 0 = Low/no camera -> fake-env fallback).
    /// It used to carry tier*grade strength (Mid cairo: 0.35*0.5=0.175)
    /// which shaders multiplied by material*wetness*fresnel again,
    /// crushing sign reflections to ~7% — the flat matte screenshot.
    /// Merge point: set PlaneY per stage (road 0, Nile water level).
    /// </summary>
    public sealed class PlanarReflectionPass : MonoBehaviour
    {
        public float PlaneY = 0f;
        public LayerMask ReflectLayers = ~0;

        private Camera reflectionCamera;
        private RenderTexture target;
        private AdvancedGraphicsSettings settings;
        private bool configured;
        private int frameParity;

        public void Configure(AdvancedGraphicsSettings s)
        {
            settings = s;
            configured = true;
            if (!s.PlanarReflections) ReleaseTarget();
            Shader.SetGlobalFloat("_AfareetReflectionStrength",
                s.PlanarReflections ? 1f : 0f);
        }

        private void OnWillRenderObject() { /* marker: pass runs in LateUpdate */ }

        private void LateUpdate()
        {
            if (!configured) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (!settings.PlanarReflections)
            {
                Shader.SetGlobalFloat("_AfareetReflectionStrength", 0f);
                Shader.SetGlobalTexture("_AfareetPlanarReflection", Texture2D.blackTexture);
                return;
            }
            // Perf guard: small-RT tiers (Mid scale 0.35) render the
            // reflection on alternate frames; the previous RT/matrix
            // stay published, ground streaks carry the motion.
            frameParity++;
            if (settings.ReflectionResolutionScale < 0.4f &&
                (frameParity & 1) == 0 && target != null)
                return;
            EnsureCamera(cam);
            var (w, h) = AdvancedGraphicsPolicy.ReflectionSize(
                Screen.width, Screen.height, settings);
            if (w == 0) return;
            if (target == null || target.width != w || target.height != h)
            {
                ReleaseTarget();
                target = new RenderTexture(w, h, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "AfareetPlanarReflection",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                target.Create();
            }

            Vector3 planeNormal = Vector3.up;
            float planeOffset = -PlaneY;
            Matrix4x4 reflection = ReflectionMatrix(planeNormal, planeOffset);

            reflectionCamera.CopyFrom(cam);
            reflectionCamera.targetTexture = target;
            reflectionCamera.cullingMask = ReflectLayers;
            reflectionCamera.worldToCameraMatrix =
                cam.worldToCameraMatrix * reflection;
            Vector4 clipPlane = CameraSpacePlane(cam, planeNormal, planeOffset);
            reflectionCamera.projectionMatrix =
                cam.CalculateObliqueMatrix(clipPlane);
            reflectionCamera.transform.position =
                reflection.MultiplyPoint(cam.transform.position);
            reflectionCamera.transform.rotation = Quaternion.LookRotation(
                reflection.MultiplyVector(cam.transform.forward),
                reflection.MultiplyVector(cam.transform.up));

            bool oldInvert = GL.invertCulling;
            GL.invertCulling = true;
            reflectionCamera.Render();
            GL.invertCulling = oldInvert;

            Shader.SetGlobalTexture("_AfareetPlanarReflection", target);
            Matrix4x4 proj = GL.GetGPUProjectionMatrix(
                reflectionCamera.projectionMatrix, false);
            Matrix4x4 vp = proj * reflectionCamera.worldToCameraMatrix;
            Shader.SetGlobalMatrix("_AfareetReflectionMatrix", vp);
        }

        private void EnsureCamera(Camera source)
        {
            if (reflectionCamera != null) return;
            var go = new GameObject("AfareetPlanarReflectionCamera")
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            reflectionCamera = go.AddComponent<Camera>();
            reflectionCamera.enabled = false;
            reflectionCamera.CopyFrom(source);
        }

        private static Matrix4x4 ReflectionMatrix(Vector3 n, float d)
        {
            var m = Matrix4x4.identity;
            m.m00 = 1f - 2f * n.x * n.x; m.m01 = -2f * n.x * n.y; m.m02 = -2f * n.x * n.z; m.m03 = -2f * d * n.x;
            m.m10 = -2f * n.y * n.x; m.m11 = 1f - 2f * n.y * n.y; m.m12 = -2f * n.y * n.z; m.m13 = -2f * d * n.y;
            m.m20 = -2f * n.z * n.x; m.m21 = -2f * n.z * n.y; m.m22 = 1f - 2f * n.z * n.z; m.m23 = -2f * d * n.z;
            return m;
        }

        private Vector4 CameraSpacePlane(Camera cam, Vector3 n, float d)
        {
            Vector3 pos = n * -d;
            Matrix4x4 m = cam.worldToCameraMatrix;
            Vector3 cpos = m.MultiplyPoint(pos);
            Vector3 cnormal = m.MultiplyVector(n).normalized;
            return new Vector4(cnormal.x, cnormal.y, cnormal.z,
                -Vector3.Dot(cpos, cnormal));
        }

        private void ReleaseTarget()
        {
            if (target == null) return;
            target.Release();
            Destroy(target);
            target = null;
        }

        private void OnDestroy()
        {
            ReleaseTarget();
            if (reflectionCamera != null) Destroy(reflectionCamera.gameObject);
        }
    }
}
