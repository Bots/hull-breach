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


# --- Weapons and items ---------------------------------------------------
# Written to Assets/Resources/Sfx so the item code can load them by name.

def gunshot(heavy):
    """A shot inside a steel hull: a hard crack, a low body thump, then the room ringing it back."""
    s = 1.6 if heavy else 1.1
    t = t_axis(s)
    crack = shaped_noise(s, 1200, 12000, tilt=-1.0) * decay(t, 0.006 if heavy else 0.004)
    body = shaped_noise(s, 60, 900, tilt=-4.0) * decay(t, 0.06 if heavy else 0.04)
    thump = np.sin(2 * np.pi * (55 if heavy else 85) * t * (1 - 0.3 * t)) * decay(t, 0.08 if heavy else 0.05)
    tail = shaped_noise(s, 150, 3000, tilt=-3.5) * decay(t, 0.45 if heavy else 0.3) * 0.25
    ring = sum(np.sin(2 * np.pi * f * t) * decay(t, 0.35) for f in (410, 1130, 2270)) * 0.02
    attack = np.minimum(1, t / 0.0005)
    return normalize((1.0 * crack + 0.9 * body + 0.8 * thump + tail + ring) * attack, -1.0)


def dry_click():
    """Hammer falling on an empty chamber."""
    s = 0.25
    t = t_axis(s)
    tick = shaped_noise(s, 2500, 9000, tilt=-1.0) * decay(t, 0.0025)
    tock = shaped_noise(s, 600, 3000, tilt=-2.0) * decay(np.maximum(t - 0.03, 0), 0.004) * (t > 0.03)
    return normalize(tick + 0.7 * tock, -6.0)


def reload_sound(heavy):
    """Magazine out, magazine in, slide or bolt racked."""
    s = 1.6 if heavy else 1.2
    t = t_axis(s)
    out = np.zeros_like(t)
    hits = [(0.05, 0.6), (0.55, 1.0), (0.95 if not heavy else 1.15, 0.9), (1.05 if not heavy else 1.3, 0.7)]
    for at, amp in hits:
        tt = np.maximum(t - at, 0)
        gate = t >= at
        out += amp * gate * (shaped_noise(s, 1500, 8000, tilt=-1.5) * decay(tt, 0.006)
                             + 0.4 * np.sin(2 * np.pi * rng.uniform(700, 1400) * tt) * decay(tt, 0.02))
    return normalize(out, -4.0)


def swing():
    """Air moving past a heavy tool."""
    s = 0.45
    t = t_axis(s)
    env = np.sin(np.pi * np.clip(t / 0.32, 0, 1)) ** 2
    return normalize(shaped_noise(s, 300, 2500, tilt=-2.5) * env, -9.0)


def clang(variant):
    """Steel tool on steel plating."""
    s = 1.0
    t = t_axis(s)
    hit = shaped_noise(s, 800, 9000, tilt=-1.5) * decay(t, 0.008)
    modes = [rng.uniform(380, 520), rng.uniform(900, 1300), rng.uniform(1900, 2600), rng.uniform(3300, 4200)]
    ring = sum(rng.uniform(0.4, 1.0) * np.sin(2 * np.pi * f * t) * decay(t, rng.uniform(0.08, 0.3)) for f in modes)
    thud = np.sin(2 * np.pi * 120 * t) * decay(t, 0.03)
    return normalize(hit + 0.35 * ring + 0.5 * thud, -2.0)


def bullet_impact(variant):
    """A round hitting the hull: short crack and a ping."""
    s = 0.5
    t = t_axis(s)
    crack = shaped_noise(s, 1500, 10000, tilt=-1.0) * decay(t, 0.004)
    ping = np.sin(2 * np.pi * rng.uniform(1800, 3200) * t) * decay(t, 0.06) * 0.3
    return normalize(crack + ping, -5.0)


