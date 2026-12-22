"""innoextract 1.9 (zlib licence, https://constexpr.org/innoextract/) for the standalone launcher, fetched at release
build time only and pinned by SHA-256. The launcher embeds it to unpack the original Voyage Century Online 0.70 setup
(an Inno Setup 5.1.7 installer) without running that setup."""
from pathlib import Path
import hashlib
import urllib.request
import zipfile

NAME = 'innoextract-1.9-windows.zip'
HASH = '6989342c9b026a00a72a38f23b62a8e6a22cc5de69805cf47d68ac2fec993065'
URL = 'https://github.com/dscharrer/innoextract/releases/download/1.9/' + NAME
LICENSES = ['license/innoextract.LICENSE.txt', 'license/Boost.LICENSE_1_0.txt', 'license/liblzma.COPYING.txt',
            'license/libstdc++.COPYING.RUNTIME.txt']

def fetch(cache):
    """innoextract.exe and its licence texts in <cache>/innoextract; returns the exe path."""
    path = Path(cache) / NAME
    path.parent.mkdir(parents=True, exist_ok=True)
    if not path.exists():
        with urllib.request.urlopen(URL, timeout=120) as response:
            data = response.read()
        if hashlib.sha256(data).hexdigest() != HASH: raise ValueError('Unexpected innoextract archive')
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest() != HASH: raise ValueError('Clear corrupt build cache: ' + NAME)
    dest = Path(cache) / 'innoextract'
    with zipfile.ZipFile(path) as archive:
        for member in ['innoextract.exe'] + LICENSES:
            file = dest / Path(member).name
            file.parent.mkdir(parents=True, exist_ok=True)
            file.write_bytes(archive.read(member))
    return dest / 'innoextract.exe'
