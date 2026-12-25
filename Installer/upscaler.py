"""Fetch only at release build time. Players never need a model download."""
from pathlib import Path
import hashlib
import shutil
import sys
import urllib.request
import zipfile

HASHES = {
    'windows': 'abc02804e17982a3be33675e4d471e91ea374e65b70167abc09e31acb412802d',
    'ubuntu': 'e5aa6eb131234b87c0c51f82b89390f5e3e642b7b70f2b9bbe95b6a285a40c96',
    'macos': 'e0ad05580abfeb25f8d8fb55aaf7bedf552c375b5b4d9bd3c8d59764d2cc333a',
}

def bundle(rid, cache, dest):
    platform = {'win':'windows','linux':'ubuntu','osx':'macos'}[rid.split('-')[0]]
    name = f'realesrgan-ncnn-vulkan-20220424-{platform}.zip'
    path = Path(cache)/name
    path.parent.mkdir(parents=True,exist_ok=True)
    if not path.exists():
        url = 'https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/'+name
        with urllib.request.urlopen(url,timeout=120) as response:
            data=response.read()
        if hashlib.sha256(data).hexdigest()!=HASHES[platform]:
            raise ValueError('Unexpected Real-ESRGAN archive')
        path.write_bytes(data)
    if hashlib.sha256(path.read_bytes()).hexdigest()!=HASHES[platform]:
        raise ValueError('Clear corrupt build cache: '+name)
    filenames = ['models/realesrgan-x4plus.bin','models/realesrgan-x4plus.param']
    if platform=='windows':
        # Our own build with a current ncnn: the program in the archive fails on newer cards (Upscaler/build.py).
        sys.path.insert(0,str(Path(__file__).resolve().parent/'Upscaler'))
        import build
        shutil.copytree(build.build(cache),dest,dirs_exist_ok=True)
    else: filenames += ['realesrgan-ncnn-vulkan']
    with zipfile.ZipFile(path) as archive:
        for member in filenames:
            file = Path(dest)/member
            file.parent.mkdir(parents=True,exist_ok=True)
            file.write_bytes(archive.read(member))
