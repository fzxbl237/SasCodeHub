"""Builds the SasCodeHub promo soundtrack (music bed + sfx + Chinese voice-over).

Everything is synthesized deterministically with numpy/scipy, the VO clips come from
edge-tts (assets/audio/vo*.mp3), and the stems are mixed to assets/audio/mix_raw.wav.
The final loudness pass is done with ffmpeg loudnorm (see build_mix.ps1).
"""

import json
import os
import subprocess

import numpy as np
from scipy import signal
from scipy.io import wavfile
from scipy.ndimage import uniform_filter1d

SR = 44100
DUR = 62.0
N = int(SR * DUR)
BPM = 100.0
BEAT = 60.0 / BPM
BAR = 4 * BEAT
SLOT = BEAT / 2

HERE = os.path.dirname(os.path.abspath(__file__))
AUDIO_DIR = os.path.normpath(os.path.join(HERE, "..", "assets", "audio"))
FFMPEG = r"C:\Users\zhi\AppData\Local\Temp\opencode\fftools\node_modules\@ffmpeg-installer\win32-x64\ffmpeg.exe"

rng = np.random.default_rng(20261220)

# ---------------------------------------------------------------- helpers


def mtof(m):
    return 440.0 * 2 ** ((m - 69) / 12.0)


def db(x):
    return 10 ** (x / 20.0)


def add(buf, sig, start, gain=1.0, pan=0.0):
    i0 = int(round(start * SR))
    if i0 >= N or i0 + len(sig) <= 0:
        return
    if i0 < 0:
        sig = sig[-i0:]
        i0 = 0
    sig = sig[: N - i0]
    if sig.ndim == 1:
        a = (pan + 1.0) * np.pi / 4.0
        buf[i0 : i0 + len(sig), 0] += sig * gain * np.cos(a)
        buf[i0 : i0 + len(sig), 1] += sig * gain * np.sin(a)
    else:
        buf[i0 : i0 + len(sig)] += sig * gain


def rms_db(x):
    return 20 * np.log10(np.sqrt(np.mean(x**2)) + 1e-12)


def peak_db(x):
    return 20 * np.log10(np.max(np.abs(x)) + 1e-12)


def normalize_rms(x, target_db, ceil_db=-2.0):
    g = db(target_db) / (np.sqrt(np.mean(x**2)) + 1e-12)
    y = x * g
    pk = np.max(np.abs(y))
    if pk > db(ceil_db):
        y *= db(ceil_db) / pk
    return y


def normalize_peak(x, target_db):
    y = x * (db(target_db) / (np.max(np.abs(x)) + 1e-12))
    return y


# ---------------------------------------------------------------- instruments


