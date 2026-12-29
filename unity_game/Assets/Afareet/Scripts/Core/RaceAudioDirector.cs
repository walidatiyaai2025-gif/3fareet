using System.Collections.Generic;
using Afareet.CareerRuntime;
using Afareet.Race;
using Afareet.Vehicle;
using AudioSettings = Afareet.Vehicle.AudioSettings;
using UnityEngine;

namespace Afareet.Core
{
    /// <summary>
    /// AAA audio wave race director: the place-and-moment layer of the
    /// mix. Self-installing like the other audio passes; it only reads
    /// race state (stage id, phase, checkpoint progress, car positions)
    /// and never writes gameplay state.
    ///
    /// - Per-stage ambience beds + sparse detail (Corniche water/birds,
    ///   Downtown traffic/distant horns, Giza desert wind/gusts, Ring
    ///   Road highway wash/passes), crossfaded on stage change and
    ///   masked by speed.
    /// - Crowd murmur at start/finish, swelling in the final sector.
    /// - Checkpoint stingers pitched by lap progress.
    /// - Dynamic music intensity published to AudioSettings
    ///   (menu calm -> countdown -> race -> final push -> results).
    /// - Spatial rival pass-by whoosh with stereo pan sweep.
    /// Sound-wiring wave: beds/crowd/pass-by take generated SoundBank
    /// clips (synth fallback); also wrong-way buzz, overtake riser,
    /// drift score ticks, traffic horn and the player surface loop
    /// (sand/gravel/wet). All clips are original synthesis.
    /// </summary>
    public sealed class RaceAudioDirector : MonoBehaviour
    {
        private static RaceAudioDirector instance;

        private readonly AudioSource[] bedSources = new AudioSource[2];
        private readonly AudioSource[] detailSources = new AudioSource[2];
        private AudioSource crowdSource;
        private readonly AudioSource[] whooshSources = new AudioSource[3];
        private readonly float[] whooshStartTime = new float[3];
        private readonly float[] whooshFromPan = new float[3];
        private int nextWhoosh;

        private ArcadeCarController player;
        private readonly List<ArcadeCarController> rivals = new List<ArcadeCarController>();
        private readonly Dictionary<ArcadeCarController, float> rivalLongitudinal =
            new Dictionary<ArcadeCarController, float>();
        private readonly Dictionary<ArcadeCarController, float> rivalWhooshCooldown =
            new Dictionary<ArcadeCarController, float>();
        private RaceDirector race;
        private RacerCheckpointTracker playerTracker;
        private int checkpointTotal;
        private float nextScan;

        private AudioSource surfaceSource;
        private string surfaceLoopId;
        private int lastPosition = 1;
        private float nextWrongWayTime;
        private float nextDriftTickTime;
        private float driftChainSeconds;
        private float nextHornTime;

        private AudioMixPolicy.StageAmbienceKind currentKind =
            AudioMixPolicy.StageAmbienceKind.Generic;
        private bool ambienceStarted;
        private int activeAmbienceSlot;
        private float ambienceFade01 = 1f;
        private bool sourcesPaused;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (instance != null || FindFirstObjectByType<RaceAudioDirector>() != null) return;
            var host = new GameObject("3FAREET RACE AUDIO DIRECTOR");
            DontDestroyOnLoad(host);
            host.AddComponent<RaceAudioDirector>();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;

            for (var slot = 0; slot < 2; slot++)
            {
                bedSources[slot] = CreateLoopSource("Ambience Bed " + slot, 90);
                detailSources[slot] = CreateLoopSource("Ambience Detail " + slot, 92);
            }
            crowdSource = CreateLoopSource("Crowd", 88);
            // Lazy synth fallback (Q5): never build a placeholder
            // loop behind a shipped bank clip.
            crowdSource.clip = SoundBank.Load(SoundBank.Id.CrowdLoop) ??
                ProceduralAudioSynth.CrowdLoop();
            crowdSource.Play();
            surfaceSource = CreateLoopSource("Surface Loop", 70);
            for (var i = 0; i < whooshSources.Length; i++)
            {
                whooshSources[i] = CreateLoopSource("Rival Pass By " + i, 48);
                whooshSources[i].loop = false;
                whooshSources[i].clip =
                    SoundBank.Load(SoundBank.Id.NearMiss) ??
                    ProceduralAudioSynth.Whoosh();
                whooshStartTime[i] = -10f;
            }
        }

