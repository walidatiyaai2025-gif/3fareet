using System.Collections.Generic;
using Afareet.Progression;
using Afareet.Race;
using Afareet.Vehicle;
using UnityEngine;
using UnityEngine.UI;

namespace Afareet.UI.Polish
{
    /// <summary>
    /// Self-installing race HUD polish on its own canvas (sorting 55: above
    /// ProductionRaceHud 50, below the flow overlay 80). It does not edit
    /// the production HUD; it layers beside it:
    ///  - animated speedometer (arc + needle + digital): the ONE speed
    ///    readout, plus the ONE spirit bar/percent (production HUD no
    ///    longer duplicates either; RPM bar removed as clutter),
    ///  - position pop on overtake/loss, checkpoint split flash,
    ///  - wrong-way pulsing frame (the production banner stays the text),
    ///  - 3-2-1-GO start lights synced to RaceDirector.CountdownText with
    ///    beep pitch + the existing haptic hooks (RaceStartPulse also fires
    ///    haptics; the shared policy throttles duplicates by pattern, and
    ///    this pass only adds the lamps + beep),
    ///  - minimap: route polyline from the live "Waypoint NN" objects (any
    ///    stage), player/rival/next-checkpoint dots, stage label EN/AR,
    ///  - rival nameplates: floating name + position, distance fade,
    ///    occlusion ghosting via a 10 Hz linecast.
    /// Visible only while driving (same rule as production telemetry).
    /// </summary>
    public sealed class RacePolishHud : MonoBehaviour
    {
        private const string ReducedMotionKey = "afareet.camera.reduced_motion";
        private static bool ReducedMotion =>
            PlayerPrefs.GetInt(ReducedMotionKey, 0) == 1;

        private RaceDirector race;
        private ArcadeCarController player;
        private RacerCheckpointTracker playerTracker;
        private RectTransform root;
        private Rect lastSafe;
        private int lastWidth, lastHeight;
        private float nextResolveScan;

        // gauge
        private RectTransform gaugeRoot;
        private Image arcFill;
        private RectTransform needle;
        private Text digitalSpeed;
        private Image nitroFill;
        private Text nitroLabel;
        private float displayedKph;

        // pop / split / wrong way
        private Text positionPop;
        private float popStartedAt = -10f;
        private int lastPosition = -1;
        private Text splitFlash;
        private float splitShownAt = -10f;
        private float lastCheckpointRaceTime = -1f;
        private float previousSplit = -1f;
        private readonly Image[] wrongWayEdges = new Image[4];

        // start lights
        private RectTransform lightsRoot;
        private readonly Image[] redLamps = new Image[3];
        private Image greenLamp;
        private string lastCountdown = string.Empty;

        // minimap
        private RectTransform minimapRoot;
        private RectTransform minimapPlot;
        private Text minimapLabel;
        private string stageLabel = string.Empty;
        private string lastMinimapLabel = string.Empty;

        // Legacy overlays owned outside this slice (Menu banner/photo,
        // Content toast) hardcode pre-g95 sizes. Their layout is driven
        // from RaceHudLayoutPolicy here instead of editing those files:
        // absolute values every apply, so it is idempotent if those
        // files later adopt the policy themselves.
        private RectTransform legacyBanner;
        private Image legacyBannerBackground;
        private Text legacyBannerTitle;
        private Text legacyBannerDetail;
        private CanvasGroup legacyBannerGroup;
        private RectTransform legacyPhoto;
        private RectTransform legacyToast;
        private float nextLegacySearch;
        private readonly List<Image> routeSegments = new();
        private readonly List<Image> rivalDots = new();
        private Image playerDot;
        private Image checkpointDot;
        private readonly List<Vector2> routePoints = new();
        private Vector2 boundsMin, boundsMax;
        private int routeSignature;
        private float nextRouteScan;

        // nameplates
        private readonly List<Nameplate> nameplates = new();
        private readonly List<ArcadeCarController> cachedRivals = new();
        private float nextPlateScan;
        private float nextOcclusionScan;
        private readonly RaycastHit[] occlusionHits = new RaycastHit[8];

        private sealed class Nameplate
        {
            public ArcadeCarController Car;
            public RectTransform Root;
            public Text Label;
            public Image Backing;
            public bool Occluded;
            public int RivalIndex;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<RacePolishHud>() != null) return;
            var host = new GameObject("AFAREET RACE POLISH HUD");
            Object.DontDestroyOnLoad(host);
            host.AddComponent<RacePolishHud>();
        }

        private void OnDestroy()
        {
            if (playerTracker != null)
                playerTracker.CheckpointAccepted -= OnCheckpointAccepted;
        }

        private void Update()
        {
            if (!ResolveRuntime()) return;
            if (root == null) Build();
            PolishUiKit.ApplySafeArea(root, ref lastSafe, ref lastWidth,
                ref lastHeight);
            ApplyLegacyDeclutter();

            var driving = RaceHudLayoutPolicy.TelemetryVisible(
                race.Phase, race.IsPaused);
            if (root.gameObject.activeSelf != driving)
                root.gameObject.SetActive(driving);
            if (!driving)
            {
                lastCountdown = string.Empty;
                lastPosition = -1;
                return;
            }

            UpdateGauge();
            UpdatePositionPop();
            UpdateSplit();
            UpdateWrongWay();
            UpdateStartLights();
            UpdateMinimap();
            UpdateNameplates();
        }

