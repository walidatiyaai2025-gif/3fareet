#!/usr/bin/env python3
"""3Fareet complete sound set generator — 100% original synthesis.

Deterministic (fixed seeds): re-running reproduces byte-identical WAVs.
No samples, no copyrighted music/branding. Usage:
    python3 tools/audio/generate_sounds.py [--out DIR]
Default out: unity_game/Assets/Afareet/Resources/Audio
Also writes .meta files (deterministic GUIDs) and a validation report.
"""
import argparse, hashlib, json, math, os, struct, sys
import numpy as np

SR = 32000
ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
DEFAULT_OUT = os.path.join(ROOT, "unity_game/Assets/Afareet/Resources/Audio")

# ---------- helpers ----------
def t(dur): return np.arange(int(dur * SR)) / SR
def env(n, a=0.005, d=0.1, sustain=0.0):
    x = np.ones(n); ai = min(n, int(a * SR)); di = min(n, int(d * SR))
    if ai: x[:ai] = np.linspace(0, 1, ai)
    if di: x[-di:] *= np.linspace(1, sustain, di)
    return x
def decay(dur, tau):
    return np.exp(-t(dur) / tau)
def tone(freq, dur, kind="sine", glide=1.0):
    tt = t(dur); f = freq * np.linspace(1, glide, len(tt))
    ph = 2 * np.pi * np.cumsum(f) / SR
    if kind == "sine": return np.sin(ph)
    if kind == "saw": return 2 * ((ph / (2 * np.pi)) % 1) - 1
    if kind == "square": return np.sign(np.sin(ph)) * 0.7
    if kind == "tri": return 2 * np.abs(2 * ((ph / (2 * np.pi)) % 1) - 1) - 1
    raise ValueError(kind)
def harm(freq, dur, amps, glide=1.0):
    out = np.zeros(int(dur * SR))
    for i, a in enumerate(amps, 1):
        out += a * tone(freq * i, dur, "sine", glide)
    return out
def noise(dur, seed):
    return np.random.default_rng(seed).standard_normal(int(dur * SR))
