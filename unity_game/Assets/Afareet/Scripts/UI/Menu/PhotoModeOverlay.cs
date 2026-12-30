using System.Collections;
using System.IO;
using Afareet.Race;
using Afareet.UI;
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
        // Bumped on every Enter/Exit so a capture coroutine from a
        // previous session can never resurrect the panel/banner.
        private int session;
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
            // Panel/banner start hidden for every race; Update shows
            // the PHOTO button only while opening is legal.
            HidePanel();
            openButtonRect.gameObject.SetActive(false);
        }

        public void Teardown()
        {
            if (active)
                Exit();
            race = null;
            player = null;
            if (openButtonRect != null)
                openButtonRect.gameObject.SetActive(false);
            HidePanel();
        }

        private void HidePanel()
        {
            if (panel != null)
                panel.SetActive(false);
            if (statusLabel != null)
                statusLabel.text = string.Empty;
        }

        private static bool MenuShowing =>
            StageSelectOverlay.IsShowing || MainMenuOverlay.IsShowing ||
            UnitySplashOverlay.IsShowing;

        private void EnsureUi()
        {
            if (panel != null)
                return;
            var root = MenuUiKit.CreateCanvasRoot(transform, "Photo Mode Canvas", 110);
            // Policy geometry, single source: 64x40 visual in the
            // top-right row beside pause (PhotoVisualRect), tapped via
            // the padded 104x84 PhotoButtonRect hit area (ContainsOpen).
            // The old hard-coded 150x52 slab at y 510..562 sat mid-right
            // under pause, inviting accidental photo-mode entry mid-race.
            var visual = RaceHudLayoutPolicy.PhotoVisualRect;
            openButtonRect = MenuUiKit.CreateButton(
                root, "Photo Button",
                new Vector2(
                    visual.center.x - RaceHudLayoutPolicy.ReferenceWidth * .5f,
                    visual.center.y - RaceHudLayoutPolicy.ReferenceHeight * .5f),
                visual.size, MenuUiKit.ButtonAltColor, 13,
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
            {
                // No race bound: the panel/banner must never linger.
                if (active)
                    Exit();
                else
                    HidePanel();
                return;
            }

            // Force-exit the frame opening conditions stop holding:
            // pause tapped (pause->resume used to restore timeScale=1
            // under the visible panel/banner, sticking both over the
            // running race), results, restart, or a menu opening.
            if (RaceHudLayoutPolicy.PhotoModeMustExit(
                    active, race.Phase, race.IsPaused, MenuShowing))
            {
                Exit();
                return;
            }

            if (!active)
            {
                // Defence in depth: outside photo mode the CAPTURE/EXIT
                // panel and DRAG TO ORBIT banner are always hidden,
                // whatever path left them on.
                if (panel != null && panel.activeSelf)
                    HidePanel();
                var canOpen = RaceHudLayoutPolicy.PhotoModeCanOpen(
                    race.Phase, race.IsPaused, MenuShowing);
                if (openButtonRect != null)
                    openButtonRect.gameObject.SetActive(canOpen);
                if (canOpen && AnyPointerDown(
                        point => ContainsOpen(point)))
                    Enter();
                return;
            }

            // Inside photo mode the clock stays frozen: another system
            // restoring timeScale must not unfreeze the race under the
            // overlay. (Pause itself force-exits above, so this never
            // fights the pause panel.)
            if (Time.timeScale != 0f)
                Time.timeScale = 0f;
            if (!capturing && panel != null && !panel.activeSelf)
                panel.SetActive(true);

            // EXIT wins over every other tap, and every finger that
            // began this frame is checked: a held steering finger (or
            // a second finger landing the same frame) must not swallow
            // the EXIT tap and trap the player in photo mode.
            if (AnyPointerDown(point => MenuUiKit.Contains(exitRect, point)))
            {
                Exit();
                return;
            }
            if (AnyPointerDown(point => MenuUiKit.Contains(captureRect, point)))
            {
                if (!capturing)
                    StartCoroutine(Capture(session));
                return;
            }
            if (AnyPointerDown(point => MenuUiKit.Contains(zoomInRect, point)))
                distance = Mathf.Clamp(distance - 1.2f, 4f, 18f);
            else if (AnyPointerDown(point => MenuUiKit.Contains(zoomOutRect, point)))
                distance = Mathf.Clamp(distance + 1.2f, 4f, 18f);
            else if (PointerDown(out var downPoint))
            {
                dragging = true;
                lastPointer = downPoint;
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

        /// <summary>PHOTO tap test against the policy hit rect, padded
        /// from whatever visual size the rect currently has (the polish
        /// HUD resizes it to the full hit size; padding then adds 0, so
        /// the tap area never grows into the pause hit rect).</summary>
        private bool ContainsOpen(Vector2 screenPoint)
        {
            if (openButtonRect == null ||
                !openButtonRect.gameObject.activeInHierarchy)
                return false;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
                    openButtonRect, screenPoint, null, out var local))
                return false;
            var hit = RaceHudLayoutPolicy.PhotoButtonRect;
            var rect = openButtonRect.rect;
            var padX = Mathf.Max(0f, (hit.width - rect.width) * .5f);
            var padY = Mathf.Max(0f, (hit.height - rect.height) * .5f);
            return local.x >= rect.xMin - padX && local.x <= rect.xMax + padX &&
                   local.y >= rect.yMin - padY && local.y <= rect.yMax + padY;
        }

        private static bool AnyPointerDown(System.Func<Vector2, bool> test)
        {
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began && test(touch.position))
                    return true;
            }
#if UNITY_EDITOR || UNITY_STANDALONE
            if (Input.GetMouseButtonDown(0) && test(Input.mousePosition))
                return true;
#endif
            return false;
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
            // Never open over pause/results/menus, even if a stale tap
            // lands the frame the button hides.
            if (race == null || player == null ||
                !RaceHudLayoutPolicy.PhotoModeCanOpen(
                    race.Phase, race.IsPaused, MenuShowing))
                return;
            chaseCamera = FindFirstObjectByType<ChaseCamera>();
            if (chaseCamera != null)
                chaseCamera.enabled = false;
            yaw = player.transform.eulerAngles.y + 35f;
            Time.timeScale = 0f;
            active = true;
            session++;
            if (openButtonRect != null)
                openButtonRect.gameObject.SetActive(false);
            panel.SetActive(true);
            // Orbit banner lives on the panel and is cleared on Exit,
            // so it can only ever show inside photo mode.
            statusLabel.text = MenuUiKit.L(
                "اسحب للتدوير حول العربية", "DRAG TO ORBIT AROUND YOUR CAR");
        }

        private void Exit()
        {
            active = false;
            dragging = false;
            session++;
            HidePanel();
            if (chaseCamera != null)
                chaseCamera.enabled = true;
            // Restore time unless the race itself is paused.
            Time.timeScale = race != null && race.IsPaused ? 0f : 1f;
        }

        private IEnumerator Capture(int captureSession)
        {
            capturing = true;
            panel.SetActive(false);
            yield return new WaitForEndOfFrame();
            // Exit/teardown (or a fresh Enter) during the capture must
            // not resurrect the panel over the resumed race.
            if (!active || captureSession != session)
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
            if (!active || captureSession != session)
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
