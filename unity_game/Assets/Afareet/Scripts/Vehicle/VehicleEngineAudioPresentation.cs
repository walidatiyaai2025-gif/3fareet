using UnityEngine;

namespace Afareet.Vehicle
{
    /// <summary>
    /// UAUD-001: three-layer procedural engine (low/mid/high) driven by
    /// the RPM/gear/load model in AudioMixPolicy, with gear-shift pitch
    /// dip, persisted volume settings, shared pause truth, and rival
    /// voice culling/priority so four cars cannot swamp the mix.
    /// Authored loops can replace the generated clips later without
    /// changing this telemetry contract.
    /// </summary>
    public sealed class VehicleEngineAudioPresentation : MonoBehaviour
    {
        private static AudioClip lowEngineClip;
        private static AudioClip midEngineClip;
        private static AudioClip highEngineClip;

        private ArcadeCarController car;
        private AudioSource lowSource;
        private AudioSource midSource;
        private AudioSource highSource;
        private bool isPlayer;
        private bool sourcesPaused;
        private bool voicesCulled;
        private int lastGear = 1;
        private float shiftDipRemaining;
        private float nextPriorityScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            if (FindFirstObjectByType<VehicleEngineAudioBootstrap>() != null) return;
            var host = new GameObject("3FAREET VEHICLE AUDIO BOOTSTRAP");
            DontDestroyOnLoad(host);
            host.AddComponent<VehicleEngineAudioBootstrap>();
        }

        private void Awake()
        {
            car = GetComponent<ArcadeCarController>();
            if (car == null)
            {
                enabled = false;
                return;
            }

            lowEngineClip ??= BuildEngineLoop("3Fareet Engine Low", 58f, .24f);
            midEngineClip ??= BuildEngineLoop("3Fareet Engine Mid", 74f, .34f);
            highEngineClip ??= BuildEngineLoop("3Fareet Engine High", 92f, .42f);

            isPlayer = gameObject.name.Contains("PLAYER HERO");
            lowSource = CreateLoopSource("Engine Low Layer", lowEngineClip);
            midSource = CreateLoopSource("Engine Mid Layer", midEngineClip);
            highSource = CreateLoopSource("Engine High Layer", highEngineClip);
            lowSource.Play();
            midSource.Play();
            highSource.Play();
        }

        private void Update()
        {
            if (car == null || lowSource == null) return;

            if (AudioSettings.IsPaused)
            {
                SetSourcesPaused(true);
                return;
            }
            SetSourcesPaused(false);

            UpdateVoiceBudget();
            if (voicesCulled) return;

            var mix = AudioMixPolicy.Engine(
                car.SpeedKph, car.CurrentThrottleInput, car.NitroActive, isPlayer);
            var settingsGain = AudioSettings.SfxGain;
            var dt = Time.unscaledDeltaTime;

            if (mix.Gear > lastGear && car.CurrentThrottleInput > .3f)
                shiftDipRemaining = .12f;
            lastGear = mix.Gear;
            shiftDipRemaining = Mathf.Max(0f, shiftDipRemaining - dt);
            var shiftPitchScale = shiftDipRemaining > 0f ? .92f : 1f;

            lowSource.pitch = Mathf.MoveTowards(lowSource.pitch, mix.LowPitch * shiftPitchScale, dt * 2.4f);
            midSource.pitch = Mathf.MoveTowards(midSource.pitch, mix.MidPitch * shiftPitchScale, dt * 2.8f);
            highSource.pitch = Mathf.MoveTowards(highSource.pitch, mix.HighPitch * shiftPitchScale, dt * 3.2f);
            lowSource.volume = Mathf.MoveTowards(lowSource.volume, mix.LowGain * settingsGain, dt * .8f);
            midSource.volume = Mathf.MoveTowards(midSource.volume, mix.MidGain * settingsGain, dt * .9f);
            highSource.volume = Mathf.MoveTowards(highSource.volume, mix.HighGain * settingsGain, dt * 1f);
        }