        private AudioSource CreateLoopSource(string sourceName, int priority)
        {
            var host = new GameObject(sourceName);
            host.transform.SetParent(transform, false);
            var source = host.AddComponent<AudioSource>();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.priority = priority;
            source.volume = 0f;
            return source;
        }

        private void Update()
        {
            if (Time.unscaledTime >= nextScan)
            {
                nextScan = Time.unscaledTime + .5f;
                Scan();
            }

            var dt = Time.unscaledDeltaTime;
            var phase = race != null ? race.Phase : RaceRoundPhase.Ready;
            var racing = phase == RaceRoundPhase.Racing;
            var progress = PlayerProgress01();

            // Dynamic music intensity follows race state.
            AudioSettings.SetMusicIntensityTarget(AudioMixPolicy.MusicIntensity(
                racing,
                phase == RaceRoundPhase.Countdown,
                phase == RaceRoundPhase.Results,
                progress,
                race != null ? race.Position : 1));

            if (AudioSettings.IsPaused)
            {
                SetSourcesPaused(true);
                return;
            }
            SetSourcesPaused(false);

            UpdateAmbience(dt, racing);
            UpdateCrowd(dt, racing, phase == RaceRoundPhase.Results, progress);
            // Near-miss whoosh only while actually racing: a rival
            // crossing the plane on the grid/results must not whoosh.
            if (racing) UpdatePassBys();
            else rivalLongitudinal.Clear();
            UpdateWhooshPans();
            UpdateRaceEvents(racing);
            UpdateSurfaceLoop(dt, racing);
        }

        /// <summary>Wrong-way buzz, overtake riser, drift ticks, horn.</summary>
        private void UpdateRaceEvents(bool racing)
        {
            if (!racing || race == null)
            {
                lastPosition = race != null ? race.Position : 1;
                driftChainSeconds = 0f;
                return;
            }
            var now = Time.unscaledTime;

            if (race.IsPlayerWrongWay && now >= nextWrongWayTime)
            {
                nextWrongWayTime = now + 1.2f;
                SoundBank.Play(SoundBank.Id.WrongWay, .85f);
            }

            var position = race.Position;
            if (position < lastPosition)
                SoundBank.Play(SoundBank.Id.Overtake, .7f);
            lastPosition = position;

            if (player != null && player.IsDrifting &&
                Mathf.Abs(player.SpeedKph) > 30f)
            {
                driftChainSeconds += Time.unscaledDeltaTime;
                if (now >= nextDriftTickTime)
                {
                    nextDriftTickTime = now + .5f;
                    SoundBank.Play(SoundBank.Id.DriftTick, .45f,
                        1f + Mathf.Min(.5f, driftChainSeconds * .08f));
                }
            }
            else driftChainSeconds = 0f;

            // Rival tailgating the player honks (throttled, sparse).
            // AudioMixPolicy.Horn owns the lane/distance/closing
            // decision and the distance-attenuated gain + music duck,
            // so a rival in the next lane never honks at full volume.
            if (player != null && now >= nextHornTime)
            {
                foreach (var rival in rivals)
                {
                    if (rival == null) continue;
                    var offset = rival.transform.position -
                        player.transform.position;
                    var horn = AudioMixPolicy.Horn(
                        Vector3.Dot(offset, player.transform.forward),
                        Vector3.Dot(offset, player.transform.right),
                        rival.SpeedKph - player.SpeedKph);
                    if (horn.Trigger)
                    {
                        nextHornTime = now + 7f;
                        if (SoundBank.Play(SoundBank.Id.CarHorn, horn.Gain))
                            AudioSettings.RequestMusicDuck(horn.Duck01, .3f);
                        break;
                    }
                }
            }
        }