def kick():
    n = int(0.5 * SR)
    t = np.arange(n) / SR
    f = 44 + 85 * np.exp(-t / 0.032)
    ph = 2 * np.pi * np.cumsum(f) / SR
    body = np.sin(ph) * np.exp(-t / 0.16)
    click = rng.standard_normal(n) * np.exp(-t / 0.002) * 0.12
    sos = signal.butter(2, 2500, "low", fs=SR, output="sos")
    click = signal.sosfilt(sos, click)
    env = np.clip(t / 0.002, 0, 1)
    x = np.tanh(1.3 * (body + click)) * env
    fade = int(0.04 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def clap():
    n = int(0.34 * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    sos = signal.butter(2, [850, 3600], "bandpass", fs=SR, output="sos")
    x = signal.sosfilt(sos, noise)
    env = np.zeros(n)
    for off, amp in [(0.0, 0.55), (0.011, 0.7), (0.023, 1.0)]:
        d = t - off
        env += amp * np.exp(-d / 0.012) * (d >= 0)
    env += 0.55 * np.exp(-np.clip(t - 0.03, 0, None) / 0.085) * (t >= 0.03)
    x = x * env
    fade = int(0.02 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def hat_closed(tau=0.03, length=0.11):
    n = int(length * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    sos = signal.butter(3, 7200, "high", fs=SR, output="sos")
    x = signal.sosfilt(sos, noise)
    env = np.exp(-t / tau) * np.clip(t / 0.0015, 0, 1)
    fade = int(0.01 * SR)
    x = x * env
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def shaker(tau=0.022, length=0.09):
    n = int(length * SR)
    t = np.arange(n) / SR
    noise = rng.standard_normal(n)
    sos = signal.butter(2, [4800, 10500], "bandpass", fs=SR, output="sos")
    x = signal.sosfilt(sos, noise)
    env = np.clip(t / 0.012, 0, 1) * np.exp(-t / tau)
    fade = int(0.008 * SR)
    x = x * env
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def bass_note(freq, dur, vel=1.0):
    n = int(dur * SR)
    t = np.arange(n) / SR
    ph = 2 * np.pi * freq * t
    x = np.sin(ph) + 0.34 * np.sin(2 * ph) + 0.11 * np.sin(3 * ph)
    x = np.tanh(1.25 * x)
    sos = signal.butter(2, 430, "low", fs=SR, output="sos")
    x = signal.sosfilt(sos, x)
    a = np.clip(t / 0.007, 0, 1)
    d = 0.58 + 0.42 * np.exp(-t / 0.32)
    r = np.clip((dur - t) / 0.055, 0, 1)
    return x * a * d * r * vel


def pluck(freq, dur=0.9, vel=1.0):
    n = int(dur * SR)
    t = np.arange(n) / SR
    sig = np.zeros(n)
    for det in (-0.0013, 0.0013):
        ph = 2 * np.pi * freq * (1 + det) * t
        sig += (
            np.sin(ph)
            + 0.42 * np.sin(2 * ph + 0.3) * np.exp(-t / 0.11)
            + 0.2 * np.sin(3 * ph + 1.1) * np.exp(-t / 0.075)
            + 0.07 * np.sin(4 * ph + 2.0) * np.exp(-t / 0.05)
        )
    sig *= 0.5
    # soft body glow an octave below
    sig += 0.16 * np.sin(2 * np.pi * freq * 0.5 * t) * np.exp(-t / 0.22)
    nb = rng.standard_normal(n) * np.exp(-t / 0.0035) * 0.22
    sos = signal.butter(2, 3600, "low", fs=SR, output="sos")
    sig = (sig + signal.sosfilt(sos, nb)) * np.exp(-t / 0.185) * np.clip(t / 0.002, 0, 1)
    fade = int(0.04 * SR)
    sig[-fade:] *= np.linspace(1, 0, fade)
    return sig * vel


def pad_chord(freqs, dur, attack=0.55, release=0.85):
    total = dur + release
    n = int(total * SR)
    t = np.arange(n) / SR
    out = np.zeros((n, 2))
    pans = [-0.42, 0.28, -0.16, 0.44, 0.02]
    for idx, f in enumerate(freqs):
        sig = np.zeros(n)
        for det in (-0.0038, 0.0038):
            ff = f * (1 + det)
            for k in range(1, 7):
                sig += np.sin(2 * np.pi * ff * k * t + rng.uniform(0, 2 * np.pi)) / (k**1.85)
        env = np.sin(np.clip(t / attack, 0, 1) * np.pi / 2) ** 2
        env *= np.clip((total - t) / release, 0, 1) ** 1.4
        sig *= env
        a = (pans[idx % 5] + 1.0) * np.pi / 4.0
        out[:, 0] += sig * np.cos(a)
        out[:, 1] += sig * np.sin(a)
    sos_hp = signal.butter(2, 95, "high", fs=SR, output="sos")
    sos_lp = signal.butter(2, 2100, "low", fs=SR, output="sos")
    out = signal.sosfilt(sos_lp, signal.sosfilt(sos_hp, out, axis=0), axis=0)
    return out / len(freqs)


def sub_note(freq, dur, attack=0.25, release=0.5):
    n = int((dur + release) * SR)
    t = np.arange(n) / SR
    x = np.sin(2 * np.pi * freq * t)
    env = np.sin(np.clip(t / attack, 0, 1) * np.pi / 2) ** 2 * np.clip((dur + release - t) / release, 0, 1) ** 1.3
    return x * env


def whoosh(dur=0.62):
    n = int(dur * SR)
    t = np.arange(n) / SR
    u = t / dur
    noise = rng.standard_normal(n)
    sos_lo = signal.butter(2, [260, 1600], "bandpass", fs=SR, output="sos")
    sos_hi = signal.butter(2, [1300, 7000], "bandpass", fs=SR, output="sos")
    x = signal.sosfilt(sos_lo, noise) * (1 - u) ** 1.4 + signal.sosfilt(sos_hi, noise) * u**2.0 * 1.1
    env = u**2.2
    fade = int(0.035 * SR)
    env[-fade:] *= np.linspace(1, 0, fade)
    return x * env


def impact():
    n = int(1.1 * SR)
    t = np.arange(n) / SR
    f = 43 + 38 * np.exp(-t / 0.05)
    ph = 2 * np.pi * np.cumsum(f) / SR
    low = np.sin(ph) * np.exp(-t / 0.26)
    noise = rng.standard_normal(n)
    sos = signal.butter(2, [180, 2600], "bandpass", fs=SR, output="sos")
    air = signal.sosfilt(sos, noise) * np.exp(-t / 0.12) * 0.4
    x = np.tanh(1.2 * (low + air)) * np.clip(t / 0.003, 0, 1)
    fade = int(0.1 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def pop(f0=700, f1=1250, dur=0.1):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = f0 + (f1 - f0) * (t / dur) ** 0.6
    ph = 2 * np.pi * np.cumsum(f) / SR
    x = np.sin(ph) * np.exp(-t / 0.03) * np.clip(t / 0.002, 0, 1)
    fade = int(0.01 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def bell(freq, dur=2.4, tau=0.65):
    n = int(dur * SR)
    t = np.arange(n) / SR
    x = (
        np.sin(2 * np.pi * freq * t)
        + 0.42 * np.sin(2 * np.pi * freq * 2.01 * t) * np.exp(-t / 0.22)
        + 0.2 * np.sin(2 * np.pi * freq * 3.0 * t) * np.exp(-t / 0.1)
    )
    x *= np.exp(-t / tau) * np.clip(t / 0.004, 0, 1)
    fade = int(0.1 * SR)
    x[-fade:] *= np.linspace(1, 0, fade)
    return x


def reverb_ir(length=2.2, tau=0.42):
    n = int(length * SR)
    t = np.arange(n) / SR
    ir = np.zeros((n, 2))
    for ch in range(2):
        noise = rng.standard_normal(n)
        sos = signal.butter(2, [180, 5200], "bandpass", fs=SR, output="sos")
        x = signal.sosfilt(sos, noise) * np.exp(-t / tau)
        x *= np.clip(t / 0.012, 0, 1)
        ir[:, ch] = x
    ir /= np.sqrt(np.sum(ir**2, axis=0, keepdims=True))
    return ir


def convolve_reverb(buf, ir, wet=0.25):
    out = np.zeros_like(buf)
    for ch in range(2):
        out[:, ch] = signal.fftconvolve(buf[:, ch], ir[:, ch], mode="full")[:N]
    return out * wet


# ---------------------------------------------------------------- harmony map

# chords as pad midi notes + root midi + pluck motif (8 eighth-note slots)
CHORDS = {
    "D": {"pad": [50, 57, 61, 66, 69], "root": 38, "motif": [74, 81, 0, 78, 81, 0, 76, 78]},
    "Bm": {"pad": [47, 54, 57, 62, 66], "root": 35, "motif": [71, 78, 0, 74, 78, 81, 0, 78]},
    "G": {"pad": [43, 50, 54, 59, 62], "root": 31, "motif": [74, 79, 0, 83, 79, 78, 0, 74]},
    "A": {"pad": [45, 52, 55, 61, 64], "root": 33, "motif": [76, 81, 0, 85, 81, 79, 0, 76]},
}


def chord_of_bar(b):
    if b <= 21:
        return ["D", "Bm", "G", "A"][b % 4]
    if b == 22:
        return "D"
    if b == 23:
        return "Bm"
    if b == 24:
        return "G"
    return "D"


# ---------------------------------------------------------------- build stems

pad_buf = np.zeros((N, 2))
pluck_buf = np.zeros((N, 2))
bass_buf = np.zeros((N, 2))
drum_buf = np.zeros((N, 2))
fx_buf = np.zeros((N, 2))

kick_times = []

for b in range(0, 27):
    bar_t = b * BAR
    if bar_t >= DUR:
        break
    name = chord_of_bar(b)
    ch = CHORDS[name]

    # ---- pad + sub
    pad_dur = min(BAR, DUR - bar_t)
    if pad_dur > 0.5:
        pad = pad_chord([mtof(m) for m in ch["pad"]], pad_dur, attack=0.55, release=0.85)
        add(pad_buf, pad, max(0.0, bar_t - 0.18), gain=1.0)
        # sub-bass sine under the pad, root note of the chord
        sub = sub_note(mtof(ch["root"]), pad_dur, attack=0.35, release=0.6)
        add(bass_buf, sub, bar_t, gain=0.30)

    # ---- plucks
    motif = ch["motif"]
    for s in range(8):
        m = motif[s]
        if m == 0:
            continue
        t = bar_t + s * SLOT
        if t >= DUR - 0.6:
            continue
        if b <= 1:
            if s not in (0, 3, 6):
                continue
            vel = 0.42 if s == 0 else 0.34
            if s == 6:
                m = m + 12
            dur = 1.1
        elif b == 2:
            vel = 0.50 if s == 0 else 0.40
            dur = 0.95
        elif b == 22:
            vel = 0.62 if s == 0 else 0.48
            dur = 1.2
        elif b >= 23:
            if s not in (0, 3, 4, 6):
                continue
            vel = 0.60 if s == 0 else 0.46
            dur = 1.3
        else:
            vel = 0.80 if s == 0 else (0.68 if s in (3, 4) else 0.58)
            dur = 0.9
        sig = pluck(mtof(m), dur=dur, vel=vel)
        pan = 0.18 * (1 if s % 2 == 0 else -1)
        add(pluck_buf, sig, t, gain=1.0, pan=pan)
        # dotted-8th ping-pong echoes
        add(pluck_buf, sig, t + 0.45, gain=0.26, pan=-pan * 1.4)
        add(pluck_buf, sig, t + 0.90, gain=0.10, pan=pan * 1.2)
        if 8 <= b <= 21:
            shim = pluck(mtof(m + 12), dur=0.7, vel=vel * (0.24 if b < 12 else 0.30))
            add(pluck_buf, shim, t, gain=1.0, pan=-pan * 1.2)
            add(pluck_buf, shim, t + 0.45, gain=0.25, pan=pan)

    # ---- bass groove (bars 3..21)
    if 3 <= b <= 21:
        root = mtof(ch["root"])
        fifth = root * 1.5
        add(bass_buf, bass_note(root, 0.82, 0.95), bar_t + 0 * BEAT, gain=1.0)
        add(bass_buf, bass_note(root, 0.30, 0.60), bar_t + 1.5 * BEAT, gain=0.85)
        add(bass_buf, bass_note(fifth, 0.55, 0.72), bar_t + 2.5 * BEAT, gain=0.9)
        if b % 2 == 1:
            add(bass_buf, bass_note(root * 2, 0.22, 0.5), bar_t + 3.5 * BEAT, gain=0.7)

    # ---- drums (bars 3..21)
    if 3 <= b <= 21:
        for beat in range(4):
            tk = bar_t + beat * BEAT
            kick_times.append(tk)
            g = 0.82 if b < 8 else 1.0
            add(drum_buf, kick(), tk, gain=g)
        # offbeat hats + soft on-beat ticks
        for s in range(8):
            t = bar_t + s * SLOT
            if s % 2 == 1:
                add(drum_buf, hat_closed(tau=0.032), t, gain=0.24 if b < 8 else 0.30, pan=0.18)
            else:
                add(drum_buf, hat_closed(tau=0.02, length=0.08), t, gain=0.10, pan=-0.12)
        if b >= 8:
            for s in range(16):
                t = bar_t + s * 0.15
                if s % 2 == 1:
                    add(drum_buf, shaker(), t, gain=0.17, pan=0.3 if s % 4 == 1 else -0.25)
        if b % 2 == 1 and b >= 9:
            add(drum_buf, hat_closed(tau=0.11, length=0.32), bar_t + 7 * SLOT, gain=0.20, pan=-0.15)
        # claps from S4 (bar 11 = 26.4s) — scene starts 28.15 so enter at bar 12 (28.8)
        if b >= 12:
            g = 0.58 if b < 16 else 0.50
            add(drum_buf, clap(), bar_t + 1 * BEAT, gain=g, pan=-0.08)
            add(drum_buf, clap(), bar_t + 3 * BEAT, gain=g, pan=0.08)

# sidechain pump on pad + bass
pump = np.ones(N)
for tk in kick_times:
    i0 = int(tk * SR)
    n = min(int(0.42 * SR), N - i0)
    if n <= 0:
        continue
    tt = np.arange(n) / SR
    pump[i0 : i0 + n] -= 0.22 * np.exp(-tt / 0.115)
pump = np.clip(pump, 0.7, 1.0)[:, None]
pad_buf *= pump
bass_buf *= pump

# lowpassed pad reverb
ir = reverb_ir()
pad_wet = convolve_reverb(pad_buf, ir, wet=0.30)
pluck_wet = convolve_reverb(pluck_buf, ir, wet=0.24)

# ---- risers / impacts / sparkle (fx_buf)
transitions = [6.35, 18.3, 27.6, 32.45, 38.3, 44.4, 52.9]
for i, T in enumerate(transitions):
    w = whoosh(0.62)
    add(fx_buf, w, T - 0.50, gain=0.55 if i != 6 else 0.8, pan=-0.15)
    add(fx_buf, w, T - 0.46, gain=0.4, pan=0.25)
    imp = impact()
    big = 1.0 if i == 6 else 0.55 if i in (1, 4) else 0.42
    add(fx_buf, imp, T + 0.10, gain=big)

# S1 intro: soft airy swell before VO
add(fx_buf, whoosh(0.9), 0.0, gain=0.35)
# S8 logo landing shimmer (D major bells)
for k, (m, t, g, p) in enumerate(
    [(74, 53.45, 0.26, -0.3), (78, 53.60, 0.22, 0.25), (81, 53.78, 0.22, -0.1), (86, 54.0, 0.16, 0.3)]
):
    add(fx_buf, bell(mtof(m), dur=3.2, tau=0.9), t, gain=g, pan=p)
# closing twinkle notes
for m, t, g, p in [(90, 57.62, 0.10, 0.35), (86, 58.4, 0.08, -0.3), (93, 59.15, 0.07, 0.2)]:
    add(fx_buf, bell(mtof(m), dur=2.4, tau=0.6), t, gain=g, pan=p)

# UI accents
def ui_pop(t, f0, f1, g=0.14, p=0.0):
    add(fx_buf, pop(f0, f1), t, gain=g, pan=p)


ui_pop(14.62, 760, 1320, 0.13, 0.15)          # search callout
ui_pop(23.86, 560, 900, 0.14, 0.2)            # preview card pops
add(fx_buf, bell(mtof(88), dur=1.2, tau=0.28), 29.90, gain=0.09, pan=0.1)   # star toggle
add(fx_buf, bell(mtof(93), dur=1.2, tau=0.30), 30.02, gain=0.08, pan=-0.1)
ui_pop(29.90, 620, 980, 0.12, 0.0)
ui_pop(34.88, 700, 1150, 0.11, 0.1)           # editor highlight ring
ui_pop(36.16, 820, 1280, 0.11, 0.2)           # validation pill
add(fx_buf, bell(mtof(86), dur=1.0, tau=0.25), 36.20, gain=0.07, pan=0.2)
ui_pop(40.86, 560, 840, 0.13, 0.25)           # theme toggle
ui_pop(46.32, 520, 820, 0.11, -0.1)           # sqlite catalog ring
ui_pop(47.90, 660, 1000, 0.11, 0.1)           # sqlite document store ring
ui_pop(50.72, 600, 980, 0.12, 0.0)            # local badge

# ---------------------------------------------------------------- balance stems

pad_total = normalize_rms(pad_buf + pad_wet, -27.0, ceil_db=-8.0)
pluck_total = normalize_rms(pluck_buf + pluck_wet, -24.5, ceil_db=-6.0)
bass_total = normalize_rms(bass_buf, -21.5, ceil_db=-8.0)
drum_total = normalize_peak(drum_buf, -6.0)
fx_total = normalize_peak(fx_buf, -6.0)

music = pad_total + pluck_total + bass_total + drum_total
print("raw stem peaks (dB): pad %.1f pluck %.1f bass %.1f drum %.1f fx %.1f" % (
    peak_db(pad_total), peak_db(pluck_total), peak_db(bass_total), peak_db(drum_total), peak_db(fx_total)))
print("raw music rms %.1f dB, peak %.1f dB" % (rms_db(music), peak_db(music)))

# gentle glue on music: scale to target, soft-limit peaks
music *= db(-20.5) / rms_db(music)
music = np.tanh(music * 1.15) / 1.15
music *= db(-20.5) / rms_db(music)
fx_total = normalize_peak(fx_buf, -8.5)

# ---------------------------------------------------------------- voice-over

VO_STARTS = {
    "vo1": 0.75,
    "vo2": 7.55,
    "vo3": 19.50,
    "vo4": 28.70,
    "vo5": 33.50,
    "vo6": 39.50,
    "vo7": 45.55,
    "vo8": 54.15,
}

vo_buf = np.zeros((N, 2))
vo_env = np.zeros(N)
vo_report = []
for name, start in VO_STARTS.items():
    mp3 = os.path.join(AUDIO_DIR, name + ".mp3")
    wav_tmp = os.path.join(AUDIO_DIR, name + "_dec.wav")
    subprocess.run(
        [FFMPEG, "-y", "-loglevel", "error", "-i", mp3, "-ar", str(SR), "-ac", "1", wav_tmp], check=True
    )
    sr, data = wavfile.read(wav_tmp)
    os.remove(wav_tmp)
    x = data.astype(np.float64) / 32768.0
    # normalize each clip to the same speech RMS
    active = x[np.abs(x) > 0.01]
    g = db(-17.0) / (np.sqrt(np.mean(active**2)) + 1e-12)
    x *= g
    pk = np.max(np.abs(x))
    if pk > db(-1.5):
        x *= db(-1.5) / pk
    dur = len(x) / SR
    vo_report.append((name, start, dur, rms_db(x), peak_db(x)))
    # trim trailing silence (keep 0.05)
    thr = np.where(np.abs(x) > 0.004)[0]
    end = min(len(x), (thr[-1] + int(0.08 * SR)) if len(thr) else len(x))
    x = x[:end]
    add(vo_buf, x, start, gain=1.0, pan=0.0)

# ducking envelope
duck = np.zeros(N)
for name, start, dur, _, _ in vo_report:
    a = max(0.0, start - 0.12)
    b = start + dur + 0.12
    i0, i1 = int(a * SR), min(N, int(b * SR))
    duck[i0:i1] = 1.0
k_att = int(0.28 * SR)
k_rel = int(0.55 * SR)
duck = uniform_filter1d(duck, size=k_att, mode="nearest")
duck = uniform_filter1d(duck, size=k_rel, mode="nearest")
duck = np.clip(duck, 0.0, 1.0)
music_gain = 1.0 - 0.34 * duck

mix = music * music_gain[:, None] + fx_total + vo_buf
# global safety + gentle fade in/out
fade_in = int(0.25 * SR)
mix[:fade_in] *= np.linspace(0, 1, fade_in)[:, None]
fade_out_start = int(60.2 * SR)
mix[fade_out_start:] *= np.linspace(1, 0, N - fade_out_start)[:, None] ** 1.5

print("VO clips:")
for r in vo_report:
    print("  %s @ %.2fs dur %.2fs rms %.1f dB peak %.1f dB" % r)
print("pre-master mix: rms %.1f dB, peak %.1f dB" % (rms_db(mix), peak_db(mix)))

# write stems for inspection + raw mix for loudnorm
def write_wav(name, x):
    x16 = np.clip(x, -1, 1)
    wavfile.write(os.path.join(AUDIO_DIR, name), SR, (x16 * 32767.0).astype(np.int16))


write_wav("mix_raw.wav", mix)
write_wav("stem_music.wav", music * music_gain[:, None])
write_wav("stem_vo.wav", vo_buf)
write_wav("stem_fx.wav", fx_total)
with open(os.path.join(AUDIO_DIR, "vo_timing.json"), "w", encoding="utf-8") as f:
    json.dump([{"name": n, "start": s, "duration": round(d, 3)} for n, s, d, _, _ in vo_report], f, indent=1)
print("wrote mix_raw.wav")