def torch_loop():
    """Propane torch roar, loopable."""
    s = 2.0
    roar = shaped_noise(s, 80, 4000, tilt=-2.0) * (0.85 + 0.15 * loop_sine(s, 9.0))
    hiss = shaped_noise(s, 3000, 9000, tilt=-1.0) * 0.25
    return normalize(roar + hiss, -6.0)


def explosion():
    """A charge going off in a corridor."""
    s = 3.5
    t = t_axis(s)
    blast = shaped_noise(s, 20, 6000, tilt=-3.0) * decay(t, 0.25)
    sub = np.sin(2 * np.pi * 38 * t * (1 - 0.15 * t)) * decay(t, 0.4)
    debris = shaped_noise(s, 1500, 7000, tilt=-1.5) * decay(np.maximum(t - 0.25, 0), 0.6) * (t > 0.25) * 0.15
    attack = np.minimum(1, t / 0.002)
    return normalize((blast + 0.9 * sub + debris) * attack, -0.5)


def small_click(freq):
    """A switch: flashlight, pin, pickup latch."""
    s = 0.2
    t = t_axis(s)
    return normalize(shaped_noise(s, 1500, 7000, tilt=-1.0) * decay(t, 0.003) + 0.5 * np.sin(2 * np.pi * freq * t) * decay(t, 0.015), -8.0)


def pickup():
    """Gear going into a pouch: rustle and a buckle."""
    s = 0.5
    t = t_axis(s)
    rustle = shaped_noise(s, 600, 6000, tilt=-2.0) * np.sin(np.pi * np.clip(t / 0.3, 0, 1)) ** 2
    buckle = np.sin(2 * np.pi * 1600 * t) * decay(np.maximum(t - 0.28, 0), 0.03) * (t > 0.28)
    return normalize(0.6 * rustle + 0.5 * buckle, -7.0)


def weapons():
    write_ogg(gunshot(False), "../Resources/Sfx/pistol_shot.ogg")
    write_ogg(gunshot(True), "../Resources/Sfx/rifle_shot.ogg")
    write_ogg(dry_click(), "../Resources/Sfx/dry_fire.ogg")
    write_ogg(reload_sound(False), "../Resources/Sfx/reload_pistol.ogg")
    write_ogg(reload_sound(True), "../Resources/Sfx/reload_rifle.ogg")
    write_ogg(swing(), "../Resources/Sfx/swing.ogg")
    for v in range(1, 4):
        write_ogg(clang(v), f"../Resources/Sfx/clang_{v:02d}.ogg")
        write_ogg(bullet_impact(v), f"../Resources/Sfx/impact_{v:02d}.ogg")
    write_ogg(torch_loop(), "../Resources/Sfx/torch_loop.ogg")
    write_ogg(explosion(), "../Resources/Sfx/explosion.ogg")
    write_ogg(small_click(2200), "../Resources/Sfx/flashlight_click.ogg")
    write_ogg(small_click(3100), "../Resources/Sfx/pin_pull.ogg")
    write_ogg(pickup(), "../Resources/Sfx/pickup.ogg")


# --- Repo drone and player damage --------------------------------------------
# Botsone's asset recovery drones: ducted rotors, a servo eye, a stun prod.

def drone_hum():
    """Four ducted fans, slightly out of tune with each other, loopable (1 s)."""
    s = 1.0
    sig = np.zeros(int(s * RATE))
    for f in (118, 123, 131, 137):
        blade = loop_sine(s, f) + 0.5 * loop_sine(s, f * 2) + 0.25 * loop_sine(s, f * 3)
        sig += blade * (0.8 + 0.2 * loop_sine(s, 6 + f % 5))
    air = shaped_noise(s, 200, 5000, tilt=-2.5) * (0.75 + 0.25 * loop_sine(s, 23))
    whine = loop_sine(s, 1870) * 0.04 + loop_sine(s, 2960) * 0.02
    return normalize(0.12 * sig + 0.9 * air + whine, -8.0)