        /// <summary>Player rolling surface loop (sand/gravel/wet).</summary>
        private void UpdateSurfaceLoop(float dt, bool racing)
        {
            var wantedId = racing && player != null
                ? SoundEventPolicy.SurfaceLoopId(
                    player.CurrentSurface, StageCareerStore.SelectedStage.Id)
                : null;
            if (wantedId != surfaceLoopId)
            {
                surfaceLoopId = wantedId;
                var clip = wantedId != null ? SoundBank.Load(wantedId) : null;
                surfaceSource.clip = clip;
                surfaceSource.volume = 0f;
                if (clip != null && !sourcesPaused) surfaceSource.Play();
                else surfaceSource.Stop();
            }
            var target = surfaceLoopId != null && player != null
                ? SoundEventPolicy.SurfaceGain(player.SpeedKph) *
                  AudioSettings.SfxGain
                : 0f;
            surfaceSource.volume = AudioMixPolicy.Smooth(
                surfaceSource.volume, target, dt, 5f);
            surfaceSource.pitch = AudioMixPolicy.Smooth(
                surfaceSource.pitch,
                .85f + Mathf.Clamp01(
                    Mathf.Abs(player != null ? player.SpeedKph : 0f) / 200f) * .4f,
                dt, 4f);
        }

        private float PlayerProgress01()
        {
            if (playerTracker == null || checkpointTotal <= 0) return 0f;
            return Mathf.Clamp01(playerTracker.AcceptedCount / (float)checkpointTotal);
        }

        private void Scan()
        {
            race = FindFirstObjectByType<RaceDirector>();
            checkpointTotal = FindObjectsByType<RaceCheckpointTrigger>(FindObjectsSortMode.None).Length;

            var previousPlayer = player;
            player = null;
            rivals.Clear();
            foreach (var car in FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None))
            {
                if (car.gameObject.name.Contains("PLAYER HERO")) player = car;
                else rivals.Add(car);
            }

            // A new player car invalidates every rival's longitudinal
            // history: stale crossings must not fire a whoosh.
            if (player != previousPlayer)
            {
                rivalLongitudinal.Clear();
                rivalWhooshCooldown.Clear();
            }

            var tracker = player != null ? player.GetComponent<RacerCheckpointTracker>() : null;
            if (tracker != playerTracker)
            {
                if (playerTracker != null)
                    playerTracker.CheckpointAccepted -= OnCheckpointAccepted;
                playerTracker = tracker;
                if (playerTracker != null)
                    playerTracker.CheckpointAccepted += OnCheckpointAccepted;
            }

            // Prune pass-by state for cars destroyed on stage teardown.
            var stale = new List<ArcadeCarController>();
            foreach (var entry in rivalLongitudinal)
                if (entry.Key == null || !rivals.Contains(entry.Key)) stale.Add(entry.Key);
            foreach (var car in stale)
            {
                rivalLongitudinal.Remove(car);
                rivalWhooshCooldown.Remove(car);
            }

