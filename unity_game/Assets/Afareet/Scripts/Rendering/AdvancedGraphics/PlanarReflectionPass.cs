using UnityEngine;

namespace Afareet.Rendering.AdvancedGraphics
{
    /// <summary>
    /// Planar reflections for wet road / Nile water / building glass:
    /// mirrored camera + oblique near-plane clipping rendered into a
    /// tier-scaled RT, published as global _AfareetPlanarReflection with
    /// _AfareetReflectionMatrix for projective sampling in Afareet/Pbr.
    /// Low tier: no reflection camera; shader falls back to a fake
    /// gradient env reflection driven by _AfareetReflectionStrength.
    /// Merge point: set PlaneY per stage (road 0, Nile water level).
    /// </summary>
    public sealed class PlanarReflectionPass : MonoBehaviour
    {
        public float PlaneY = 0f;
        public LayerMask ReflectLayers = ~0;

        private Camera reflectionCamera;
        private Camera cachedMainCamera;
        private RenderTexture target;
        private AdvancedGraphicsSettings settings;
        private bool configured;

        public void Configure(AdvancedGraphicsSettings s)
        {
            settings = s;
            configured = true;
            if (!s.PlanarReflections)
            {
                ReleaseTarget();
                PublishFallback();
            }
            Shader.SetGlobalFloat("_AfareetReflectionStrength", s.ReflectionStrength);
        }

        /// <summary>Low tier / disabled: publish the fake-env fallback.
        /// A zero reflection matrix makes Afareet/Pbr take its SH9 env
        /// branch (reflClip.w == 0); leaving a stale matrix + black
        /// texture after a Mid->Low tier drop would sample black and
        /// kill wet-road reflections entirely. No SSR raymarch on
        /// mobile tiers — planar (Mid+) / fake env (Low) is the §10
        /// "planar/SSR by tier" split.</summary>
        private static void PublishFallback()
        {
            Shader.SetGlobalTexture(
                "_AfareetPlanarReflection", Texture2D.blackTexture);
            Shader.SetGlobalMatrix(
                "_AfareetReflectionMatrix", Matrix4x4.zero);
        }

        /// <summary>Camera.main does a tagged-object search per call;
        /// cache it and only re-find when it dies, disables or loses
        /// the MainCamera tag (menu -> race swap).</summary>
        private Camera MainCamera()
        {
            if (cachedMainCamera == null || !cachedMainCamera.enabled ||
                !cachedMainCamera.CompareTag("MainCamera"))
                cachedMainCamera = Camera.main;
            return cachedMainCamera;
        }

        private void OnWillRenderObject() { /* marker: pass runs in LateUpdate */ }

        private void LateUpdate()
        {
            if (!configured || !settings.PlanarReflections) return;
            var cam = MainCamera();
            if (cam == null) return;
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
            // CopyFrom may re-enable the camera; it must only ever render
            // when this pass calls Render() into the reflection RT.
            reflectionCamera.enabled = false;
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

        private void OnDisable() => PublishFallback();

        private void OnDestroy()
        {
            PublishFallback();
            ReleaseTarget();
            if (reflectionCamera != null) Destroy(reflectionCamera.gameObject);
        }
    }
}
