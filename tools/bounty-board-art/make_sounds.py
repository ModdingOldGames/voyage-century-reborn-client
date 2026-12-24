#!/usr/bin/env python3
"""The notice board's three small sounds, synthesised from noise (own work, no recording): paper.wav a sheet handled,
tear.wav a sheet torn off, stamp.wav a stamp brought down. Writes beside the pictures of make_art.py."""
import os, wave, hashlib
import numpy as np
from scipy.signal import butter, sosfilt

R = 44100
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'OpenVCO', 'Resources', 'OpenVCO', 'BountyBoard'))
rng = np.random.default_rng(7)

def band(x, lo, hi): return sosfilt(butter(2, [lo, hi], 'bandpass', fs=R, output='sos'), x)

def crackle(seconds, density, lo, hi):
    """Many short clicks of random strength: what crumpling fibres do."""
    n = int(seconds * R)
    x = np.zeros(n)
    at = rng.random(int(density * seconds)) * n
    x[at.astype(int) % n] = rng.standard_normal(len(at)) * rng.random(len(at)) ** 2 * 6
    return band(x, lo, hi) + .05 * band(rng.standard_normal(n), lo, hi)

def shape(x, attack, power):
    t = np.linspace(0, 1, len(x))
    return x * np.clip(t / attack, 0, 1) * (1 - t) ** power

def save(name, x, peak):
    x = x / np.abs(x).max() * peak
    path = os.path.join(OUT, name)
    with wave.open(path, 'wb') as f:
        f.setnchannels(1); f.setsampwidth(2); f.setframerate(R)
        f.writeframes((x * 32767).astype('<i2').tobytes())
    with open(path + '.meta', 'w', newline='\n') as f:
        f.write('fileFormatVersion: 2\nguid: %s\nAudioImporter:\n  serializedVersion: 8\n  forceToMono: 1\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
                % hashlib.md5(('openvco-bounty-board/' + name).encode()).hexdigest())

save('paper.wav', shape(crackle(.32, 5200, 1400, 9000), .12, 1.6), .42)
tear = crackle(.55, 15000, 900, 8000) * (.6 + .4 * np.abs(np.sin(np.linspace(0, 40, int(.55 * R)))))
save('tear.wav', shape(tear, .06, .9), .5)
n = int(.22 * R); t = np.arange(n) / R
save('stamp.wav', np.sin(2 * np.pi * (95 * t - 90 * t * t)) * np.exp(-t * 34) + .35 * band(rng.standard_normal(n), 300, 2600) * np.exp(-t * 70), .6)