            var kind = AudioMixPolicy.AmbienceForStageId(StageCareerStore.SelectedStage.Id);
            if (!ambienceStarted)
            {
                ambienceStarted = true;
                currentKind = kind;
                StartAmbienceSlot(activeAmbienceSlot, kind);
                ambienceFade01 = 1f;
            }
            else if (kind != currentKind)
            {
                currentKind = kind;
                activeAmbienceSlot = 1 - activeAmbienceSlot;
                StartAmbienceSlot(activeAmbienceSlot, kind);
                ambienceFade01 = 0f;
            }
        }

        private void StartAmbienceSlot(int slot, AudioMixPolicy.StageAmbienceKind kind)
        {
            // Generated per-stage bed when present; the synth detail
            // layer (birds/horns/gusts) stays on top either way.
            bedSources[slot].clip = SoundBank.Load(
                    SoundBank.Id.AmbienceForStage(
                        StageCareerStore.SelectedStage.Id)) ??
                ProceduralAudioSynth.AmbienceBed(kind);
            detailSources[slot].clip = ProceduralAudioSynth.AmbienceDetail(kind);
            bedSources[slot].volume = 0f;
            detailSources[slot].volume = 0f;
            if (!sourcesPaused)
            {
                bedSources[slot].Play();
                detailSources[slot].Play();
            }
        }

        private void UpdateAmbience(float dt, bool racing)
        {
            ambienceFade01 = Mathf.Clamp01(ambienceFade01 + dt / 2f);
            var speed = player != null ? player.SpeedKph : 0f;
            var mix = AudioMixPolicy.Ambience(currentKind, speed);
            // Menu ambience sits quieter under the stage-select screen.
            var placeFactor = racing || race != null ? 1f : .55f;
            var gain = AudioSettings.AmbienceGain * placeFactor;

            for (var slot = 0; slot < 2; slot++)
            {
                var weight = slot == activeAmbienceSlot ? ambienceFade01 : 1f - ambienceFade01;
                bedSources[slot].pitch = mix.BedPitch;
                bedSources[slot].volume = AudioMixPolicy.Smooth(
                    bedSources[slot].volume, mix.BedGain * gain * weight, dt, 3f);
                detailSources[slot].volume = AudioMixPolicy.Smooth(
                    detailSources[slot].volume, mix.DetailGain * gain * weight, dt, 3f);
                if (weight <= 0f && bedSources[slot].isPlaying && ambienceFade01 >= 1f)
                {
                    bedSources[slot].Stop();
                    detailSources[slot].Stop();
                }
            }
        }

        private void UpdateCrowd(float dt, bool racing, bool finished, float progress)
        {
            var target = AudioMixPolicy.CrowdGain(racing, finished, progress) *
                         AudioSettings.AmbienceGain;
            crowdSource.volume = AudioMixPolicy.Smooth(crowdSource.volume, target, dt, 2.5f);
        }

        private void OnCheckpointAccepted(int checkpointIndex)
        {
            if (AudioSettings.IsPaused) return;
            if (race == null || race.Phase != RaceRoundPhase.Racing) return;
            var progress = PlayerProgress01();
            // The finish itself gets the finish stinger, not a checkpoint one.
            if (progress >= .98f) return;
            CairoMusicLifecycle.PlayCheckpoint(progress);
        }

        private void UpdatePassBys()
        {
            if (player == null) return;
            var playerPosition = player.transform.position;
            var forward = player.transform.forward;
            var right = player.transform.right;

            foreach (var rival in rivals)
            {
                if (rival == null) continue;
                var offset = rival.transform.position - playerPosition;
                var longitudinal = Vector3.Dot(offset, forward);
                var lateral = Vector3.Dot(offset, right);
                var relativeSpeed = Mathf.Abs(rival.SpeedKph - player.SpeedKph);

                if (rivalLongitudinal.TryGetValue(rival, out var previous))
                {
                    var mix = AudioMixPolicy.PassBy(previous, longitudinal, lateral, relativeSpeed);
                    var cooldownUntil = rivalWhooshCooldown.TryGetValue(rival, out var until)
                        ? until : 0f;
                    if (mix.Trigger && Time.unscaledTime >= cooldownUntil)
                    {
                        rivalWhooshCooldown[rival] = Time.unscaledTime + 1.4f;
                        PlayWhoosh(mix);
                    }
                }
                rivalLongitudinal[rival] = longitudinal;
            }
        }

        private void PlayWhoosh(AudioMixPolicy.PassByMix mix)
        {
            var index = nextWhoosh;
            nextWhoosh = (nextWhoosh + 1) % whooshSources.Length;
            var source = whooshSources[index];
            source.pitch = mix.Pitch;
            source.panStereo = mix.Pan;
            source.volume = mix.Gain * AudioSettings.SfxGain;
            source.Play();
            whooshStartTime[index] = Time.unscaledTime;
            whooshFromPan[index] = mix.Pan;
            AudioSettings.RequestMusicDuck(.18f, .3f);
        }

        private void UpdateWhooshPans()
        {
            // Sweep the image across as the rival passes the listener.
            for (var i = 0; i < whooshSources.Length; i++)
            {
                if (!whooshSources[i].isPlaying) continue;
                var elapsed = (Time.unscaledTime - whooshStartTime[i]) / .55f;
                whooshSources[i].panStereo =
                    Mathf.Lerp(whooshFromPan[i], -whooshFromPan[i], Mathf.Clamp01(elapsed));
            }
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused) return;
            sourcesPaused = paused;
            foreach (var source in bedSources) ApplyPause(source, paused);
            foreach (var source in detailSources) ApplyPause(source, paused);
            ApplyPause(crowdSource, paused);
            ApplyPause(surfaceSource, paused);
        }

        private static void ApplyPause(AudioSource source, bool paused)
        {
            if (source == null || source.clip == null) return;
            if (paused)
            {
                if (source.isPlaying) source.Pause();
            }
            else if (source.volume > 0f || source.time > 0f)
            {
                source.UnPause();
                if (!source.isPlaying) source.Play();
            }
        }

        private void OnDestroy()
        {
            if (playerTracker != null)
                playerTracker.CheckpointAccepted -= OnCheckpointAccepted;
            if (instance == this) instance = null;
        }
    }
}
