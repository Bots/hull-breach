#!/usr/bin/env python3
"""Synthesize Hull Breach's ambience loops and footstep one-shots.

Everything here is generated from scratch (noise, sines, filters), so the
output is original and has no third-party license. Re-run to regenerate:

    python3 tools/generate_audio.py

Writes Ogg Vorbis files into unity/HullBreach/Assets/Audio/{Ambient,SFX}
(needs numpy and an ffmpeg with libvorbis on PATH).

Loops are built so they repeat without a click: noise is shaped in the
frequency domain over exactly one loop length (circular, so the end runs
straight into the start), and every tone and modulation completes a whole
number of cycles per loop.
"""
import os
import subprocess
import tempfile
import wave

import numpy as np

RATE = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "unity", "HullBreach", "Assets", "Audio")
rng = np.random.default_rng(20261214)  # fixed seed: regenerating gives identical files.


def t_axis(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def shaped_noise(seconds, lo, hi, tilt=-3.0):
    """Circular noise band-limited to [lo, hi] Hz with a spectral tilt in dB/octave (-3 = pink)."""
    n = int(seconds * RATE)
    freqs = np.fft.rfftfreq(n, 1 / RATE)
    mag = np.zeros_like(freqs)
    band = (freqs >= lo) & (freqs <= hi)
    mag[band] = (freqs[band] / max(lo, 1.0)) ** (tilt / 6.02)
    # Soft edges (half an octave) so the band doesn't ring.
    for edge, direction in ((lo, -1), (hi, 1)):
        soft = (freqs > 0) & ~band & (np.abs(np.log2(np.maximum(freqs, 1e-9) / edge)) < 0.5) & (np.sign(freqs - edge) == direction)
        mag[soft] = (edge / max(lo, 1.0)) ** (tilt / 6.02) * (1 - np.abs(np.log2(freqs[soft] / edge)) / 0.5)
    phase = rng.uniform(0, 2 * np.pi, len(freqs))
    sig = np.fft.irfft(mag * np.exp(1j * phase), n)
    return sig / (np.max(np.abs(sig)) + 1e-12)


def loop_sine(seconds, freq):
    """A sine rounded to the nearest frequency that fits a whole number of cycles in the loop."""
    cycles = max(1, round(freq * seconds))
    return np.sin(2 * np.pi * cycles / seconds * t_axis(seconds))


def decay(t, tau):
    return np.exp(-t / tau)


def normalize(sig, peak_db=-3.0):
    return sig / (np.max(np.abs(sig)) + 1e-12) * 10 ** (peak_db / 20)


def write_ogg(sig, relpath):
    path = os.path.normpath(os.path.join(ROOT, relpath))
    pcm = (np.clip(sig, -1, 1) * 32767).astype(np.int16)
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
        tmp_path = tmp.name
    with wave.open(tmp_path, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(RATE)
        w.writeframes(pcm.tobytes())
    subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-i", tmp_path, "-c:a", "libvorbis", "-q:a", "5", path], check=True)
    os.remove(tmp_path)
    print(f"wrote {relpath} ({len(sig) / RATE:.2f}s)")


# --- Ambience loops -------------------------------------------------------

def vent_hiss():
    """Section B: coolant vents. Breathy air hiss that swells slowly, over a low pipe rumble."""
    s = 8.0
    t = t_axis(s)
    hiss = shaped_noise(s, 400, 6000, tilt=-2.0)
    swell = 0.65 + 0.35 * (0.5 + 0.5 * loop_sine(s, 0.25))  # two slow breaths per loop
    rumble = shaped_noise(s, 25, 140, tilt=-4.0)
    gurgle = shaped_noise(s, 150, 500, tilt=-3.0) * (0.5 + 0.5 * loop_sine(s, 1.375)) ** 4
    return normalize(0.55 * hiss * swell + 0.6 * rumble + 0.15 * gurgle)


def server_hum():
    """Section C: data room. Mains hum and harmonics, fan wash, and sparse drive-seek ticks."""
    s = 8.0
    t = t_axis(s)
    hum = sum(a * loop_sine(s, f) for f, a in ((60, 1.0), (120, 0.6), (180, 0.35), (240, 0.2), (300, 0.1)))
    fan = shaped_noise(s, 200, 2500, tilt=-4.5)
    whine = 0.05 * loop_sine(s, 7200) * (0.7 + 0.3 * loop_sine(s, 0.5))
    ticks = np.zeros_like(t)
    for start in np.sort(rng.uniform(0, s - 0.05, 22)):
        i = int(start * RATE)
        n = int(0.012 * RATE)
        burst = rng.standard_normal(n) * decay(np.arange(n) / RATE, 0.002)
        ticks[i:i + n] += burst * rng.uniform(0.2, 0.5)
    return normalize(0.35 * hum / 2.25 + 0.5 * fan + whine + 0.25 * ticks)


def alarm_klaxon():
    """Section D: a distant two-stage klaxon whoop, twice per loop, with a gap between."""
    s = 4.0
    t = t_axis(s)
    out = np.zeros_like(t)
    whoop_len = 1.3
    for start in (0.0, 2.0):
        mask = (t >= start) & (t < start + whoop_len)
        tt = t[mask] - start
        freq = 420 + 380 * (tt / whoop_len) ** 0.7
        phase = 2 * np.pi * np.cumsum(freq) / RATE
        tone = sum(np.sin(k * phase) / k for k in range(1, 7))  # band-limited saw: harsh but not fizzy
        env = np.minimum(1, tt / 0.05) * np.minimum(1, (whoop_len - tt) / 0.15)
        out[mask] += tone * env
    return normalize(out, peak_db=-4.0)


def beacon_ping():
    """Section E: a soft sonar-like ping every two seconds over a quiet warm pad."""
    s = 4.0
    t = t_axis(s)
    out = 0.08 * (loop_sine(s, 110) + 0.5 * loop_sine(s, 165))
    for start in (0.0, 2.0):
        tt = t - start
        on = tt >= 0
        ping = (np.sin(2 * np.pi * 1320 * tt) + 0.35 * np.sin(2 * np.pi * 1980 * tt) + 0.15 * np.sin(2 * np.pi * 2640 * tt)) * decay(np.maximum(tt, 0), 0.45)
        out += np.where(on, ping * np.minimum(1, np.maximum(tt, 0) / 0.004), 0)
    # The ping from the previous loop still ringing at t=0 (so the wrap is seamless).
    tt = t + 2.0
    out += (np.sin(2 * np.pi * 1320 * tt) + 0.35 * np.sin(2 * np.pi * 1980 * tt) + 0.15 * np.sin(2 * np.pi * 2640 * tt)) * decay(tt, 0.45)
    return normalize(out, peak_db=-4.0)


def electrical_buzz():
    """Section A: failing emergency lights. 100Hz ballast buzz that wavers, plus arcing crackles."""
    s = 6.0
    t = t_axis(s)
    phase = 2 * np.pi * 100 * t
    buzz = sum(np.sin(k * phase) / k ** 1.3 for k in range(1, 12))
    waver = 0.6 + 0.4 * (0.5 + 0.5 * loop_sine(s, 1 / 3)) * (0.8 + 0.2 * loop_sine(s, 2.5))
    crackle = np.zeros_like(t)
    for start in rng.uniform(0, s - 0.2, 14):
        i = int(start * RATE)
        n = int(rng.uniform(0.02, 0.12) * RATE)
        crackle[i:i + n] += rng.standard_normal(n) * (rng.random(n) < 0.08) * rng.uniform(0.4, 1.0)
    return normalize(0.4 * buzz / 2.0 * waver + 0.5 * crackle + 0.1 * shaped_noise(s, 2000, 8000))


def corridor_drone():
    """Corridors: deep hull rumble with slow beating, and faint air movement."""
    s = 10.0
    rumble = shaped_noise(s, 20, 110, tilt=-3.5)
    beat = loop_sine(s, 48.0) + loop_sine(s, 48.3) + 0.4 * loop_sine(s, 96.1)
    air = shaped_noise(s, 800, 5000, tilt=-3.0) * (0.6 + 0.4 * loop_sine(s, 0.2))
    return normalize(0.8 * rumble + 0.25 * beat / 2.4 + 0.12 * air)


# --- Footsteps -----------------------------------------------------------

def metal_footstep(variant):
    """A boot on deck plating: low thump, a short scuff, and a faint metallic ring. Each variant differs slightly."""
    s = 0.4
    t = t_axis(s)
    thump_freq = rng.uniform(75, 105)
    thump = np.sin(2 * np.pi * thump_freq * t) * decay(t, 0.035)
    scuff = shaped_noise(s, 900, 5000, tilt=-2.0) * decay(t, rng.uniform(0.012, 0.02))
    ring = sum(rng.uniform(0.3, 1.0) * np.sin(2 * np.pi * f * t) * decay(t, rng.uniform(0.05, 0.11))
               for f in (rng.uniform(950, 1250), rng.uniform(2100, 2500), rng.uniform(3400, 3900)))
    attack = np.minimum(1, t / 0.002)
    return normalize((0.9 * thump + 0.7 * scuff + 0.12 * ring) * attack)


if __name__ == "__main__":
    write_ogg(vent_hiss(), "Ambient/amb_vent_hiss.ogg")
    write_ogg(server_hum(), "Ambient/amb_server_hum.ogg")
    write_ogg(alarm_klaxon(), "Ambient/amb_alarm_klaxon.ogg")
    write_ogg(beacon_ping(), "Ambient/amb_beacon_ping.ogg")
    write_ogg(electrical_buzz(), "Ambient/amb_electrical_buzz.ogg")
    write_ogg(corridor_drone(), "Ambient/amb_corridor_drone.ogg")
    for v in range(1, 5):
        write_ogg(metal_footstep(v), f"SFX/footstep_metal_{v:02d}.ogg")