def chirp(f0, f1, seconds, at, t):
    tt = np.maximum(t - at, 0)
    env = np.sin(np.pi * np.clip(tt / seconds, 0, 1)) ** 0.6 * (t >= at)
    phase = 2 * np.pi * (f0 * tt + (f1 - f0) * tt ** 2 / (2 * seconds))
    sq = np.sign(np.sin(phase)) * 0.35 + np.sin(phase)
    return sq * env


def drone_alert():
    """It saw you: two hard rising chirps and a servo snap."""
    s = 0.7
    t = t_axis(s)
    sig = chirp(900, 1500, 0.09, 0.0, t) + chirp(1200, 2100, 0.14, 0.13, t)
    servo = shaped_noise(s, 2000, 8000, tilt=-1.0) * decay(t, 0.01)
    return normalize(sig + 0.4 * servo, -3.0)


def drone_lost():
    """Gave up on you: a slow falling two-tone."""
    s = 0.8
    t = t_axis(s)
    return normalize(chirp(1400, 900, 0.18, 0.0, t) + 0.8 * chirp(1000, 600, 0.3, 0.24, t), -7.0)


def drone_scan():
    """Patrol sweep: three quiet beeps."""
    s = 0.6
    t = t_axis(s)
    sig = sum(np.sin(2 * np.pi * 2400 * t) * ((t > at) & (t < at + 0.05)) * decay(np.maximum(t - at, 0), 0.03) for at in (0.0, 0.15, 0.3))
    return normalize(sig, -14.0)


def drone_charge():
    """Stun prod winding up: a rising whine with a crackle building under it (0.6 s)."""
    s = 0.7
    t = t_axis(s)
    f = 300 + 2600 * (t / 0.6) ** 1.6
    whine = np.sin(2 * np.pi * np.cumsum(f) / RATE) * np.clip(t / 0.6, 0, 1)
    crackle = shaped_noise(s, 2000, 9000, tilt=-1.0) * (rng.random(len(t)) < 0.02 + 0.2 * np.clip(t / 0.6, 0, 1))
    return normalize(whine + 0.5 * crackle, -4.0)


def drone_zap():
    """The discharge: a fat electric snap and a buzzing arc."""
    s = 0.6
    t = t_axis(s)
    snap = shaped_noise(s, 500, 12000, tilt=-1.0) * decay(t, 0.012)
    buzz = np.sign(np.sin(2 * np.pi * 120 * t)) * shaped_noise(s, 1000, 6000, tilt=-1.5) * decay(t, 0.12)
    thump = np.sin(2 * np.pi * 70 * t) * decay(t, 0.05)
    return normalize(snap + 0.7 * buzz + 0.6 * thump, -1.0)


def drone_hit(variant):
    """A round punching into the drone's shell: a thin tinny clank and a short electrical fizz."""
    s = 0.5
    t = t_axis(s)
    clank = shaped_noise(s, 1500, 10000, tilt=-1.0) * decay(t, 0.006)
    ring = sum(np.sin(2 * np.pi * rng.uniform(1100, 3800) * t) * decay(t, 0.05) for _ in range(3)) * 0.3
    fizz = shaped_noise(s, 3000, 10000, tilt=0.0) * (rng.random(len(t)) < 0.15) * decay(np.maximum(t - 0.02, 0), 0.08)
    return normalize(clank + ring + 0.5 * fizz, -3.0)


def drone_die():
    """Rotors spinning down, a power-down whine and a last crackle."""
    s = 2.2
    t = t_axis(s)
    f = 2200 * np.exp(-t / 0.5) + 60
    whine = np.sin(2 * np.pi * np.cumsum(f) / RATE) * decay(t, 0.8)
    rotor = np.sin(2 * np.pi * np.cumsum(130 * np.exp(-t / 0.7) + 5) / RATE) * decay(t, 1.0)
    pop = shaped_noise(s, 200, 9000, tilt=-1.5) * decay(t, 0.05)
    crackle = shaped_noise(s, 2000, 9000, tilt=-1.0) * (rng.random(len(t)) < 0.03) * decay(t, 0.7)
    return normalize(0.6 * whine + 0.6 * rotor + pop + 0.6 * crackle, -1.0)


