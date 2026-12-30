using System;
using System.Collections.Generic;
using System.Reflection;

namespace Afareet.Progression
{
    /// <summary>One point of a stage's stylized route-preview polyline, in
    /// normalized card space (0..1 on both axes, y up).</summary>
    public readonly struct StagePreviewPoint
    {
        public float X { get; }
        public float Y { get; }

        public StagePreviewPoint(float x, float y)
        {
            X = x;
            Y = y;
        }
    }

    /// <summary>
    /// Static definition of one selectable stage. Pure data: the track
    /// builder itself lives in the World assembly and is referenced only by
    /// <see cref="BuilderTypeName"/>, resolved by reflection at runtime
    /// (<see cref="StageBuilderResolver"/>), so this registry compiles and
    /// the game runs before/without any given stage builder existing.
    ///
    /// CONTRACT for stage builder types (one per stage, owned by the stage
    /// workers under Scripts/World/Stages/):
    ///   - Type name exactly matches BuilderTypeName's short name
    ///     (e.g. NileCornicheStage), in any namespace under Afareet.World.
    ///   - public static TrackRuntime Build(Transform parent)
    ///     returning a TrackRuntime whose Waypoints are ordered around the
    ///     loop, named "Waypoint 00", "Waypoint 01", ... (traffic,
    ///     guidance and boundary passes discover the route by that name),
    ///     with waypoint 0 at the start/finish line facing race direction.
    ///   - Optional: public static Vector2[] PreviewRoutePoints() (or
    ///     Vector3[] / float[] of x,y pairs) with the route polyline in
    ///     world XZ; the select screen normalizes it into the card minimap.
    ///     Without it the stylized PreviewRoute below is drawn instead.
    /// </summary>
    public sealed class StageDefinition
    {
        public string Id { get; }
        public string ArabicName { get; }
        public string EnglishName { get; }
        /// <summary>1 (easiest) .. 5 (hardest), shown as pips on the card.</summary>
        public int Difficulty { get; }
        /// <summary>Total stars that auto-unlock the stage (0 = always open).</summary>
        public int UnlockStars { get; }
        /// <summary>Coin price to buy the unlock early (0 = not buyable/free).</summary>
        public int UnlockCoins { get; }
        /// <summary>Multiplier on rival base pace (see RivalPacePolicy).</summary>
        public float RivalPaceScale { get; }
        /// <summary>Multiplier on ambient traffic count (1 = baseline pool).</summary>
        public float TrafficDensity { get; }
        public string BuilderTypeName { get; }
        public IReadOnlyList<StagePreviewPoint> PreviewRoute { get; }

        public StageDefinition(
            string id, string arabicName, string englishName, int difficulty,
            int unlockStars, int unlockCoins, float rivalPaceScale,
            float trafficDensity, string builderTypeName,
            IReadOnlyList<StagePreviewPoint> previewRoute)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("Stage id is required.", nameof(id));
            Id = id;
            ArabicName = arabicName ?? id;
            EnglishName = englishName ?? id;
            Difficulty = difficulty < 1 ? 1 : difficulty > 5 ? 5 : difficulty;
            UnlockStars = Math.Max(0, unlockStars);
            UnlockCoins = Math.Max(0, unlockCoins);
            RivalPaceScale = ClampScale(rivalPaceScale, 0.85f, 1.15f);
            TrafficDensity = ClampScale(trafficDensity, 0.3f, 1.6f);
            BuilderTypeName = builderTypeName ?? string.Empty;
            PreviewRoute = previewRoute ?? Array.Empty<StagePreviewPoint>();
        }

        public string DisplayName(bool arabic) => arabic ? ArabicName : EnglishName;