def band(x, lo, hi):
    """FFT brick-wall band filter (deterministic)."""
    X = np.fft.rfft(x); f = np.fft.rfftfreq(len(x), 1 / SR)
    m = ((f >= lo) & (f <= hi)).astype(float)
    # soften edges
    k = max(1, len(f) // 200)
    m = np.convolve(m, np.ones(k) / k, mode="same")
    return np.fft.irfft(X * m, len(x))
def lowpass(x, hi): return band(x, 0, hi)
def highpass(x, lo): return band(x, lo, SR / 2)
def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out
def place(buf, sig, at):
    i = int(at * SR); end = min(len(buf), i + len(sig))
    if end > i: buf[i:end] += sig[:end - i]
    return buf
def place_wrap(buf, sig, at):
    """Place with wrap-around so loop tails stay seamless."""
    i = int(at * SR) % len(buf)
    for j, v in enumerate(sig):
        buf[(i + j) % len(buf)] += v
    return buf
def stereo(l, r=None):
    if r is None: r = l
    n = max(len(l), len(r))
    out = np.zeros((n, 2)); out[:len(l), 0] = l; out[:len(r), 1] = r
    return out
def widen(x, delay_ms=9):
    d = int(delay_ms * SR / 1000)
    r = np.roll(x, d) * 0.92
    return stereo(x, r)
def normalize(x, peak=0.89):
    m = np.max(np.abs(x)) or 1.0
    return x * (peak / m)
def loopify(x, fade_ms=12):
    """Crossfade head/tail of a mono loop for click-free wrap."""
    n = int(fade_ms * SR / 1000)
    if len(x) <= 2 * n: return x
    w = np.linspace(0, 1, n)
    x = x.copy()
    x[:n] = x[:n] * w + x[-n:] * (1 - w)
    return x[:-n]
def note_freq(midi): return 440.0 * 2 ** ((midi - 69) / 12)

# ---------- instruments ----------
def kick(dur=0.28, f0=130):
    tt = t(dur); f = f0 * np.exp(-tt * 22) + 42
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * decay(dur, 0.09)
def hat(dur=0.06, seed=7, open_=False):
    d = 0.3 if open_ else dur
    return highpass(noise(d, seed), 7500) * decay(d, 0.09 if open_ else 0.02)
def snare(dur=0.18, seed=11):
    return mix(band(noise(dur, seed), 1400, 7500) * decay(dur, 0.055) * 0.8,
               tone(190, dur) * decay(dur, 0.04) * 0.5)
def clap(seed=13):
    out = np.zeros(int(0.25 * SR))
    for i, at in enumerate([0, 0.012, 0.024, 0.05]):
        place(out, band(noise(0.2, seed + i), 900, 4500) * decay(0.2, 0.05 if i == 3 else 0.012), at)
    return out
def bass_note(midi, dur, bright=0.35):
    f = note_freq(midi)
    x = harm(f, dur, [1, bright, bright * 0.4, bright * 0.15])
    return lowpass(x, 900) * env(len(x), 0.004, min(0.12, dur * 0.5), 0.55)
def pluck(midi, dur=0.5, bright=0.5):
    f = note_freq(midi)
    x = harm(f, dur, [1, bright, bright * 0.55, bright * 0.3, bright * 0.15])
    return x * decay(dur, 0.16)
def pad_chord(midis, dur, detune=4):
    out = np.zeros(int(dur * SR))
    for m in midis:
        for cents in (-detune, detune):
            f = note_freq(m) * 2 ** (cents / 1200)
            out += harm(f, dur, [1, 0.35, 0.12]) * 0.16
    return lowpass(out, 2600) * env(len(out), dur * 0.25, dur * 0.3, 0.7)
def lead(midi, dur, glide_to=None):
    f = note_freq(midi)
    g = note_freq(glide_to) / f if glide_to else 1.0
    x = harm(f, dur, [1, 0.45, 0.2, 0.08], glide=g)
    vib = 1 + 0.004 * np.sin(2 * np.pi * 5.5 * t(dur))
    return x * vib * env(len(x), 0.02, min(0.15, dur * 0.4), 0.75)

# ---------- music sequencer ----------
def render_track(bpm, bars, chords, bass_pat, lead_line, arp=True,
                 drums=True, seed=100, hijaz=False, intensity=1.0):
    """chords: list per bar of midi lists. lead_line: list of (bar,beat,midi,dur_beats)."""
    spb = 60.0 / bpm; bar_dur = 4 * spb; total = bar_dur * bars
    buf = np.zeros(int(total * SR))
    for b in range(bars):
        ch = chords[b % len(chords)]; at = b * bar_dur
        place_wrap(buf, pad_chord(ch, bar_dur * 1.02), at)
        root = ch[0] - 12
        for beat in range(4):
            m = root + bass_pat[(b * 4 + beat) % len(bass_pat)]
            place_wrap(buf, bass_note(m, spb * 0.95) * 0.85, at + beat * spb)
            if drums:
                if beat in (0, 2): place_wrap(buf, kick() * 0.95, at + beat * spb)
                if beat in (1, 3): place_wrap(buf, snare(seed=seed + b) * 0.6, at + beat * spb)
                for s in range(2):
                    place_wrap(buf, hat(seed=seed + b * 8 + beat * 2 + s,
                                         open_=(beat == 3 and s == 1)) * 0.32,
                               at + (beat + s * 0.5) * spb)
        if arp:
            seq = [ch[0] + 12, ch[1] + 12, ch[2] + 12, ch[1] + 12] if len(ch) > 2 else [ch[0] + 12]
            for s in range(8):
                place_wrap(buf, pluck(seq[s % len(seq)], spb * 0.55, 0.35) * 0.20,
                           at + s * spb * 0.5)
    for (b, beat, midi, durb) in lead_line:
        place_wrap(buf, lead(midi, durb * spb) * 0.5, b * bar_dur + beat * spb)
    # gentle stereo echo, wrapped
    echo = np.roll(buf, int(0.375 * spb * SR)) * 0.16
    return widen(normalize(buf + echo, 0.88) * intensity)

# Hijaz-flavoured original lines (D hijaz: D Eb F# G A Bb C)
def hijaz_line(base=74):
    steps = [0, 1, 4, 5, 7, 8, 10, 12]
    pat = [7, 6, 4, 5, 4, 2, 1, 2, 0, 2, 4, 5, 7, 5, 4, 2]
    return [(i // 4, i % 4, base + steps[p], 0.95) for i, p in enumerate(pat)]

SOUNDS = {}   # name -> (array, category, loop, description)
def add(name, arr, cat, loop, desc):
    SOUNDS[name] = (arr, cat, loop, desc)

def build_music():
    Dm = [50, 53, 57]; Bb = [46, 50, 53]; F = [41 + 12, 57, 60]; C = [48, 52, 55]
    Gm = [43 + 12, 58, 62]; A = [45 + 12, 61, 64]
    add("music/main_menu", render_track(96, 8, [Dm, Bb, F, C], [0, 0, 7, 0],
        hijaz_line(74), seed=101, intensity=0.95), "music", True,
        "Main menu theme, hijaz-flavoured, mid tempo")
    add("music/garage", render_track(84, 8, [Gm, Dm, Bb, A], [0, 3, 0, 7],
        [(i, 0, 70 + [0, 3, 7, 10][i % 4], 2.5) for i in range(8)],
        drums=False, seed=102, intensity=0.8), "music", True, "Garage chill loop, no drums")
    add("music/race_cairo_night", render_track(128, 8, [Dm, Dm, Bb, A], [0, 0, 12, 0],
        hijaz_line(74) + [(b + 4, beat, m, d) for b, beat, m, d in hijaz_line(79)],
        seed=103), "music", True, "Cairo night race, driving hijaz")
    add("music/race_corniche", render_track(112, 8, [F, C, Dm, Bb], [0, 7, 0, 7],
        [(i // 2, (i % 2) * 2, 77 + [0, -4, 3, -2][i % 4], 1.8) for i in range(16)],
        seed=104, intensity=0.92), "music", True, "Nile corniche sunset cruise")
    add("music/race_downtown", render_track(132, 8, [Gm, Gm, Dm, A], [0, 12, 0, 10],
        hijaz_line(72), seed=105), "music", True, "Downtown tight/fast")
    add("music/race_giza", render_track(104, 8, [Dm, Bb, Gm, A], [0, 0, 5, 7],
        [(i, 0, 74 + [0, 1, 4, 7, 8, 7, 4, 1][i], 3.6) for i in range(8)],
        seed=106, intensity=0.9), "music", True, "Giza golden dusk, spacious")
    add("music/race_ring_road", render_track(140, 8, [Dm, C, Bb, A], [0, 12, 0, 12],
        hijaz_line(76), seed=107), "music", True, "Ring road fastest")
    add("music/final_lap", render_track(146, 4, [Dm, Bb, Gm, A], [0, 12, 7, 12],
        hijaz_line(79), seed=108), "music", True, "Final lap intensity layer")
    # stingers
    win = np.zeros(int(2.4 * SR))
    for i, m in enumerate([62, 66, 69, 74, 78]):
        place(win, pluck(m, 1.2, 0.6) * 0.6, i * 0.14)
    place(win, pad_chord([62, 66, 69, 74], 1.6), 0.56)
    place(win, clap(201) * 0.5, 0.56); place(win, kick() * 0.8, 0.56)
    add("music/victory", widen(normalize(win)), "music", False, "Victory stinger")
    lose = np.zeros(int(2.2 * SR))
    for i, m in enumerate([62, 61, 58, 53]):
        place(lose, lead(m, 0.55) * 0.55, i * 0.38)
    place(lose, pad_chord([50, 53, 57], 1.4), 1.1)
    add("music/defeat", widen(normalize(lose, 0.8)), "music", False, "Defeat stinger")
    for i in range(3):
        add(f"music/countdown_{3-i}", normalize(
            harm(660, 0.35, [1, 0.3]) * env(int(0.35 * SR), 0.005, 0.2), 0.8),
            "music", False, f"Countdown beep {3-i}")
    add("music/countdown_go", normalize(mix(
        harm(990, 0.7, [1, 0.4, 0.15]) * env(int(0.7 * SR), 0.005, 0.4),
        kick() * 0.7)), "music", False, "Countdown GO")

def engine_loop(rpm_frac, dur=2.0, load=0.5, seed=300):
    """Seamless loop: integer firing cycles in the buffer."""
    base = 55 + 165 * rpm_frac            # fundamental Hz
    cycles = max(1, round(base * dur)); f = cycles / dur
    tt = t(dur)
    x = np.zeros(len(tt))
    for i in range(1, 14):
        amp = (1.0 / i) * (0.55 + 0.45 * load) ** (i / 6)
        x += amp * np.sin(2 * np.pi * f * i * tt + 0.3 * i)
    pulse = (0.5 + 0.5 * np.sin(2 * np.pi * f * 2 * tt)) ** 3
    x = x * (0.65 + 0.5 * pulse)
    x += band(noise(dur, seed), 300, 2400 + 3000 * rpm_frac) * 0.10
    x = lowpass(x, 900 + 4200 * rpm_frac)
    return normalize(loopify(x), 0.85)

def build_engine_driving():
    for name, rpm, load in [("idle", 0.06, 0.25), ("low", 0.3, 0.5),
                            ("mid", 0.55, 0.65), ("high", 0.85, 0.85),
                            ("load", 0.7, 1.0), ("nitro", 0.97, 1.0)]:
        add(f"engine/{name}", engine_loop(rpm, load=load, seed=300 + int(rpm * 100)),
            "engine", True, f"Engine {name} seamless loop")
    shift = mix(harm(320, 0.32, [1, 0.5, 0.25], glide=0.55) * env(int(0.32 * SR), 0.004, 0.2),
                band(noise(0.2, 401), 800, 4000) * decay(0.2, 0.05) * 0.4)
    add("engine/gear_shift", normalize(shift, 0.8), "engine", False, "Gear shift blip")
    bf = np.zeros(int(0.5 * SR))
    for i, at in enumerate([0, 0.09, 0.21]):
        place(bf, lowpass(noise(0.18, 410 + i), 700) * decay(0.18, 0.035) * (1 - i * 0.25), at)
        place(bf, tone(90, 0.15, glide=0.5) * decay(0.15, 0.04), at)
    add("engine/backfire", normalize(bf), "engine", False, "Exhaust backfire pops")
    # driving loops
    skid = band(noise(2.0, 501), 900, 5200) * 0.8
    skid += tone(1150, 2.0) * 0.10 * (0.6 + 0.4 * np.sin(2 * np.pi * 7 * t(2.0)))
    add("driving/skid_drift", normalize(loopify(skid), 0.8), "driving", True, "Drift skid loop")
    hb = band(noise(1.2, 502), 600, 3800) * env(int(1.2 * SR), 0.03, 0.5, 0.6)
    add("driving/handbrake", normalize(hb, 0.8), "driving", False, "Handbrake scrub")
    for name, lo, hi, amp in [("wind_low", 200, 900, 0.5), ("wind_high", 350, 2600, 0.85)]:
        w = band(noise(3.0, 510 + lo), lo, hi)
        w *= 0.8 + 0.2 * np.sin(2 * np.pi * 0.4 * t(3.0))
        add(f"driving/{name}", normalize(loopify(w), amp), "driving", True, f"{name} loop")
    for name, lo, hi, seed in [("surface_sand", 250, 1600, 520),
                               ("surface_gravel", 500, 5000, 521),
                               ("surface_wet", 700, 6500, 522)]:
        s = band(noise(2.0, seed), lo, hi)
        if name == "surface_gravel":
            s *= (np.random.default_rng(seed).random(len(s)) > 0.93) * 2 + 0.35
        add(f"driving/{name}", normalize(loopify(s), 0.7), "driving", True, f"{name} rumble loop")
    kerb = np.zeros(int(0.4 * SR))
    for at in (0, 0.11):
        place(kerb, lowpass(noise(0.12, 530), 500) * decay(0.12, 0.03), at)
        place(kerb, tone(75, 0.14, glide=0.6) * decay(0.14, 0.045), at)
    add("driving/kerb_bump", normalize(kerb), "driving", False, "Kerb/bump double thump")
    add("driving/bump_single", normalize(mix(
        lowpass(noise(0.16, 531), 450) * decay(0.16, 0.04),
        tone(68, 0.2, glide=0.55) * decay(0.2, 0.06))), "driving", False, "Speed bump thump")
    nitro = mix(band(noise(1.4, 540), 500, 6000) * env(int(1.4 * SR), 0.08, 0.7, 0.5),
                harm(220, 1.4, [1, 0.4], glide=2.2) * 0.35 * env(int(1.4 * SR), 0.05, 0.8, 0.4))
    add("driving/nitro_boost", normalize(nitro), "driving", False, "Nitro whoosh-up")
    add("driving/nitro_loop", normalize(loopify(
        band(noise(2.0, 541), 600, 7000) * 0.8 +
        harm(440, 2.0, [1, 0.3]) * 0.18), 0.8), "driving", True, "Nitro sustain loop")

def build_impacts_gameplay_ui():
    scrape = band(noise(1.6, 601), 1200, 8000) * env(int(1.6 * SR), 0.02, 0.6, 0.55)
    scrape += tone(2400, 1.6, glide=0.8) * 0.08
    add("impact/scrape", normalize(loopify(scrape), 0.75), "impact", True, "Wall scrape loop")
    for name, dur, seed, sub in [("crash_light", 0.35, 610, 90),
                                 ("crash_medium", 0.6, 611, 65),
                                 ("crash_heavy", 1.1, 612, 45)]:
        c = mix(lowpass(noise(dur, seed), 900) * decay(dur, dur * 0.22),
                band(noise(dur, seed + 1), 1500, 7000) * decay(dur, dur * 0.1) * 0.6,
                tone(sub, dur, glide=0.5) * decay(dur, dur * 0.3))
        add(f"impact/{name}", normalize(c), "impact", False, f"{name.replace('_',' ')}")
    glass = np.zeros(int(0.7 * SR)); rng = np.random.default_rng(620)
    for i in range(26):
        at = rng.random() * 0.35; f = 2800 + rng.random() * 5200
        place(glass, tone(f, 0.18) * decay(0.18, 0.03) * (0.4 + rng.random() * 0.6), at)
    place(glass, highpass(noise(0.3, 621), 5000) * decay(0.3, 0.06), 0)
    add("impact/glass", normalize(glass, 0.8), "impact", False, "Glass shatter")
    metal = mix(harm(180, 0.8, [1, 2.7, 4.1, 5.4]) * decay(0.8, 0.18),
                band(noise(0.8, 630), 400, 3500) * decay(0.8, 0.12) * 0.7)
    # inharmonic partials
    tt = t(0.8)
    for f, a in [(517, 0.4), (823, 0.3), (1244, 0.22), (1970, 0.15)]:
        metal += np.sin(2 * np.pi * f * tt) * a * decay(0.8, 0.14)
    add("impact/metal_crunch", normalize(metal), "impact", False, "Metal crunch/clang")
    # gameplay
    cp = np.zeros(int(0.8 * SR))
    for i, m in enumerate([74, 81]):
        place(cp, pluck(m, 0.6, 0.5) * 0.65, i * 0.11)
    add("gameplay/checkpoint", normalize(cp, 0.85), "gameplay", False, "Checkpoint chime")
    whoosh = band(noise(0.55, 640), 400, 5000) * np.sin(np.pi * t(0.55) / 0.55) ** 2
    add("gameplay/near_miss", normalize(widen(whoosh, 14), 0.85), "gameplay", False, "Near-miss whoosh")
    add("gameplay/overtake", normalize(mix(
        harm(520, 0.4, [1, 0.35], glide=1.6) * env(int(0.4 * SR), 0.01, 0.25),
        band(noise(0.4, 641), 600, 4500) * np.sin(np.pi * t(0.4) / 0.4) ** 2 * 0.5), 0.8),
        "gameplay", False, "Overtake riser")
    pu = np.zeros(int(0.7 * SR))
    for i, m in enumerate([69, 76, 81, 88]):
        place(pu, pluck(m, 0.45, 0.45) * 0.55, i * 0.07)
    add("gameplay/powerup_pickup", normalize(pu, 0.85), "gameplay", False, "Power-up pickup")
    add("gameplay/powerup_use", normalize(mix(
        harm(300, 0.5, [1, 0.5, 0.25], glide=2.4) * env(int(0.5 * SR), 0.01, 0.35),
        band(noise(0.5, 642), 500, 6000) * decay(0.5, 0.18) * 0.5)), "gameplay", False, "Power-up use")
    warn = np.zeros(int(0.9 * SR))
    for at in (0, 0.3, 0.6):
        place(warn, harm(880, 0.22, [1, 0.5, 0.3]) * env(int(0.22 * SR), 0.005, 0.12) * 0.8, at)
    add("gameplay/elimination_warning", normalize(warn, 0.85), "gameplay", False, "Elimination warning")
    add("gameplay/drift_tick", normalize(
        pluck(88, 0.16, 0.4) * 0.7, 0.7), "gameplay", False, "Drift score tick")
    coin = np.zeros(int(0.6 * SR))
    for i in range(5):
        place(coin, tone(1560 + i * 220, 0.22) * decay(0.22, 0.05) * 0.55, i * 0.06)
    add("gameplay/coin_reward", normalize(coin, 0.8), "gameplay", False, "Coin reward cascade")
    star = np.zeros(int(1.0 * SR))
    for i, m in enumerate([81, 86, 93]):
        place(star, pluck(m, 0.7, 0.5) * 0.6, i * 0.16)
    add("gameplay/star_reward", normalize(star, 0.85), "gameplay", False, "Star reward")
    fan = np.zeros(int(1.8 * SR))
    for i, m in enumerate([62, 66, 69, 74]):
        place(fan, harm(note_freq(m), 0.5, [1, 0.5, 0.25]) *
              env(int(0.5 * SR), 0.01, 0.3) * 0.55, i * 0.16)
    place(fan, pad_chord([62, 66, 69, 74], 1.1), 0.64)
    add("gameplay/unlock_fanfare", widen(normalize(fan)), "gameplay", False, "Unlock fanfare")
    add("gameplay/wrong_way", normalize(mix(
        harm(440, 0.5, [1, 0.4], glide=0.8), harm(466, 0.5, [1, 0.4], glide=0.8)) *
        env(int(0.5 * SR), 0.01, 0.3), 0.75), "gameplay", False, "Wrong-way buzz")
    # UI
    ui = {
        "click": (pluck(84, 0.14, 0.35) * 0.8, "UI click"),
        "hover": (tone(1250, 0.07) * decay(0.07, 0.025) * 0.5, "UI hover tick"),
        "back": (harm(700, 0.2, [1, 0.3], glide=0.62) * env(int(0.2 * SR), 0.005, 0.12), "UI back"),
        "confirm": (mix(pluck(76, 0.3, 0.4), np.roll(pluck(83, 0.35, 0.4), int(0.07 * SR))), "UI confirm"),
        "error": (mix(harm(220, 0.3, [1, 0.5, 0.3]), harm(233, 0.3, [1, 0.5, 0.3])) *
                  env(int(0.3 * SR), 0.005, 0.18), "UI error buzz"),
        "purchase": (mix(pluck(81, 0.4, 0.45), np.roll(pluck(88, 0.5, 0.45), int(0.09 * SR)),
                         np.roll(tone(2093, 0.4) * decay(0.4, 0.1) * 0.4, int(0.18 * SR))), "Purchase chime"),
        "equip": (mix(band(noise(0.25, 650), 1000, 6000) * decay(0.25, 0.06),
                      pluck(79, 0.35, 0.4) * 0.7), "Equip clunk+chime"),
        "pause": (harm(880, 0.25, [1, 0.3], glide=0.75) * env(int(0.25 * SR), 0.005, 0.15), "Pause"),
        "resume": (harm(660, 0.25, [1, 0.3], glide=1.33) * env(int(0.25 * SR), 0.005, 0.15), "Resume"),
    }
    for name, (sig, desc) in ui.items():
        add(f"ui/{name}", normalize(sig, 0.75), "ui", False, desc)

def build_ambience():
    city = band(noise(6.0, 701), 80, 900) * (0.75 + 0.25 * np.sin(2 * np.pi * 0.13 * t(6.0)))
    add("ambience/city_night", widen(normalize(loopify(city), 0.55), 17), "ambience", True, "City night bed")
    water = band(noise(6.0, 702), 300, 2200) * (0.7 + 0.3 * np.sin(2 * np.pi * 0.21 * t(6.0) + 1))
    birds = np.zeros(int(6.0 * SR)); rng = np.random.default_rng(703)
    for i in range(14):
        at = rng.random() * 5.4; f = 2400 + rng.random() * 1800
        chirp = tone(f, 0.16, glide=1.25) * env(int(0.16 * SR), 0.01, 0.1) * 0.22
        place(birds, chirp, at)
    add("ambience/nile", widen(normalize(loopify(mix(water * 0.7, birds)), 0.6), 15),
        "ambience", True, "Nile water + birds")
    downtown = band(noise(6.0, 704), 120, 1400) * 0.8
    horns = np.zeros(int(6.0 * SR)); rng = np.random.default_rng(705)
    for i in range(7):
        at = rng.random() * 5.2; f = 340 + rng.random() * 160
        h = harm(f, 0.45, [1, 0.6, 0.3]) * env(int(0.45 * SR), 0.02, 0.2) * 0.16
        place(horns, h, at)
    add("ambience/downtown", widen(normalize(loopify(mix(downtown, horns)), 0.6), 13),
        "ambience", True, "Downtown traffic + horns/cafe murmur bed")
    desert = band(noise(6.0, 706), 150, 1100) * (0.6 + 0.4 * np.sin(2 * np.pi * 0.09 * t(6.0)))
    add("ambience/desert_wind", widen(normalize(loopify(desert), 0.55), 19),
        "ambience", True, "Desert wind")
    hwy = band(noise(6.0, 707), 250, 3000) * (0.8 + 0.2 * np.sin(2 * np.pi * 0.3 * t(6.0)))
    add("ambience/highway", widen(normalize(loopify(hwy), 0.6), 11),
        "ambience", True, "Highway rush")
    crowd = band(noise(5.0, 708), 400, 3200) * (0.75 + 0.25 * np.sin(2 * np.pi * 0.17 * t(5.0)))
    add("ambience/crowd_loop", widen(normalize(loopify(crowd), 0.6), 16),
        "ambience", True, "Crowd bed loop")
    cheer = band(noise(2.6, 709), 400, 3600) * np.sin(np.pi * t(2.6) / 2.6) ** 1.5
    claps = np.zeros(int(2.6 * SR)); rng = np.random.default_rng(710)
    for i in range(60):
        place(claps, band(noise(0.08, 720 + i), 900, 4500) * decay(0.08, 0.02) * 0.35,
              0.25 + rng.random() * 1.9)
    add("ambience/crowd_cheer", widen(normalize(mix(cheer, claps)), 14),
        "ambience", False, "Crowd cheer swell")
    horn = harm(370, 0.7, [1, 0.65, 0.35, 0.18]) * env(int(0.7 * SR), 0.015, 0.25)
    add("ambience/car_horn", normalize(horn, 0.8), "ambience", False, "Traffic car horn")

# ---------- output ----------
META_TEMPLATE = """fileFormatVersion: 2
guid: {guid}
AudioImporter:
  externalObjects: {{}}
  serializedVersion: 7
  defaultSettings:
    loadType: {load}
    sampleRateSetting: 0
    sampleRateOverride: 32000
    compressionFormat: 1
    quality: 0.85
    conversionMode: 0
  platformSettingOverrides: {{}}
  forceToMono: {mono}
  normalize: 0
  preloadAudioData: 1
  loadInBackground: {bg}
  ambisonic: 0
  3D: 1
"""
FOLDER_META = """fileFormatVersion: 2
guid: {guid}
folderAsset: yes
DefaultImporter:
  externalObjects: {{}}
  userData:
  assetBundleName:
  assetBundleVariant:
"""
def guid_for(rel): return hashlib.md5(("3fareet-audio:" + rel).encode()).hexdigest()
def write_wav(path, arr):
    if arr.ndim == 1: arr = arr[:, None]
    pcm = np.clip(arr, -1, 1)
    ints = (pcm * 32767).astype("<i2")
    ch = arr.shape[1]; data = ints.tobytes()
    with open(path, "wb") as f:
        f.write(b"RIFF" + struct.pack("<I", 36 + len(data)) + b"WAVEfmt " +
                struct.pack("<IHHIIHH", 16, 1, ch, SR, SR * ch * 2, ch * 2, 16) +
                b"data" + struct.pack("<I", len(data)) + data)

def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--out", default=DEFAULT_OUT)
    out = ap.parse_args().out
    build_music(); build_engine_driving(); build_impacts_gameplay_ui(); build_ambience()
    report = []
    folders = set()
    for name, (arr, cat, loop, desc) in sorted(SOUNDS.items()):
        rel = name + ".wav"; path = os.path.join(out, rel)
        os.makedirs(os.path.dirname(path), exist_ok=True)
        folders.add(os.path.dirname(rel))
        write_wav(path, arr)
        stereo_ = arr.ndim == 2
        meta = META_TEMPLATE.format(guid=guid_for(rel),
                                    load=2 if cat in ("music", "ambience") else 0,
                                    mono=0 if stereo_ else 1,
                                    bg=1 if cat in ("music", "ambience") else 0)
        with open(path + ".meta", "w") as f: f.write(meta)
        flat = arr.flatten()
        rms = float(np.sqrt(np.mean(flat ** 2))); peak = float(np.max(np.abs(flat)))
        seam = float(np.max(np.abs(arr[0] - arr[-1]))) if loop else None
        report.append(dict(name=name, category=cat, loop=loop, description=desc,
                           seconds=round(len(arr) / SR, 3),
                           channels=2 if stereo_ else 1,
                           rms_db=round(20 * math.log10(rms + 1e-12), 1),
                           peak=round(peak, 3), loop_seam=seam,
                           bytes=os.path.getsize(path)))
    for d in sorted(folders):
        mp = os.path.join(out, d) + ".meta"
        with open(mp, "w") as f: f.write(FOLDER_META.format(guid=guid_for(d)))
    rep_path = os.path.join(ROOT, "docs/audio/sound_validation.json")
    os.makedirs(os.path.dirname(rep_path), exist_ok=True)
    with open(rep_path, "w") as f: json.dump(report, f, indent=1, ensure_ascii=False)
    total = sum(r["bytes"] for r in report)
    print(f"{len(report)} sounds, {total/1048576:.2f} MiB WAV masters")
    for r in report:
        flag = ""
        if r["peak"] > 0.95: flag += " CLIP?"
        if r["loop"] and r["loop_seam"] and r["loop_seam"] > 0.25: flag += " SEAM?"
        print(f"  {r['name']:34s} {r['seconds']:6.2f}s rms {r['rms_db']:6.1f}dB peak {r['peak']:.2f}{flag}")

if __name__ == "__main__":
    main()
