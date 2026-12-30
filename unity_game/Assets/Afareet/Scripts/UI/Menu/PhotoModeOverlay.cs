using System.Collections;
using System.IO;
using Afareet.Race;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Menu
{
    /// <summary>
    /// Photo mode: a small camera button during the race freezes time
    /// (timeScale 0, deliberately not RaceDirector pause so the pause
    /// panel stays out of the shot), hands the camera to an orbit rig
    /// around the player's car (drag to orbit, pinch/buttons to zoom),
    /// and captures a PNG to persistentDataPath. Exit restores the chase
    /// camera and time. Pause itself remains the existing flow overlay.
    /// </summary>
    public sealed class PhotoModeOverlay : MonoBehaviour
    {
        private RaceDirector race;
        private ArcadeCarController player;
        private ChaseCamera chaseCamera;
        private bool active;
        private bool capturing;
        private float yaw = 35f;
        private float pitch = 14f;
        private float distance = 8.5f;
        private Vector2 lastPointer;
        private bool dragging;

        private RectTransform openButtonRect;
        private GameObject panel;
        private RectTransform captureRect;
        private RectTransform exitRect;
        private RectTransform zoomInRect;
        private RectTransform zoomOutRect;
        private Text statusLabel;

        public bool IsActive => active;

        public void Configure(RaceDirector raceDirector, ArcadeCarController playerCar)
        {
            // A new race must never inherit a frozen photo-mode clock
            // or a disabled chase camera from the previous one.
            if (active)
                Exit();
            race = raceDirector;
            player = playerCar;
            EnsureUi();
            openButtonRect.gameObject.SetActive(true);
        }

        public void Teardown()
        {
            if (active)
                Exit();
            race = null;
            player = null;
            if (openButtonRect != null)
                openButtonRect.gameObject.SetActive(false);
            if (panel != null)
                panel.SetActive(false);
        }

        private void EnsureUi()
        {
            if (panel != null)
                return;
            var root = MenuUiKit.CreateCanvasRoot(transform, "Photo Mode Canvas", 110);
            // Top-right under pause (RaceHudLayoutPolicy.PhotoButtonRect:
            // x 1106..1256, y 510..562 in 1280x720 reference). It used to
            // sit top-left ON the minimap/position stack.
            openButtonRect = MenuUiKit.CreateButton(
                root, "Photo Button", new Vector2(541f, 176f),
                new Vector2(150f, 52f), MenuUiKit.ButtonAltColor, 19,
                out var openLabel);
            openLabel.text = MenuUiKit.L("تصوير", "PHOTO");
            openButtonRect.gameObject.SetActive(false);

            panel = MenuUiKit.CreatePanel(
                root, "Photo Panel", new Color(0f, 0f, 0f, 0f));
            var panelRoot = panel.GetComponent<RectTransform>();
            var bar = MenuUiKit.CreateImage(
                panelRoot, "Bar", new Vector2(0f, -308f),
                new Vector2(1280f, 104f), new Color(.01f, .005f, .04f, .88f));
            _ = bar;
            statusLabel = MenuUiKit.CreateText(
                panelRoot, "Status", new Vector2(0f, 316f),
                new Vector2(900f, 40f), 22, FontStyle.Bold);
            statusLabel.color = MenuUiKit.AccentGold;
            captureRect = MenuUiKit.CreateButton(
                panelRoot, "Capture", new Vector2(0f, -308f),
                new Vector2(240f, 64f), MenuUiKit.ButtonColor, 24,
                out var captureLabel);
            captureLabel.text = MenuUiKit.L("التقط صورة", "CAPTURE");
            exitRect = MenuUiKit.CreateButton(
                panelRoot, "Exit", new Vector2(-470f, -308f),
                new Vector2(200f, 64f), MenuUiKit.ButtonAltColor, 22,
                out var exitLabel);
            exitLabel.text = MenuUiKit.L("رجوع", "EXIT");
            zoomOutRect = MenuUiKit.CreateButton(
                panelRoot, "Zoom Out", new Vector2(330f, -308f),
                new Vector2(90f, 64f), MenuUiKit.ButtonAltColor, 28,
                out var zoomOutLabel);
            zoomOutLabel.text = "-";
            zoomInRect = MenuUiKit.CreateButton(
                panelRoot, "Zoom In", new Vector2(440f, -308f),
                new Vector2(90f, 64f), MenuUiKit.ButtonAltColor, 28,
                out var zoomInLabel);
            zoomInLabel.text = "+";
            panel.SetActive(false);
        }

        private void Update()
        {
            if (race == null || player == null)
                return;
            if (!active)
            {
                var canOpen = race.Phase == RaceRoundPhase.Racing && !race.IsPaused;
                openButtonRect.gameObject.SetActive(canOpen);
                if (canOpen && PointerDown(out var point) &&
                    MenuUiKit.Contains(openButtonRect, point))
                    Enter();
                return;
            }

            if (PointerDown(out var downPoint))
            {
                if (MenuUiKit.Contains(exitRect, downPoint)) { Exit(); return; }
                if (MenuUiKit.Contains(captureRect, downPoint))
                {
                    if (!capturing)
                        StartCoroutine(Capture());
                    return;
                }
                if (MenuUiKit.Contains(zoomInRect, downPoint))
                    distance = Mathf.Clamp(distance - 1.2f, 4f, 18f);
                else if (MenuUiKit.Contains(zoomOutRect, downPoint))
                    distance = Mathf.Clamp(distance + 1.2f, 4f, 18f);
                else
                {
                    dragging = true;
                    lastPointer = downPoint;
                }
            }
            if (dragging && PointerHeld(out var heldPoint))
            {
                var delta = heldPoint - lastPointer;
                lastPointer = heldPoint;
                yaw += delta.x * 0.25f;
                pitch = Mathf.Clamp(pitch - delta.y * 0.2f, -5f, 55f);
            }
            if (!PointerHeld(out _))
                dragging = false;
        }

        private void LateUpdate()
        {
            if (!active || player == null || Camera.main == null)
                return;
            var target = player.transform.position + Vector3.up * 0.8f;
            var rotation = Quaternion.Euler(pitch, yaw, 0f);
            Camera.main.transform.SetPositionAndRotation(
                target - rotation * Vector3.forward * distance, rotation);
        }

        private void Enter()
        {
            chaseCamera = FindFirstObjectByType<ChaseCamera>();
            if (chaseCamera != null)
                chaseCamera.enabled = false;
            yaw = player.transform.eulerAngles.y + 35f;
            Time.timeScale = 0f;
            active = true;
            openButtonRect.gameObject.SetActive(false);
            panel.SetActive(true);
            statusLabel.text = MenuUiKit.L(
                "اسحب للتدوير حول العربية", "DRAG TO ORBIT AROUND YOUR CAR");
        }

        private void Exit()
        {
            active = false;
            dragging = false;
            panel.SetActive(false);
            if (chaseCamera != null)
                chaseCamera.enabled = true;
            // Restore time unless the race itself is paused.
            Time.timeScale = race != null && race.IsPaused ? 0f : 1f;
        }

        private IEnumerator Capture()
        {
            capturing = true;
            panel.SetActive(false);
            yield return new WaitForEndOfFrame();
            // Exit/teardown during the capture must not resurrect the
            // panel over the resumed race.
            if (!active)
            {
                capturing = false;
                yield break;
            }
            var fileName = "afareet-photo-" +
                System.DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png";
            var path = Path.Combine(Application.persistentDataPath, fileName);
            ScreenCapture.CaptureScreenshot(path);
            yield return new WaitForEndOfFrame();
            capturing = false;
            if (!active)
                yield break;
            panel.SetActive(true);
            statusLabel.text = MenuUiKit.L(
                "اتحفظت الصورة: " + fileName, "SAVED: " + fileName);
            Debug.Log($"AFAREET_PHOTO_SAVED path={path} verified=false");
        }

        private void OnDisable()
        {
            // Disabled/destroyed while frozen would otherwise leave
            // timeScale at 0 and the chase camera off for good.
            if (active)
                Exit();
        }

        private void OnDestroy()
        {
            if (active)
                Exit();
        }

        private static bool PointerDown(out Vector2 point)
        {
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began)
                {
                    point = touch.position;
                    return true;
                }
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0))
            {
                point = Input.mousePosition;
                return true;
            }
#endif
            point = Vector2.zero;
            return false;
        }

        private static bool PointerHeld(out Vector2 point)
        {
            if (Input.touchCount > 0)
            {
                point = Input.GetTouch(0).position;
                return true;
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButton(0))
            {
                point = Input.mousePosition;
                return true;
            }
#endif
            point = Vector2.zero;
            return false;
        }
    }
}