        // ------------------------------------------------------------ gauge
        private void UpdateGauge()
        {
            // Needle chases the real speed with a touch of lag/overshoot feel
            // via critically-damped-ish lerp; digital stays exact.
            var target = Mathf.Abs(player.SpeedKph);
            displayedKph = Mathf.Lerp(displayedKph, target,
                1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
            needle.localRotation = Quaternion.Euler(0f, 0f,
                PolishHudPolicy.NeedleAngleDegrees(displayedKph));
            arcFill.fillAmount = PolishHudPolicy.ArcFill(displayedKph);
            arcFill.color = Color.Lerp(new Color(0.10f, 0.75f, 1f),
                new Color(1f, 0.45f, 0.08f),
                PolishHudPolicy.Gauge01(displayedKph));
            digitalSpeed.text =
                RaceHudLayoutPolicy.FormatSpeedKph(player.SpeedKph);

            var nitroReady = player.NitroEnergy >= 0.99f;
            nitroFill.fillAmount = Mathf.Clamp01(player.NitroEnergy);
            nitroFill.fillOrigin = RuntimeLocalization.IsRtl ? 1 : 0;
            var pulse = PolishHudPolicy.BarPulse(Time.unscaledTime,
                (nitroReady || player.NitroActive) && !ReducedMotion);
            nitroFill.color = new Color(0.62f * pulse, 0.20f * pulse,
                1f, 1f);
            // The single SPIRIT percent readout in the whole HUD.
            // Arabic shaping: Text() shapes the label only; the percent
            // digits/% stay unshaped LTR after it (integration keep-both).
            nitroLabel.text = RuntimeLocalization.Text("spirit") + "  " +
                RaceHudLayoutPolicy.SpiritPercent(player.NitroEnergy) + "%" +
                (nitroReady ? " !" : string.Empty);
        }

        // ------------------------------------------------- pop / split / ww
        private void UpdatePositionPop()
        {
            if (race.FieldSize <= 1) return;
            var position = RaceHudLayoutPolicy.ClampPosition(
                race.Position, race.FieldSize);
            if (lastPosition > 0 && position != lastPosition &&
                race.Phase == RaceRoundPhase.Racing)
            {
                var delta = PolishHudPolicy.PositionDelta(
                    lastPosition, position, race.FieldSize);
                positionPop.text = (delta > 0 ? "+" + delta + "  " :
                                    delta < 0 ? delta + "  " : string.Empty) +
                    (RuntimeLocalization.IsRtl
                        ? RuntimeLocalization.Text("position") + " " + position
                        : PolishHudPolicy.Ordinal(position));
                positionPop.color = delta > 0
                    ? new Color(0.35f, 1f, 0.55f)
                    : new Color(1f, 0.45f, 0.35f);
                popStartedAt = Time.unscaledTime;
                if (delta > 0)
                    SoundBank.Play(SoundBank.Id.Overtake, 0.8f);
            }
            lastPosition = position;

            var age = Time.unscaledTime - popStartedAt;
            var visible = age < 1.15f;
            if (positionPop.gameObject.activeSelf != visible)
                positionPop.gameObject.SetActive(visible);
            if (visible)
            {
                var scale = ReducedMotion
                    ? 1f
                    : PolishHudPolicy.PositionPopScale(age / 0.45f);
                positionPop.rectTransform.localScale = Vector3.one * scale;
                var color = positionPop.color;
                color.a = age < 0.8f ? 1f : 1f - (age - 0.8f) / 0.35f;
                positionPop.color = color;
            }
        }

        private void OnCheckpointAccepted(int checkpointIndex)
        {
            if (race == null) return;
            var now = race.RaceTime;
            if (lastCheckpointRaceTime >= 0f)
            {
                var split = now - lastCheckpointRaceTime;
                var improved = PolishHudPolicy.SplitImproved(
                    split, previousSplit);
                splitFlash.text = PolishHudPolicy.FormatSplit(
                    split, previousSplit);
                splitFlash.color = previousSplit <= 0f
                    ? Color.white
                    : improved
                        ? new Color(0.35f, 1f, 0.55f)
                        : new Color(1f, 0.55f, 0.40f);
                previousSplit = split;
                splitShownAt = Time.unscaledTime;
            }
            lastCheckpointRaceTime = now;
        }

        private void UpdateSplit()
        {
            if (race.Phase == RaceRoundPhase.Countdown)
            {
                lastCheckpointRaceTime = -1f;
                previousSplit = -1f;
            }
            var age = Time.unscaledTime - splitShownAt;
            var visible = age < 1.6f;
            if (splitFlash.gameObject.activeSelf != visible)
                splitFlash.gameObject.SetActive(visible);
            if (visible)
            {
                var color = splitFlash.color;
                color.a = age < 1.1f ? 1f : 1f - (age - 1.1f) / 0.5f;
                splitFlash.color = color;
                var scale = ReducedMotion
                    ? 1f
                    : PolishHudPolicy.PositionPopScale(age / 0.4f);
                splitFlash.rectTransform.localScale = Vector3.one * scale;
            }
        }

        private void UpdateWrongWay()
        {
            var wrongWay = race.IsPlayerWrongWay;
            var alpha = wrongWay
                ? PolishHudPolicy.WrongWayPulseAlpha(
                    Time.unscaledTime, ReducedMotion)
                : 0f;
            foreach (var edge in wrongWayEdges)
            {
                if (edge == null) continue;
                if (edge.gameObject.activeSelf != wrongWay)
                    edge.gameObject.SetActive(wrongWay);
                if (wrongWay)
                    edge.color = new Color(1f, 0.16f, 0.10f, alpha * 0.55f);
            }
        }

        // ----------------------------------------------------- start lights
        private void UpdateStartLights()
        {
            var text = race.CountdownText;
            var reds = PolishHudPolicy.StartRedLamps(text);
            var visible = reds >= 0;
            if (lightsRoot.gameObject.activeSelf != visible)
                lightsRoot.gameObject.SetActive(visible);
            if (!visible)
            {
                lastCountdown = string.Empty;
                return;
            }
            for (var i = 0; i < redLamps.Length; i++)
                redLamps[i].color = i < reds
                    ? new Color(1f, 0.16f, 0.12f, 1f)
                    : new Color(0.28f, 0.06f, 0.06f, 0.9f);
            var green = PolishHudPolicy.StartGreenLit(text);
            greenLamp.color = green
                ? new Color(0.20f, 1f, 0.45f, 1f)
                : new Color(0.06f, 0.24f, 0.12f, 0.9f);
            var lampScale = green && !ReducedMotion ? 1.18f : 1f;
            greenLamp.rectTransform.localScale = Vector3.one * lampScale;

            if (text != lastCountdown)
            {
                lastCountdown = text;
                // Beep synced to the lamp change; haptics already fire from
                // RaceStartPulse on the same CountdownText edge.
                SoundBank.Play(SoundBank.Id.UiConfirm, 0.9f,
                    PolishHudPolicy.StartBeepPitch(text));
            }
        }

        // ---------------------------------------------------------- minimap
        private void UpdateMinimap()
        {
            if (Time.unscaledTime >= nextRouteScan)
            {
                nextRouteScan = Time.unscaledTime + 1f;
                RefreshRoute();
                cachedRivals.Clear();
                cachedRivals.AddRange(RivalCars());
            }
            // Header (position + stage) always shows while driving: it
            // replaced the separate position panel, so hiding the whole
            // widget on a routeless stage would lose position entirely.
            if (!minimapRoot.gameObject.activeSelf)
                minimapRoot.gameObject.SetActive(true);
            UpdateMinimapLabel();
            var hasRoute = routePoints.Count >= 2;
            if (minimapPlot.gameObject.activeSelf != hasRoute)
                minimapPlot.gameObject.SetActive(hasRoute);
            if (!hasRoute)
                return;

            var size = minimapPlot.sizeDelta;
            PlaceDot(playerDot, player.transform.position, size);
            var rivals = cachedRivals;
            for (var i = 0; i < rivalDots.Count; i++)
            {
                var has = i < rivals.Count;
                if (rivalDots[i].gameObject.activeSelf != has)
                    rivalDots[i].gameObject.SetActive(has);
                if (has)
                    PlaceDot(rivalDots[i], rivals[i].transform.position, size);
            }
            var hasCheckpoint = race.TryGetPlayerGuidanceTarget(out var target);
            if (checkpointDot.gameObject.activeSelf != hasCheckpoint)
                checkpointDot.gameObject.SetActive(hasCheckpoint);
            if (hasCheckpoint)
            {
                PlaceDot(checkpointDot, target, size);
                var pulse = ReducedMotion
                    ? 1f
                    : PolishHudPolicy.BarPulse(Time.unscaledTime, true);
                checkpointDot.rectTransform.localScale =
                    Vector3.one * (0.85f + 0.15f * pulse);
            }
        }

        private void PlaceDot(Image dot, Vector3 world, Vector2 size)
        {
            var local = PolishHudPolicy.MinimapProject(
                new Vector2(world.x, world.z), boundsMin, boundsMax, size, 10f);
            dot.rectTransform.anchoredPosition = local;
        }

        private void RefreshRoute()
        {
            var points = new List<Vector2>();
            for (var i = 0; i < 160; i++)
            {
                var waypoint = GameObject.Find($"Waypoint {i:00}");
                if (waypoint == null) break;
                var p = waypoint.transform.position;
                points.Add(new Vector2(p.x, p.z));
            }
            var signature = points.Count * 1000003;
            if (points.Count > 0)
                signature += Mathf.RoundToInt(points[0].x * 10f) * 31 +
                             Mathf.RoundToInt(points[0].y * 10f);
            if (signature == routeSignature && points.Count == routePoints.Count)
                return;
            routeSignature = signature;
            routePoints.Clear();
            routePoints.AddRange(points);
            if (routePoints.Count < 2) return;

            boundsMin = boundsMax = routePoints[0];
            foreach (var point in routePoints)
            {
                boundsMin = Vector2.Min(boundsMin, point);
                boundsMax = Vector2.Max(boundsMax, point);
            }

            // Rebuild polyline segments (downsampled, closed loop).
            foreach (var segment in routeSegments)
                if (segment != null) Destroy(segment.gameObject);
            routeSegments.Clear();
            var size = minimapPlot.sizeDelta;
            var stride = PolishHudPolicy.MinimapStride(routePoints.Count, 56);
            var previous = PolishHudPolicy.MinimapProject(
                routePoints[0], boundsMin, boundsMax, size, 10f);
            for (var i = stride; i <= routePoints.Count; i += stride)
            {
                var point = routePoints[i % routePoints.Count];
                var current = PolishHudPolicy.MinimapProject(
                    point, boundsMin, boundsMax, size, 10f);
                AddSegment(previous, current);
                previous = current;
            }

            var stage = StageRegistry.Find(AfareetPostFxPass.CurrentStageId);
            stageLabel = stage == null
                ? string.Empty
                : RuntimeLocalization.Display(
                    stage.DisplayName(RuntimeLocalization.IsRtl));
            lastMinimapLabel = string.Empty; // force header refresh
        }

        private void UpdateMinimapLabel()
        {
            var position = RaceHudLayoutPolicy.ClampPosition(
                race.Position, Mathf.Max(1, race.FieldSize));
            var text = RuntimeLocalization.IsRtl
                ? RuntimeLocalization.Text("position") + " " + position +
                  "/" + Mathf.Max(1, race.FieldSize) +
                  (stageLabel.Length > 0 ? "  " + stageLabel : string.Empty)
                : "P" + position + "/" + Mathf.Max(1, race.FieldSize) +
                  (stageLabel.Length > 0 ? "  " + stageLabel : string.Empty);
            if (text == lastMinimapLabel)
                return;
            lastMinimapLabel = text;
            minimapLabel.text = text;
        }

        private void AddSegment(Vector2 from, Vector2 to)
        {
            var segment = PolishUiKit.Image(minimapPlot, "Route Segment",
                new Color(0.45f, 0.85f, 1f, 0.6f));
            var delta = to - from;
            var length = Mathf.Max(1f, delta.magnitude);
            PolishUiKit.PlaceInParent(segment.rectTransform,
                (from + to) * 0.5f, new Vector2(length, 2.5f));
            segment.rectTransform.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            segment.transform.SetAsFirstSibling();
            routeSegments.Add(segment);
        }

        // ------------------------------------------------------- nameplates
        private List<ArcadeCarController> RivalCars()
        {
            var rivals = new List<ArcadeCarController>();
            foreach (var car in FindObjectsByType<ArcadeCarController>(
                         FindObjectsSortMode.None))
            {
                if (car != null && car != player && !car.CompareTag("Player"))
                    rivals.Add(car);
            }
            rivals.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return rivals;
        }

        private void UpdateNameplates()
        {
            if (Time.unscaledTime >= nextPlateScan)
            {
                nextPlateScan = Time.unscaledTime + 0.5f;
                SyncNameplates();
            }
            var camera = Camera.main;
            if (camera == null) return;

            if (Time.unscaledTime >= nextOcclusionScan)
            {
                nextOcclusionScan = Time.unscaledTime + 0.1f;
                foreach (var plate in nameplates)
                    plate.Occluded = IsOccluded(camera, plate.Car);
            }

            foreach (var plate in nameplates)
            {
                if (plate.Car == null)
                {
                    plate.Root.gameObject.SetActive(false);
                    continue;
                }
                var world = plate.Car.transform.position + Vector3.up * 2.1f;
                var screen = camera.WorldToScreenPoint(world);
                var distance = Vector3.Distance(
                    camera.transform.position, plate.Car.transform.position);
                var alpha = screen.z > 0f
                    ? PolishHudPolicy.NameplateAlpha(distance, plate.Occluded)
                    : 0f;
                var visible = alpha > 0.02f &&
                              race.Phase == RaceRoundPhase.Racing;
                if (plate.Root.gameObject.activeSelf != visible)
                    plate.Root.gameObject.SetActive(visible);
                if (!visible) continue;

                // Screen -> safe-root local space (root size varies with
                // aspect; assuming 1280x720 misplaced plates on taller
                // and wider phones).
                var safe = Screen.safeArea;
                var reference = new Vector2(
                    (screen.x - safe.xMin) / Mathf.Max(1f, safe.width) *
                        root.rect.width,
                    (screen.y - safe.yMin) / Mathf.Max(1f, safe.height) *
                        root.rect.height);
                plate.Root.anchoredPosition = reference;
                plate.Root.localScale = Vector3.one *
                    PolishHudPolicy.NameplateScale(distance);
                var position = race.PositionOf(plate.Car);
                plate.Label.text = RuntimeLocalization.Display(
                    PolishHudPolicy.RivalName(plate.RivalIndex,
                        RuntimeLocalization.IsRtl) +
                    (position > 0 ? "  P" + position : string.Empty));
                var textColor = plate.Label.color;
                textColor.a = alpha;
                plate.Label.color = textColor;
                plate.Backing.color = new Color(0.02f, 0.02f, 0.06f,
                    alpha * 0.45f);
            }
        }

        private bool IsOccluded(Camera camera, ArcadeCarController car)
        {
            if (car == null) return true;
            var origin = camera.transform.position;
            var target = car.transform.position + Vector3.up * 1.0f;
            var delta = target - origin;
            var distance = delta.magnitude;
            if (distance < 3f) return false;
            var hits = Physics.RaycastNonAlloc(origin, delta / distance,
                occlusionHits, distance - 2.2f);
            for (var i = 0; i < hits; i++)
            {
                var hit = occlusionHits[i];
                if (hit.collider == null) continue;
                if (hit.collider.transform.IsChildOf(car.transform)) continue;
                if (player != null &&
                    hit.collider.transform.IsChildOf(player.transform))
                    continue;
                return true;
            }
            return false;
        }

        private void SyncNameplates()
        {
            var rivals = RivalCars();
            cachedRivals.Clear();
            cachedRivals.AddRange(rivals);
            // Drop plates for cars that left (stage change).
            for (var i = nameplates.Count - 1; i >= 0; i--)
            {
                if (nameplates[i].Car == null || !rivals.Contains(nameplates[i].Car))
                {
                    Destroy(nameplates[i].Root.gameObject);
                    nameplates.RemoveAt(i);
                }
            }
            for (var i = 0; i < rivals.Count; i++)
            {
                var exists = false;
                foreach (var plate in nameplates)
                    if (plate.Car == rivals[i]) { exists = true; break; }
                if (exists) continue;
                var backing = PolishUiKit.Image(root, "Rival Nameplate",
                    new Color(0.02f, 0.02f, 0.06f, 0.45f));
                PolishUiKit.Place(backing.rectTransform,
                    new Vector2(640f, 500f), new Vector2(96f, 24f));
                var label = PolishUiKit.Label(backing.transform,
                    "Nameplate Text", 15, Color.white);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = Vector2.zero;
                label.rectTransform.offsetMax = Vector2.zero;
                nameplates.Add(new Nameplate
                {
                    Car = rivals[i],
                    Root = backing.rectTransform,
                    Label = label,
                    Backing = backing,
                    RivalIndex = i,
                });
            }
        }

        // ------------------------------------------------------------ build
        private bool ResolveRuntime()
        {
            if ((player == null || race == null) &&
                Time.unscaledTime < nextResolveScan)
                return player != null && race != null;
            nextResolveScan = Time.unscaledTime + 0.25f;
            if (player == null)
            {
                var hero = GameObject.Find("PLAYER HERO — AFAREET");
                if (hero != null) player = hero.GetComponent<ArcadeCarController>();
            }
            if (race == null) race = FindFirstObjectByType<RaceDirector>();
            if (player != null && playerTracker == null)
            {
                playerTracker = player.GetComponent<RacerCheckpointTracker>();
                if (playerTracker != null)
                    playerTracker.CheckpointAccepted += OnCheckpointAccepted;
            }
            return player != null && race != null;
        }

        private void Build()
        {
            root = PolishUiKit.CreateCanvas(transform, "Polish HUD Canvas", 55);
            BuildGauge();
            BuildPopSplitWrongWay();
            BuildStartLights();
            BuildMinimap();
        }

        private void BuildGauge()
        {
            // Compact speedo bottom-right above DRIFT/SPIRIT, corner
            // anchored so it hugs the safe right edge at any aspect
            // (absolute Place() left it floating on wider phones).
            var rect = PolishHudPolicy.GaugeRect;
            var backing = PolishUiKit.Image(root, "Speedometer",
                new Color(0.018f, 0.012f, 0.045f,
                    RaceHudLayoutPolicy.GlassAlpha));
            AnchorCorner(backing.rectTransform, new Vector2(1f, 0f),
                new Vector2(-(RaceHudLayoutPolicy.EdgeMargin + rect.width * .5f),
                    rect.yMin + rect.height * .5f),
                rect.size);
            gaugeRoot = backing.rectTransform;

            var arcBack = PolishUiKit.Image(gaugeRoot, "Gauge Arc Back",
                new Color(1f, 1f, 1f, 0.14f));
            arcBack.sprite = PolishUiKit.Ring();
            PolishUiKit.PlaceInParent(arcBack.rectTransform,
                new Vector2(0f, 14f), new Vector2(76f, 76f));

            arcFill = PolishUiKit.Image(gaugeRoot, "Gauge Arc Fill",
                new Color(0.10f, 0.75f, 1f));
            arcFill.sprite = PolishUiKit.Ring();
            arcFill.type = Image.Type.Filled;
            arcFill.fillMethod = Image.FillMethod.Radial360;
            arcFill.fillOrigin = (int)Image.Origin360.Bottom;
            arcFill.fillClockwise = true;
            PolishUiKit.PlaceInParent(arcFill.rectTransform,
                new Vector2(0f, 14f), new Vector2(76f, 76f));
            // Rotate so the fill starts at the needle's zero (down-left)
            // and sweeps clockwise across the top.
            arcFill.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 135f);

            var needleImage = PolishUiKit.Image(gaugeRoot, "Gauge Needle",
                new Color(1f, 0.55f, 0.10f));
            // Pivot at the hub: needle quad extends +Y from centre.
            needle = needleImage.rectTransform;
            needle.anchorMin = needle.anchorMax = new Vector2(0.5f, 0.5f);
            needle.pivot = new Vector2(0.5f, 0f);
            needle.anchoredPosition = new Vector2(0f, 14f);
            needle.sizeDelta = new Vector2(4f, 32f);

            var hub = PolishUiKit.Image(gaugeRoot, "Gauge Hub", Color.white);
            hub.sprite = PolishUiKit.Disc();
            PolishUiKit.PlaceInParent(hub.rectTransform,
                new Vector2(0f, 14f), new Vector2(11f, 11f));

            digitalSpeed = PolishUiKit.Label(gaugeRoot, "Digital Speed", 26,
                Color.white);
            PolishUiKit.PlaceInParent(digitalSpeed.rectTransform,
                new Vector2(-13f, -19f), new Vector2(78f, 32f));
            var unit = PolishUiKit.Label(gaugeRoot, "Speed Unit", 11,
                new Color(0.75f, 0.85f, 1f));
            unit.text = RuntimeLocalization.Text("speed_unit");
            PolishUiKit.PlaceInParent(unit.rectTransform,
                new Vector2(40f, -23f), new Vector2(38f, 18f));

            // Spirit bar integrated into the speedo foot.
            nitroFill = BuildBar(gaugeRoot, "Nitro", new Vector2(0f, -43f),
                new Color(0.62f, 0.20f, 1f));
            nitroLabel = PolishUiKit.Label(gaugeRoot, "Nitro Label", 12,
                new Color(0.92f, 0.85f, 1f));
            PolishUiKit.PlaceInParent(nitroLabel.rectTransform,
                new Vector2(0f, -43f), new Vector2(116f, 18f));
        }