def player_hurt():
    """Taking a hit through the suit: a muffled body thud and a breath knocked out."""
    s = 0.6
    t = t_axis(s)
    thud = np.sin(2 * np.pi * 75 * t * (1 - 0.4 * t)) * decay(t, 0.06)
    cloth = shaped_noise(s, 200, 2500, tilt=-3.0) * decay(t, 0.05)
    breath = shaped_noise(s, 400, 3000, tilt=-2.0) * np.sin(np.pi * np.clip((t - 0.08) / 0.3, 0, 1)) ** 2 * (t > 0.08) * 0.35
    return normalize(thud + 0.6 * cloth + breath, -3.0)


def player_down():
    """Going down: a heavy body on deck plating and a low tone that hangs."""
    s = 2.5
    t = t_axis(s)
    fall = shaped_noise(s, 80, 3000, tilt=-3.0) * decay(np.maximum(t - 0.1, 0), 0.08) * (t > 0.1)
    plate = sum(np.sin(2 * np.pi * f * t) * decay(t, 0.4) for f in (180, 410)) * 0.15
    tone = (np.sin(2 * np.pi * 55 * t) + 0.5 * np.sin(2 * np.pi * 82.5 * t)) * np.clip(t / 0.4, 0, 1) * decay(t, 1.2) * 0.5
    return normalize(fall + plate + tone, -3.0)


def revive():
    """Back up: a suit stim injector hiss and a rising pair of beeps."""
    s = 0.9
    t = t_axis(s)
    hiss = shaped_noise(s, 2500, 9000, tilt=-1.0) * np.sin(np.pi * np.clip(t / 0.35, 0, 1)) ** 2
    beeps = (np.sin(2 * np.pi * 880 * t) * ((t > 0.4) & (t < 0.5)) + np.sin(2 * np.pi * 1320 * t) * ((t > 0.55) & (t < 0.75))) * 0.5
    return normalize(0.6 * hiss + beeps, -6.0)


def heartbeat():
    """Low-health heartbeat, loopable (1 s, 60 bpm)."""
    s = 1.0
    t = t_axis(s)
    beat = lambda at, a: a * np.sin(2 * np.pi * 50 * np.maximum(t - at, 0)) * decay(np.maximum(t - at, 0), 0.05) * (t >= at)
    return normalize(beat(0.0, 1.0) + beat(0.22, 0.7), -6.0)


def threat():
    write_ogg(drone_hum(), "../Resources/Sfx/drone_hum.ogg")
    write_ogg(drone_alert(), "../Resources/Sfx/drone_alert.ogg")
    write_ogg(drone_lost(), "../Resources/Sfx/drone_lost.ogg")
    write_ogg(drone_scan(), "../Resources/Sfx/drone_scan.ogg")
    write_ogg(drone_charge(), "../Resources/Sfx/drone_charge.ogg")
    write_ogg(drone_zap(), "../Resources/Sfx/drone_zap.ogg")
    for v in range(1, 4):
        write_ogg(drone_hit(v), f"../Resources/Sfx/drone_hit_{v:02d}.ogg")
    write_ogg(drone_die(), "../Resources/Sfx/drone_die.ogg")
    write_ogg(player_hurt(), "../Resources/Sfx/player_hurt.ogg")
    write_ogg(player_down(), "../Resources/Sfx/player_down.ogg")
    write_ogg(revive(), "../Resources/Sfx/revive.ogg")
    write_ogg(heartbeat(), "../Resources/Sfx/heartbeat.ogg")


# --- Skill tree (Phase 6) -------------------------------------------------
# Tonal only (no shared rng), so these come out identical however they're run.

