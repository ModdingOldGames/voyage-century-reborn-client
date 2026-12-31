#!/usr/bin/env python3
"""Our own weapon sounds, made in code from noise and short steel resonances: no recording, nothing of 0.70 in them.
cock-pistol.wav: the hammer of a flintlock pistol drawn, a small tick (half cock), the spring under load, then the snap.
cock-musket.wav: the heavier lock of a long gun, the same two stages.
The owner chose both by ear (31 December 2026); tools/ClientChecks knows the finished files by their SHA-256.

  python tools/weapon-sounds/make_sounds.py      writes Assets/OpenVCO/Resources/OpenVCO/Weapons/
"""
import hashlib, os, wave
import numpy as np

R = 48000
MS = R // 1000
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'Weapons'))


def spectrum(a, gain):
    f = np.fft.rfftfreq(2 * len(a), 1 / R)
    return np.fft.irfft(np.fft.rfft(a, 2 * len(a)) * gain(f))[:len(a)]


def steel(seed, lo, hi, decay, noise, hits, ms=70, tilt=0., top=12000, count=11):
    """Steel on steel: contact noise under a millisecond and uneven resonances from lo to hi (Hz) that die within decay (ms).
    hits: (ms, strength) of the parts settling; no body below lo, softer above top."""
    r = np.random.default_rng(seed)
    t = np.arange(ms * MS) / R
    out = np.zeros(ms * MS)
    pitch = np.sort(lo * (hi / lo) ** r.random(count))
    strength = (pitch / lo) ** tilt * (.5 + r.random(count))
    dies = decay * (lo / pitch) ** .5 * (.7 + .6 * r.random(count))
    for at, gain in hits:
        i = int(at * MS)
        u = t[:len(t) - i]
        w = strength * (.6 + .8 * r.random(count))
        x = sum(w[j] * np.cos(2 * np.pi * pitch[j] * u + r.random() * 2 * np.pi) * np.exp(-u * 1000 / dies[j]) for j in range(count)) / np.sqrt(count)
        out[i:] += gain * (x + noise * r.standard_normal(len(u)) * np.exp(-u * 1000 / .35))
    out = spectrum(out, lambda f: 1 / (1 + np.exp(-(np.log2(np.maximum(f, 1) / (lo * .8))) / .25 * 3)))
    return spectrum(out, lambda f: 1 / np.sqrt(1 + (f / top) ** 6))


def spring(seed, ms, lo, hi):
    """The mainspring takes up its load: tiny ticks that come closer together."""
    out, x, step = np.zeros(ms * MS), 0., 17.
    while x < ms - 10:
        a = steel(seed + int(x), lo, hi, 2.5, 1.2, [(0, 1)], 9)
        i = int(x * MS)
        out[i:i + len(a)] += a * (.5 + .5 * x / ms)
        x += step
        step = max(step * .82, 5)
    return out


def lock(half, gap, full, load, tick, creak):
    """Half cock, the spring under load, and gap ms later the louder snap of the full cock."""
    out = np.zeros((gap + 90) * MS)
    for at, gain, a in ((0, tick, half), (gap, 1, full), (14, creak, load)):
        i = at * MS
        a = a / np.abs(a).max() * gain
        out[i:i + len(a)] += a[:len(out) - i]
    return out


def save(name, x, loud):
    """loud: the loudest 20 ms (root mean square), so that all sounds here play at one volume (OtherSide.CockLoudness)."""
    n = 20 * MS
    x = x * loud / max(np.sqrt((x[i:i + n] ** 2).mean()) for i in range(0, len(x) - n, 120))
    path = os.path.join(OUT, name)
    os.makedirs(OUT, exist_ok=True)
    with wave.open(path, 'wb') as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(R)
        f.writeframes(np.round(x * 32767).astype('<i2').tobytes())
    # uncompressed and as loud as made: Unity's usual packing would soften the snap
    with open(path + '.meta', 'w', newline='\n') as f:
        f.write('fileFormatVersion: 2\nguid: %s\nAudioImporter:\n  externalObjects: {}\n  serializedVersion: 8\n  defaultSettings:\n'
                '    serializedVersion: 2\n    loadType: 0\n    sampleRateSetting: 0\n    sampleRateOverride: 44100\n    compressionFormat: 0\n'
                '    quality: 1\n    conversionMode: 0\n    preloadAudioData: 1\n  platformSettingOverrides: {}\n  forceToMono: 0\n  normalize: 0\n'
                '  loadInBackground: 0\n  ambisonic: 0\n  3D: 1\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
                % hashlib.md5(('openvco-weapons/' + name).encode()).hexdigest())
    print(name, '%.3f s' % (len(x) / R), 'peak %.3f' % np.abs(x).max(), hashlib.sha256(open(path, 'rb').read()).hexdigest())


save('cock-pistol.wav', lock(steel(21, 3200, 8000, 14, 1.4, [(0, 1), (1.9, .4)]), 120,
                             steel(22, 2900, 8000, 12, 2.0, [(0, 1.25), (3.1, .3)], tilt=-.4, top=9000),
                             spring(23, 98, 3500, 8500), .3, .13), .1415)
save('cock-musket.wav', lock(steel(31, 2500, 6000, 11, 1.6, [(0, 1), (2.6, .45)], tilt=-.8, top=5500), 115,
                             steel(37, 2200, 5200, 12, 2.4, [(0, 1.5), (2.6, .35), (5.2, .2)], 80, -1.3, 3800),
                             spring(33, 95, 2800, 6500), .3, .11), .1698)