        private void OnDisable()
        {
            SetSourcesPaused(true);
        }

        private void UpdateVoiceBudget()
        {
            if (isPlayer || Time.unscaledTime < nextPriorityScan) return;
            nextPriorityScan = Time.unscaledTime + .25f;

            var listener = Camera.main;
            if (listener == null) return;
            var distance = Vector3.Distance(listener.transform.position, transform.position);
            var priority = AudioMixPolicy.SourcePriority(false, distance);
            lowSource.priority = priority;
            midSource.priority = priority;
            highSource.priority = priority;

            var culled = !AudioMixPolicy.RivalVoiceAudible(distance);
            if (culled == voicesCulled) return;
            voicesCulled = culled;
            if (culled)
            {
                lowSource.Pause();
                midSource.Pause();
                highSource.Pause();
            }
            else if (!sourcesPaused)
            {
                lowSource.UnPause();
                midSource.UnPause();
                highSource.UnPause();
            }
        }

        private void SetSourcesPaused(bool paused)
        {
            if (paused == sourcesPaused || lowSource == null) return;
            sourcesPaused = paused;
            if (paused)
            {
                lowSource.Pause();
                midSource.Pause();
                highSource.Pause();
            }
            else if (!voicesCulled)
            {
                lowSource.UnPause();
                midSource.UnPause();
                highSource.UnPause();
            }
        }

        private AudioSource CreateLoopSource(string sourceName, AudioClip clip)
        {
            var sourceObject = new GameObject(sourceName);
            sourceObject.transform.SetParent(transform, false);
            var source = sourceObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.dopplerLevel = 0f;
            source.spatialBlend = isPlayer ? .15f : 1f;
            source.minDistance = 4f;
            source.maxDistance = AudioMixPolicy.RivalAudibleDistanceMeters;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.priority = AudioMixPolicy.SourcePriority(isPlayer, 0f);
            source.volume = 0f;
            return source;
        }

        private static AudioClip BuildEngineLoop(string clipName, float baseHz, float grit)
        {
            const int sampleRate = 22050;
            const float duration = 1f;
            var sampleCount = Mathf.RoundToInt(sampleRate * duration);
            var data = new float[sampleCount];

            for (var i = 0; i < sampleCount; i++)
            {
                var t = i / (float)sampleRate;
                // Integer harmonics only: every partial completes whole
                // cycles in the 1s loop, so the loop point cannot click.
                var fundamental = Mathf.Sin(2f * Mathf.PI * baseHz * t) * .42f;
                var second = Mathf.Sin(2f * Mathf.PI * baseHz * 2f * t) * .24f;
                var third = Mathf.Sin(2f * Mathf.PI * baseHz * 3f * t) * .13f;
                var fourth = Mathf.Sin(2f * Mathf.PI * baseHz * 4f * t) * .07f;
                var texture = Mathf.Sin(2f * Mathf.PI * baseHz * 5f * t) * grit * .09f;
                // Firing-rate amplitude pulse, also integer Hz.
                var pulse = .88f + .12f * Mathf.Sin(2f * Mathf.PI * baseHz * .5f * t);
                var raw = (fundamental + second + third + fourth + texture) * .72f * pulse;
                // Soft saturation instead of hard clipping.
                data[i] = raw / (1f + Mathf.Abs(raw) * .35f);
            }

            var clip = AudioClip.Create(clipName, sampleCount, 1, sampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }

    internal sealed class VehicleEngineAudioBootstrap : MonoBehaviour
    {
        private float nextScan;

        private void Update()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;

            foreach (var car in FindObjectsByType<ArcadeCarController>(FindObjectsSortMode.None))
            {
                if (car.GetComponent<VehicleEngineAudioPresentation>() == null)
                    car.gameObject.AddComponent<VehicleEngineAudioPresentation>();
                if (car.GetComponent<VehicleDrivingSfxPresentation>() == null)
                    car.gameObject.AddComponent<VehicleDrivingSfxPresentation>();
            }
        }
    }
}