def skill_ghost_call():
    """One-shot: a radio squelch snapping open, then a clean carrier tone. Everyone hears it."""
    s = 0.7
    t = t_axis(s)
    srng = np.random.default_rng(6401)
    burst = srng.uniform(-1, 1, len(t)) * decay(t, 0.03)
    burst = np.convolve(burst, np.ones(6) / 6, mode="same")  # take the fizz off the top
    chirp_f = 900 + 1400 * np.minimum(t / 0.08, 1)
    chirp = np.sin(2 * np.pi * np.cumsum(chirp_f) / RATE) * (t < 0.12) * np.minimum(1, t / 0.005)
    carrier = (0.6 * np.sin(2 * np.pi * 1760 * t) + 0.25 * np.sin(2 * np.pi * 2640 * t)) * (t >= 0.12) * decay(np.maximum(t - 0.12, 0), 0.25)
    return normalize(0.5 * burst + 0.6 * chirp + 0.7 * carrier, -4.0)


def skill_scan_ping():
    """One-shot: a sonar ping with a long metallic tail, like it went out through the hull."""
    s = 2.2
    t = t_axis(s)
    ping = sum(a * np.sin(2 * np.pi * f * t) * decay(t, d)
               for f, a, d in ((1318, 1.0, 0.5), (1975, 0.35, 0.3), (2637, 0.2, 0.15), (659, 0.3, 0.7)))
    echo_t = np.maximum(t - 0.45, 0)
    echo = 0.35 * np.sin(2 * np.pi * 1318 * echo_t) * decay(echo_t, 0.4) * (t >= 0.45)
    return normalize((ping + echo) * np.minimum(1, t / 0.003), -4.0)


def skill_wall_sight():
    """One-shot: a rising electronic sweep, the visor spinning up."""
    s = 0.9
    t = t_axis(s)
    f = 220 * 2 ** (3 * t / s)
    sweep = np.sin(2 * np.pi * np.cumsum(f) / RATE)
    sweep += 0.4 * np.sin(2 * np.pi * np.cumsum(f * 1.5) / RATE)
    env = np.minimum(1, t / 0.05) * np.clip((s - t) / 0.25, 0, 1)
    shimmer = 1 + 0.3 * np.sin(2 * np.pi * 24 * t)
    return normalize(sweep * env * shimmer, -6.0)


def skill_unlock():
    """One-shot UI: two quick rising notes and a soft click."""
    s = 0.6
    t = t_axis(s)
    out = np.zeros_like(t)
    for start, f in ((0.0, 880), (0.09, 1318)):
        tt = np.maximum(t - start, 0)
        out += (t >= start) * (np.sin(2 * np.pi * f * tt) + 0.3 * np.sin(2 * np.pi * 2 * f * tt)) * decay(tt, 0.16) * np.minimum(1, tt / 0.003)
    click = np.sin(2 * np.pi * 3000 * t) * decay(t, 0.004)
    return normalize(out + 0.3 * click, -6.0)


def write_skills():
    write_ogg(skill_ghost_call(), "SFX/skill_ghost_call.ogg")
    write_ogg(skill_scan_ping(), "SFX/skill_scan_ping.ogg")
    write_ogg(skill_wall_sight(), "SFX/skill_wall_sight.ogg")
    write_ogg(skill_unlock(), "../Resources/SkillTree/skill_unlock.ogg")



if __name__ == "__main__":
    import sys
    if "--weapons" in sys.argv:
        weapons()
        sys.exit(0)
    if "--threat" in sys.argv:
        threat()
        sys.exit(0)
    if "--skills" in sys.argv:
        write_skills()
        sys.exit(0)
    write_ogg(vent_hiss(), "Ambient/amb_vent_hiss.ogg")
    write_ogg(server_hum(), "Ambient/amb_server_hum.ogg")
    write_ogg(alarm_klaxon(), "Ambient/amb_alarm_klaxon.ogg")
    write_ogg(beacon_ping(), "Ambient/amb_beacon_ping.ogg")
    write_ogg(electrical_buzz(), "Ambient/amb_electrical_buzz.ogg")
    write_ogg(corridor_drone(), "Ambient/amb_corridor_drone.ogg")
    for v in range(1, 5):
        write_ogg(metal_footstep(v), f"SFX/footstep_metal_{v:02d}.ogg")
    weapons()  # after the older sounds, so the shared seed leaves them unchanged
    threat()
    write_skills()