        private static Image BuildBar(Transform parent, string name,
            Vector2 centre, Color color)
        {
            var bg = PolishUiKit.Image(parent, name + " Bar BG",
                new Color(0.03f, 0.02f, 0.08f, 0.55f));
            PolishUiKit.PlaceInParent(bg.rectTransform, centre,
                new Vector2(112f, 11f));
            var fill = PolishUiKit.Image(bg.transform, name + " Bar Fill", color);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.rectTransform.anchorMin = Vector2.zero;
            fill.rectTransform.anchorMax = Vector2.one;
            fill.rectTransform.offsetMin = fill.rectTransform.offsetMax =
                Vector2.zero;
            return fill;
        }

        private void BuildPopSplitWrongWay()
        {
            positionPop = PolishUiKit.Label(root, "Position Pop", 28,
                new Color(0.35f, 1f, 0.55f));
            AnchorCorner(positionPop.rectTransform, new Vector2(.5f, 1f),
                new Vector2(0f, -168f), new Vector2(280f, 40f));
            positionPop.gameObject.SetActive(false);

            splitFlash = PolishUiKit.Label(root, "Checkpoint Split", 24,
                Color.white);
            AnchorCorner(splitFlash.rectTransform, new Vector2(.5f, 1f),
                new Vector2(0f, -208f), new Vector2(260f, 36f));
            splitFlash.gameObject.SetActive(false);

            // Pulsing frame edges (top/bottom/left/right), text stays with
            // the production wrong-way banner. Stretch-anchored so they
            // hug the safe edges at any aspect.
            var edgeAnchors = new[]
            {
                (new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -3f), new Vector2(0f, 6f)),
                (new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 3f), new Vector2(0f, 6f)),
                (new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(3f, 0f), new Vector2(6f, 0f)),
                (new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(-3f, 0f), new Vector2(6f, 0f)),
            };
            for (var i = 0; i < edgeAnchors.Length; i++)
            {
                wrongWayEdges[i] = PolishUiKit.Image(root,
                    "Wrong Way Edge " + i, new Color(1f, 0.16f, 0.10f, 0.4f));
                var edge = wrongWayEdges[i].rectTransform;
                edge.anchorMin = edgeAnchors[i].Item1;
                edge.anchorMax = edgeAnchors[i].Item2;
                edge.pivot = new Vector2(.5f, .5f);
                edge.anchoredPosition = edgeAnchors[i].Item3;
                edge.sizeDelta = edgeAnchors[i].Item4;
                wrongWayEdges[i].gameObject.SetActive(false);
            }
        }

        private void BuildStartLights()
        {
            var rect = PolishHudPolicy.StartLightsRect;
            var backing = PolishUiKit.Image(root, "Start Lights",
                new Color(0.01f, 0.01f, 0.03f, 0.55f));
            AnchorCorner(backing.rectTransform, new Vector2(.5f, 1f),
                new Vector2(0f, -(720f - rect.center.y)), rect.size);
            lightsRoot = backing.rectTransform;
            for (var i = 0; i < redLamps.Length; i++)
            {
                redLamps[i] = PolishUiKit.Image(lightsRoot, "Red Lamp " + (i + 1),
                    new Color(0.28f, 0.06f, 0.06f, 0.9f));
                redLamps[i].sprite = PolishUiKit.Disc();
                PolishUiKit.PlaceInParent(redLamps[i].rectTransform,
                    new Vector2(-84f + i * 50f, 0f), new Vector2(38f, 38f));
            }
            greenLamp = PolishUiKit.Image(lightsRoot, "Green Lamp",
                new Color(0.06f, 0.24f, 0.12f, 0.9f));
            greenLamp.sprite = PolishUiKit.Disc();
            PolishUiKit.PlaceInParent(greenLamp.rectTransform,
                new Vector2(84f, 0f), new Vector2(42f, 42f));
            lightsRoot.gameObject.SetActive(false);
        }

        private void BuildMinimap()
        {
            var rect = PolishHudPolicy.MinimapRect;
            var backing = PolishUiKit.Image(root, "Minimap",
                new Color(0.018f, 0.012f, 0.045f,
                    RaceHudLayoutPolicy.GlassAlpha));
            AnchorCorner(backing.rectTransform, new Vector2(0f, 1f),
                new Vector2(RaceHudLayoutPolicy.EdgeMargin + rect.width * .5f,
                    -(RaceHudLayoutPolicy.TopMargin + rect.height * .5f)),
                rect.size);
            minimapRoot = backing.rectTransform;

            var plot = new GameObject("Minimap Plot", typeof(RectTransform))
                .GetComponent<RectTransform>();
            plot.SetParent(minimapRoot, false);
            plot.anchorMin = plot.anchorMax = new Vector2(0.5f, 0.5f);
            plot.pivot = new Vector2(0.5f, 0.5f);
            plot.anchoredPosition = new Vector2(0f, 11f);
            plot.sizeDelta = new Vector2(rect.width - 14f, rect.height - 36f);
            minimapPlot = plot;

            checkpointDot = Dot("Checkpoint Dot",
                new Color(1f, 0.85f, 0.20f), 11f);
            for (var i = 0; i < 6; i++)
                rivalDots.Add(Dot("Rival Dot " + (i + 1),
                    new Color(1f, 0.40f, 0.30f), 8f));
            playerDot = Dot("Player Dot", new Color(0.35f, 1f, 0.55f), 11f);

            // Position + stage header strip at the minimap foot.
            minimapLabel = PolishUiKit.Label(minimapRoot, "Minimap Stage", 13,
                new Color(0.9f, 0.94f, 1f));
            PolishUiKit.PlaceInParent(minimapLabel.rectTransform,
                new Vector2(0f, -rect.height * 0.5f + 11f),
                new Vector2(rect.width - 8f, 20f));
            minimapRoot.gameObject.SetActive(false);
        }

        /// <summary>Anchors a rect by its centre relative to a safe-root
        /// corner/edge (anchor 0/0.5/1 per axis), so corner furniture
        /// hugs the safe area on 16:9 and taller/wider phones alike
        /// instead of assuming a 1280x720 canvas.</summary>
        private static void AnchorCorner(RectTransform rect, Vector2 anchor,
            Vector2 centreOffset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = centreOffset;
            rect.sizeDelta = size;
        }

        private Image Dot(string name, Color color, float size)
        {
            var dot = PolishUiKit.Image(minimapPlot, name, color);
            dot.sprite = PolishUiKit.Disc();
            PolishUiKit.PlaceInParent(dot.rectTransform, Vector2.zero,
                new Vector2(size, size));
            return dot;
        }

        // ------------------------------------------------ legacy declutter
        /// <summary>
        /// Drives the pre-g95 hardcoded overlays (Menu mode banner +
        /// photo button, Content toast) from the shared layout policy
        /// without editing their files (outside this slice's ownership).
        /// All values are absolute, so re-applying every frame is
        /// idempotent and the banner fade stays smooth.
        /// </summary>
        private void ApplyLegacyDeclutter()
        {
            if ((legacyBanner == null || legacyPhoto == null ||
                 legacyToast == null) &&
                Time.unscaledTime >= nextLegacySearch)
            {
                nextLegacySearch = Time.unscaledTime + 0.5f;
                FindLegacyOverlays();
            }
            ApplyLegacyBanner();
            ApplyLegacyPhoto();
            if (legacyToast != null)
                legacyToast.localScale = Vector3.one * 0.8f;
        }

        private void FindLegacyOverlays()
        {
            if (legacyBanner == null)
            {
                var banner = GameObject.Find("Mode Banner");
                if (banner != null)
                {
                    legacyBanner = banner.GetComponent<RectTransform>();
                    legacyBannerGroup =
                        banner.GetComponent<CanvasGroup>() ??
                        banner.AddComponent<CanvasGroup>();
                    legacyBannerGroup.blocksRaycasts = false;
                    legacyBannerGroup.interactable = false;
                    var background = banner.transform.Find("Background");
                    if (background != null)
                        legacyBannerBackground =
                            background.GetComponent<Image>();
                    var title = banner.transform.Find("Mode Title");
                    if (title != null)
                        legacyBannerTitle = title.GetComponent<Text>();
                    var detail = banner.transform.Find("Mode Detail");
                    if (detail != null)
                        legacyBannerDetail = detail.GetComponent<Text>();
                }
            }
            if (legacyPhoto == null)
            {
                // Inactive until racing, so this finds it once it shows.
                var photo = GameObject.Find("Photo Button");
                if (photo != null)
                    legacyPhoto = photo.GetComponent<RectTransform>();
            }
            if (legacyToast == null)
            {
                var toast = GameObject.Find("Toast Card");
                if (toast != null)
                    legacyToast = toast.GetComponent<RectTransform>();
            }
        }

        private void ApplyLegacyBanner()
        {
            if (legacyBanner == null || race == null)
                return;
            var presentation = RaceUiPresentationPolicy.ResolveBanner(
                race.Phase, race.IsPaused, race.RaceTime);
            legacyBanner.anchorMin = legacyBanner.anchorMax =
                new Vector2(.5f, 1f);
            legacyBanner.pivot = new Vector2(.5f, 1f);
            legacyBanner.anchoredPosition = new Vector2(0f, -10f);
            legacyBanner.sizeDelta = new Vector2(
                presentation.Width, presentation.Height);
            if (legacyBannerGroup != null)
                legacyBannerGroup.alpha = presentation.Alpha;
            if (legacyBannerBackground != null)
            {
                var bg = legacyBannerBackground.rectTransform;
                bg.anchorMin = bg.anchorMax = new Vector2(.5f, .5f);
                bg.pivot = new Vector2(.5f, .5f);
                bg.anchoredPosition = Vector2.zero;
                bg.sizeDelta = legacyBanner.sizeDelta;
                legacyBannerBackground.color =
                    new Color(.02f, .01f, .08f, .5f);
            }
            if (legacyBannerTitle != null)
            {
                if (legacyBannerTitle.gameObject.activeSelf !=
                    presentation.TitleVisible)
                    legacyBannerTitle.gameObject.SetActive(
                        presentation.TitleVisible);
                legacyBannerTitle.fontSize = 17;
                legacyBannerTitle.resizeTextMaxSize = 17;
                PlaceLegacyText(legacyBannerTitle.rectTransform,
                    new Vector2(0f, presentation.Height * .5f - 15f),
                    new Vector2(presentation.Width - 20f, 26f));
            }
            if (legacyBannerDetail != null)
            {
                legacyBannerDetail.fontSize = 15;
                legacyBannerDetail.resizeTextMaxSize = 15;
                PlaceLegacyText(legacyBannerDetail.rectTransform,
                    new Vector2(0f, presentation.TitleVisible
                        ? -presentation.Height * .5f + 14f
                        : 0f),
                    new Vector2(presentation.Width - 20f, 24f));
            }
        }

        private static void PlaceLegacyText(RectTransform rect,
            Vector2 centre, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
            rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = centre;
            rect.sizeDelta = size;
        }

        private void ApplyLegacyPhoto()
        {
            if (legacyPhoto == null)
                return;
            // Hit rect 104x84 anchored to the safe top-right corner,
            // tiling against the pause hit rect; the parent image goes
            // transparent and a small 64x40 glass visual (rim + fill)
            // is drawn centred inside it, label on top. The overlay's
            // own pointer check uses this rect, so the padded hit area
            // is real input area, not just policy fiction.
            var hit = RaceHudLayoutPolicy.PhotoButtonRect;
            var visual = RaceHudLayoutPolicy.PhotoVisualRect;
            legacyPhoto.anchorMin = legacyPhoto.anchorMax =
                new Vector2(1f, 1f);
            legacyPhoto.pivot = new Vector2(.5f, .5f);
            legacyPhoto.anchoredPosition = new Vector2(
                -(RaceHudLayoutPolicy.ReferenceWidth - hit.center.x),
                -(RaceHudLayoutPolicy.ReferenceHeight - hit.center.y));
            legacyPhoto.sizeDelta = hit.size;
            var parentImage = legacyPhoto.GetComponent<Image>();
            if (parentImage != null)
                parentImage.color = Color.clear;

            EnsureLegacyPhotoGlass(visual.size);
            var label = legacyPhoto.Find("Photo Button Label");
            if (label != null)
            {
                var text = label.GetComponent<Text>();
                if (text != null)
                {
                    text.fontSize = 13;
                    text.resizeTextMaxSize = 13;
                }
                PlaceLegacyText(label.GetComponent<RectTransform>(),
                    Vector2.zero, new Vector2(visual.width - 4f, 36f));
                label.SetAsLastSibling();
            }
        }

        private void EnsureLegacyPhotoGlass(Vector2 visualSize)
        {
            if (legacyPhoto.Find("Hud Glass") != null)
                return;
            var rim = PolishUiKit.Image(legacyPhoto, "Hud Rim",
                new Color(.35f, .75f, 1f, RaceHudLayoutPolicy.RimAlpha));
            PlaceLegacyText(rim.rectTransform, Vector2.zero,
                visualSize + new Vector2(2f, 2f));
            rim.transform.SetAsFirstSibling();
            var glass = PolishUiKit.Image(legacyPhoto, "Hud Glass",
                new Color(.02f, .015f, .06f,
                    RaceHudLayoutPolicy.GlassAlpha));
            PlaceLegacyText(glass.rectTransform, Vector2.zero, visualSize);
            glass.transform.SetSiblingIndex(1);
        }
    }
}