        private static float ClampScale(float value, float min, float max)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                return 1f;
            return value < min ? min : value > max ? max : value;
        }
    }

    /// <summary>
    /// The five career stages in play order. Stage 1 is the existing Cairo
    /// night track; stages 2-5 are built by the per-stage workers and are
    /// picked up purely through BuilderTypeName reflection.
    /// </summary>
    public static class StageRegistry
    {
        public const string CairoNightId = "cairo_night";
        public const string NileCornicheId = "nile_corniche";
        public const string DowntownId = "downtown";
        public const string GizaId = "giza";
        public const string RingRoadId = "ring_road";

        public static readonly IReadOnlyList<StageDefinition> All = new[]
        {
            new StageDefinition(
                CairoNightId,
                "\u0639\u0641\u0627\u0631\u064a\u062a \u0627\u0644\u0623\u0633\u0641\u0644\u062a",
                "Cairo Night \u2014 Spirit Circuit",
                difficulty: 1, unlockStars: 0, unlockCoins: 0,
                rivalPaceScale: 1.00f, trafficDensity: 1.00f,
                builderTypeName: "Afareet.World.CairoTrackBuilder",
                previewRoute: Route(
                    .18f, .30f, .30f, .16f, .55f, .14f, .78f, .24f,
                    .86f, .48f, .76f, .74f, .52f, .86f, .28f, .78f,
                    .14f, .56f)),
            new StageDefinition(
                NileCornicheId,
                "\u0643\u0648\u0631\u0646\u064a\u0634 \u0627\u0644\u0646\u064a\u0644",
                "Nile Corniche",
                difficulty: 2, unlockStars: 1, unlockCoins: 400,
                rivalPaceScale: 1.03f, trafficDensity: 0.80f,
                builderTypeName: "Afareet.World.Stages.NileCornicheStage",
                previewRoute: Route(
                    .14f, .18f, .30f, .30f, .34f, .52f, .48f, .66f,
                    .70f, .70f, .84f, .58f, .80f, .36f, .58f, .24f,
                    .36f, .14f)),
            new StageDefinition(
                DowntownId,
                "\u0648\u0633\u0637 \u0627\u0644\u0628\u0644\u062f",
                "Downtown Cairo",
                difficulty: 3, unlockStars: 4, unlockCoins: 1000,
                rivalPaceScale: 1.06f, trafficDensity: 1.30f,
                builderTypeName: "Afareet.World.Stages.DowntownStage",
                previewRoute: Route(
                    .16f, .22f, .16f, .62f, .38f, .62f, .38f, .82f,
                    .66f, .82f, .66f, .44f, .86f, .44f, .86f, .18f,
                    .46f, .18f)),
            new StageDefinition(
                GizaId,
                "\u0627\u0644\u0623\u0647\u0631\u0627\u0645\u0627\u062a \u0648\u0627\u0644\u062c\u064a\u0632\u0629",
                "Pyramids of Giza",
                difficulty: 3, unlockStars: 7, unlockCoins: 2000,
                rivalPaceScale: 1.06f, trafficDensity: 0.70f,
                builderTypeName: "Afareet.World.Stages.GizaStage",
                previewRoute: Route(
                    .12f, .34f, .34f, .18f, .62f, .22f, .84f, .40f,
                    .78f, .68f, .54f, .84f, .30f, .76f, .14f, .58f)),
            new StageDefinition(
                RingRoadId,
                "\u0627\u0644\u0637\u0631\u064a\u0642 \u0627\u0644\u062f\u0627\u0626\u0631\u064a",
                "Ring Road",
                difficulty: 4, unlockStars: 10, unlockCoins: 3000,
                rivalPaceScale: 1.10f, trafficDensity: 1.50f,
                builderTypeName: "Afareet.World.Stages.RingRoadStage",
                previewRoute: Route(
                    .50f, .12f, .78f, .20f, .90f, .46f, .80f, .76f,
                    .52f, .88f, .24f, .78f, .12f, .50f, .24f, .22f))
        };

        public static StageDefinition Default => All[0];

        public static StageDefinition Find(string stageId)
        {
            if (!string.IsNullOrWhiteSpace(stageId))
            {
                for (var i = 0; i < All.Count; i++)
                {
                    if (string.Equals(All[i].Id, stageId, StringComparison.Ordinal))
                        return All[i];
                }
            }
            return null;
        }

        public static StageDefinition FindOrDefault(string stageId) =>
            Find(stageId) ?? Default;

        public static int IndexOf(string stageId)
        {
            for (var i = 0; i < All.Count; i++)
            {
                if (string.Equals(All[i].Id, stageId, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        private static StagePreviewPoint[] Route(params float[] xy)
        {
            var points = new StagePreviewPoint[xy.Length / 2];
            for (var i = 0; i < points.Length; i++)
                points[i] = new StagePreviewPoint(xy[i * 2], xy[i * 2 + 1]);
            return points;
        }
    }

    /// <summary>
    /// Unlock rules: a stage is open when it needs no stars, when the
    /// player's total stars reach its gate, or when its unlock was bought
    /// with coins (persisted in <see cref="StageCareerState"/>). Buying is
    /// the early-access path; stars remain the free path, so no stage can
    /// soft-lock behind the wallet. Gates were only ever lowered in the
    /// playtest rebalance (see StageEconomyPolicy), so a save that had a
    /// stage open under the old gates keeps it open: grandfathering is
    /// structural, not a migration.
    /// </summary>
    public static class StageUnlockPolicy
    {
        public static bool IsUnlocked(
            StageDefinition definition, int totalStars, StageCareerState state)
        {
            if (definition == null)
                return false;
            if (definition.UnlockStars <= 0)
                return true;
            if (totalStars >= definition.UnlockStars)
                return true;
            return state != null && state.HasPurchased(definition.Id);
        }

        public static bool CanPurchase(
            StageDefinition definition, int totalStars, int coins,
            StageCareerState state)
        {
            return definition != null &&
                   definition.UnlockCoins > 0 &&
                   !IsUnlocked(definition, totalStars, state) &&
                   coins >= definition.UnlockCoins;
        }

        public static int MissingStars(StageDefinition definition, int totalStars) =>
            definition == null ? 0 : Math.Max(0, definition.UnlockStars - totalStars);

        public static int MissingCoins(StageDefinition definition, int coins) =>
            definition == null ? 0 : Math.Max(0, definition.UnlockCoins - coins);

        /// <summary>
        /// Stars counted toward gates: the better of the chapter-career
        /// total and the per-stage best-stars total. One race settles into
        /// both ledgers, so summing them would double-count the same win.
        /// </summary>
        public static int TotalStarsForUnlock(int careerStars, StageCareerState state) =>
            Math.Max(Math.Max(0, careerStars), state?.TotalBestStars ?? 0);
    }

    /// <summary>
    /// Per-stage career record: bought unlocks, best stars/position and run
    /// count per stage, plus the last selected stage. Immutable-ish: every
    /// mutation returns a new state, mirroring PlayerProfileState.
    /// </summary>
    public sealed class StageCareerState
    {
        private readonly HashSet<string> purchasedStageIds;
        private readonly Dictionary<string, int> bestStarsByStage;
        private readonly Dictionary<string, int> bestPositionByStage;
        private readonly Dictionary<string, int> runsByStage;

        public string SelectedStageId { get; }

        public StageCareerState(
            string selectedStageId,
            IEnumerable<string> purchasedStageIds,
            IDictionary<string, int> bestStarsByStage,
            IDictionary<string, int> bestPositionByStage,
            IDictionary<string, int> runsByStage)
        {
            SelectedStageId = StageRegistry.Find(selectedStageId)?.Id
                              ?? StageRegistry.Default.Id;
            this.purchasedStageIds = new HashSet<string>(StringComparer.Ordinal);
            if (purchasedStageIds != null)
            {
                foreach (var id in purchasedStageIds)
                {
                    if (StageRegistry.Find(id) != null)
                        this.purchasedStageIds.Add(id);
                }
            }
            this.bestStarsByStage = CopyKnown(bestStarsByStage, 0, 3);
            this.bestPositionByStage = CopyKnown(bestPositionByStage, 1, 99);
            this.runsByStage = CopyKnown(runsByStage, 0, int.MaxValue);
        }

        public static StageCareerState Empty() =>
            new StageCareerState(null, null, null, null, null);

        public IReadOnlyCollection<string> PurchasedStageIds => purchasedStageIds;
        public IReadOnlyDictionary<string, int> BestStarsByStage => bestStarsByStage;
        public IReadOnlyDictionary<string, int> BestPositionByStage => bestPositionByStage;
        public IReadOnlyDictionary<string, int> RunsByStage => runsByStage;

        public bool HasPurchased(string stageId) =>
            stageId != null && purchasedStageIds.Contains(stageId);

        public int BestStarsFor(string stageId) =>
            stageId != null && bestStarsByStage.TryGetValue(stageId, out var stars)
                ? stars : 0;

        public int BestPositionFor(string stageId) =>
            stageId != null && bestPositionByStage.TryGetValue(stageId, out var position)
                ? position : 0;

        public int RunsFor(string stageId) =>
            stageId != null && runsByStage.TryGetValue(stageId, out var runs)
                ? runs : 0;

        public int TotalBestStars
        {
            get
            {
                var total = 0;
                foreach (var pair in bestStarsByStage)
                    total += pair.Value;
                return total;
            }
        }

        public StageCareerState WithSelectedStage(string stageId) =>
            new StageCareerState(
                stageId, purchasedStageIds, bestStarsByStage,
                bestPositionByStage, runsByStage);

        public StageCareerState WithPurchased(string stageId)
        {
            var purchased = new HashSet<string>(purchasedStageIds, StringComparer.Ordinal);
            if (StageRegistry.Find(stageId) != null)
                purchased.Add(stageId);
            return new StageCareerState(
                SelectedStageId, purchased, bestStarsByStage,
                bestPositionByStage, runsByStage);
        }

        /// <summary>
        /// Records one finished race on a stage. Best stars/position only
        /// ever improve; runs always count. Returns the new state and how
        /// many *new* best stars this result added (0 on a replay that did
        /// not improve), so callers can celebrate genuine progress only.
        /// </summary>
        public StageCareerState RecordResult(
            string stageId, int position, int starsEarned, out int newBestStars)
        {
            newBestStars = 0;
            if (StageRegistry.Find(stageId) == null)
                return this;

            var stars = new Dictionary<string, int>(bestStarsByStage);
            var positions = new Dictionary<string, int>(bestPositionByStage);
            var runs = new Dictionary<string, int>(runsByStage);

            var clampedStars = starsEarned < 0 ? 0 : starsEarned > 3 ? 3 : starsEarned;
            var previousBest = BestStarsFor(stageId);
            if (clampedStars > previousBest)
            {
                stars[stageId] = clampedStars;
                newBestStars = clampedStars - previousBest;
            }
            if (position >= 1)
            {
                var previousPosition = BestPositionFor(stageId);
                if (previousPosition == 0 || position < previousPosition)
                    positions[stageId] = position;
            }
            runs[stageId] = RunsFor(stageId) + 1;

            return new StageCareerState(
                SelectedStageId, purchasedStageIds, stars, positions, runs);
        }

        private static Dictionary<string, int> CopyKnown(
            IDictionary<string, int> source, int min, int max)
        {
            var copy = new Dictionary<string, int>(StringComparer.Ordinal);
            if (source == null)
                return copy;
            foreach (var pair in source)
            {
                if (StageRegistry.Find(pair.Key) == null)
                    continue;
                copy[pair.Key] = pair.Value < min ? min : pair.Value > max ? max : pair.Value;
            }
            return copy;
        }
    }

    /// <summary>
    /// Additive, tolerant codec for <see cref="StageCareerState"/> stored
    /// under its own PlayerPrefs key, so existing profile/career saves are
    /// untouched. Format:
    ///   v1;selected=&lt;id&gt;;purchased=&lt;id&gt;,&lt;id&gt;;
    ///   stars=&lt;id&gt;:&lt;n&gt;,...;pos=&lt;id&gt;:&lt;n&gt;,...;runs=&lt;id&gt;:&lt;n&gt;,...
    /// Unknown keys/ids and malformed entries are skipped, never thrown:
    /// a newer build's extra fields must not wipe stage progress.
    /// </summary>
    public static class StageCareerCodec
    {
        public const string VersionTag = "v1";

        public static string Encode(StageCareerState state)
        {
            state = state ?? StageCareerState.Empty();
            var parts = new List<string>
            {
                VersionTag,
                "selected=" + state.SelectedStageId
            };
            if (state.PurchasedStageIds.Count > 0)
                parts.Add("purchased=" + string.Join(",", Sorted(state.PurchasedStageIds)));
            AppendMap(parts, "stars", state.BestStarsByStage);
            AppendMap(parts, "pos", state.BestPositionByStage);
            AppendMap(parts, "runs", state.RunsByStage);
            return string.Join(";", parts);
        }

        public static StageCareerState Decode(string encoded)
        {
            if (string.IsNullOrWhiteSpace(encoded))
                return StageCareerState.Empty();

            string selected = null;
            var purchased = new List<string>();
            var stars = new Dictionary<string, int>();
            var positions = new Dictionary<string, int>();
            var runs = new Dictionary<string, int>();

            foreach (var segment in encoded.Split(';'))
            {
                var trimmed = segment.Trim();
                if (trimmed.Length == 0 || trimmed == VersionTag)
                    continue;
                var equals = trimmed.IndexOf('=');
                if (equals <= 0)
                    continue;
                var key = trimmed.Substring(0, equals);
                var value = trimmed.Substring(equals + 1);
                switch (key)
                {
                    case "selected":
                        selected = value;
                        break;
                    case "purchased":
                        foreach (var id in value.Split(','))
                        {
                            if (id.Length > 0)
                                purchased.Add(id);
                        }
                        break;
                    case "stars": ParseMap(value, stars); break;
                    case "pos": ParseMap(value, positions); break;
                    case "runs": ParseMap(value, runs); break;
                    // Unknown keys: ignored for forward compatibility.
                }
            }

            return new StageCareerState(selected, purchased, stars, positions, runs);
        }

        private static List<string> Sorted(IEnumerable<string> ids)
        {
            var list = new List<string>(ids);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static void AppendMap(
            List<string> parts, string key, IReadOnlyDictionary<string, int> map)
        {
            if (map == null || map.Count == 0)
                return;
            var entries = new List<string>();
            foreach (var id in Sorted(map.Keys))
                entries.Add(id + ":" + map[id]);
            parts.Add(key + "=" + string.Join(",", entries));
        }

        private static void ParseMap(string value, Dictionary<string, int> target)
        {
            foreach (var entry in value.Split(','))
            {
                var colon = entry.IndexOf(':');
                if (colon <= 0)
                    continue;
                var id = entry.Substring(0, colon);
                if (int.TryParse(entry.Substring(colon + 1), out var number))
                    target[id] = number;
            }
        }
    }

    /// <summary>
    /// Reflection bridge to stage builders in the World assembly. Kept in
    /// Progression (System.Reflection only, no UnityEngine reference) so
    /// Core/UI/CareerRuntime can all resolve builders without a compile-time
    /// dependency on stage files that may not exist yet.
    /// </summary>
    public static class StageBuilderResolver
    {
        private static readonly Dictionary<string, Type> Cache =
            new Dictionary<string, Type>(StringComparer.Ordinal);

        /// <summary>
        /// Finds the builder type by full name first, then by short type
        /// name in any loaded assembly (preferring Afareet.World.*), so a
        /// stage worker's exact namespace choice cannot break wiring.
        /// </summary>
        public static bool TryResolveBuilderType(
            StageDefinition definition, out Type builderType)
        {
            builderType = null;
            if (definition == null || string.IsNullOrWhiteSpace(definition.BuilderTypeName))
                return false;
            if (Cache.TryGetValue(definition.BuilderTypeName, out builderType))
                return builderType != null;

            var wantedFull = definition.BuilderTypeName;
            var dot = wantedFull.LastIndexOf('.');
            var wantedShort = dot >= 0 ? wantedFull.Substring(dot + 1) : wantedFull;

            Type shortNameMatch = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = exception.Types;
                }
                catch
                {
                    continue;
                }
                foreach (var type in types)
                {
                    if (type == null || !type.IsClass)
                        continue;
                    if (string.Equals(type.FullName, wantedFull, StringComparison.Ordinal))
                    {
                        Cache[definition.BuilderTypeName] = type;
                        builderType = type;
                        return true;
                    }
                    if (string.Equals(type.Name, wantedShort, StringComparison.Ordinal) &&
                        HasBuildMethod(type))
                    {
                        // Prefer a World-namespace match; keep the first
                        // other match only as a fallback.
                        if (type.Namespace != null &&
                            type.Namespace.StartsWith("Afareet.World", StringComparison.Ordinal))
                        {
                            Cache[definition.BuilderTypeName] = type;
                            builderType = type;
                            return true;
                        }
                        shortNameMatch = shortNameMatch ?? type;
                    }
                }
            }

            Cache[definition.BuilderTypeName] = shortNameMatch;
            builderType = shortNameMatch;
            return builderType != null;
        }

        public static bool IsBuilderAvailable(StageDefinition definition) =>
            TryResolveBuilderType(definition, out var type) && HasBuildMethod(type);

        /// <summary>
        /// Invokes the builder's public static Build(parent) and returns
        /// its result (a TrackRuntime in the World assembly) as object so
        /// this assembly needs no World reference. The caller casts.
        /// </summary>
        public static bool TryBuildTrack(
            StageDefinition definition, object parent, out object trackRuntime,
            out string failureReason)
        {
            trackRuntime = null;
            failureReason = null;
            if (!TryResolveBuilderType(definition, out var type))
            {
                failureReason = "builder-type-missing:" +
                                (definition?.BuilderTypeName ?? "null");
                return false;
            }
            var build = FindBuildMethod(type);
            if (build == null)
            {
                failureReason = "builder-build-method-missing:" + type.FullName;
                return false;
            }
            try
            {
                trackRuntime = build.Invoke(null, new[] { parent });
            }
            catch (TargetInvocationException exception)
            {
                failureReason = "builder-threw:" +
                                (exception.InnerException?.GetType().Name ?? "unknown");
                return false;
            }
            if (trackRuntime == null)
            {
                failureReason = "builder-returned-null:" + type.FullName;
                return false;
            }
            return true;
        }

        /// <summary>
        /// Optional real route polyline from the builder's public static
        /// PreviewRoutePoints(), accepted as Vector2[]/Vector3[] (x,z) or
        /// float[] x,y pairs, normalized into 0.08..0.92 card space.
        /// Returns null when the builder offers none; the card then draws
        /// the registry's stylized PreviewRoute.
        /// </summary>
        public static StagePreviewPoint[] TryGetPreviewRoute(StageDefinition definition)
        {
            if (!TryResolveBuilderType(definition, out var type))
                return null;
            var method = type.GetMethod(
                "PreviewRoutePoints",
                BindingFlags.Public | BindingFlags.Static,
                null, Type.EmptyTypes, null);
            if (method == null)
                return null;

            object raw;
            try
            {
                raw = method.Invoke(null, null);
            }
            catch
            {
                return null;
            }
            if (!(raw is Array array) || array.Length < 3)
                return null;

            var xs = new List<float>();
            var ys = new List<float>();
            if (array is float[] pairs)
            {
                for (var i = 0; i + 1 < pairs.Length; i += 2)
                {
                    xs.Add(pairs[i]);
                    ys.Add(pairs[i + 1]);
                }
            }
            else
            {
                foreach (var element in array)
                {
                    if (element == null ||
                        !TryReadFloat(element, "x", out var x))
                        return null;
                    // Vector3 routes are world XZ; Vector2 routes are XY.
                    if (!TryReadFloat(element, "z", out var y) &&
                        !TryReadFloat(element, "y", out y))
                        return null;
                    xs.Add(x);
                    ys.Add(y);
                }
            }
            return Normalize(xs, ys);
        }

        private static bool HasBuildMethod(Type type) => FindBuildMethod(type) != null;

        private static MethodInfo FindBuildMethod(Type type)
        {
            foreach (var method in type.GetMethods(
                         BindingFlags.Public | BindingFlags.Static))
            {
                if (method.Name != "Build")
                    continue;
                var parameters = method.GetParameters();
                if (parameters.Length == 1 &&
                    method.ReturnType != typeof(void))
                    return method;
            }
            return null;
        }

        private static bool TryReadFloat(object instance, string field, out float value)
        {
            value = 0f;
            var type = instance.GetType();
            var fieldInfo = type.GetField(field);
            if (fieldInfo != null && fieldInfo.FieldType == typeof(float))
            {
                value = (float)fieldInfo.GetValue(instance);
                return true;
            }
            var property = type.GetProperty(field);
            if (property != null && property.PropertyType == typeof(float))
            {
                value = (float)property.GetValue(instance, null);
                return true;
            }
            return false;
        }

        private static StagePreviewPoint[] Normalize(List<float> xs, List<float> ys)
        {
            if (xs.Count < 3)
                return null;
            var minX = float.MaxValue;
            var maxX = float.MinValue;
            var minY = float.MaxValue;
            var maxY = float.MinValue;
            for (var i = 0; i < xs.Count; i++)
            {
                if (float.IsNaN(xs[i]) || float.IsNaN(ys[i]))
                    return null;
                minX = Math.Min(minX, xs[i]);
                maxX = Math.Max(maxX, xs[i]);
                minY = Math.Min(minY, ys[i]);
                maxY = Math.Max(maxY, ys[i]);
            }
            var span = Math.Max(maxX - minX, maxY - minY);
            if (span <= 0.0001f)
                return null;
            var points = new StagePreviewPoint[xs.Count];
            for (var i = 0; i < xs.Count; i++)
            {
                points[i] = new StagePreviewPoint(
                    0.08f + 0.84f * (xs[i] - minX) / span,
                    0.08f + 0.84f * (ys[i] - minY) / span);
            }
            return points;
        }
    }
}
