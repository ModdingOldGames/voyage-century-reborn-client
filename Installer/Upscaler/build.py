"""Builds realesrgan-ncnn-vulkan.exe, the program behind the HD texture maker, with a current ncnn.

The last upstream build (2022-04-24) contains the ncnn of that week and fails on newer cards: on an RTX 5090 it hangs or
stops with "vkCreateDevice failed -3". Same program and model here, newer ncnn. ncnn-2026.patch: shaders compiled by ncnn at
run time (no Vulkan SDK), no WebP, any failure ends the program with an error, "-g -1" uses the processor (for comparing).

    python Installer/Upscaler/build.py <cache folder>

Needs Git and Visual Studio 2019 or newer (the free Build Tools do) with C++, a Windows SDK and CMake. Downloads 25 MB once.
Windows only so far. Linux: gcc and CMake. macOS: Xcode, CMake and MoltenVK. See docs/releasing.md.
"""
from pathlib import Path
import hashlib, json, os, shutil, subprocess as sp, sys, urllib.request, zipfile

HERE = Path(__file__).resolve().parent
NCNN = '20261020' # BSD-3-Clause; the archive includes glslang
NCNN_SHA256 = '699d9acc67489eee0993a551ca1ebc247bbf0f4e33babe1dec810e6a9a52b988'
SOURCE = 'https://github.com/xinntao/Real-ESRGAN-ncnn-vulkan.git' # MIT
TAG, COMMIT = 'v0.2.0', '37026f49824c5cf84062e7c6a5dd71445dcf610f'
EXE = 'realesrgan-ncnn-vulkan.exe'

def text(file): return file.read_bytes().replace(b'\r\n',b'\n')

def visual_studio():
    where = Path(os.environ['ProgramFiles(x86)'])/'Microsoft Visual Studio/Installer/vswhere.exe'
    found = json.loads(sp.check_output([where,'-latest','-products','*','-requires',
        'Microsoft.VisualStudio.Component.VC.Tools.x86.x64','-format','json'])) if where.exists() else []
    if not found: raise SystemExit('Visual Studio (Build Tools) 2019 or newer with C++ is missing')
    root, major = Path(found[0]['installationPath']), found[0]['installationVersion'].split('.')[0]
    cmake = root/'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe'
    if not cmake.exists(): cmake = shutil.which('cmake')
    if not cmake: raise SystemExit('CMake is missing')
    names = {'16':'Visual Studio 16 2019','17':'Visual Studio 17 2022','18':'Visual Studio 18 2026'}
    return cmake, names[major]

def build(cache):
    """Returns the folder with the program and its licences; builds it if this version isn't in the cache yet."""
    cache = Path(cache).resolve()
    recipe = [text(HERE/name) for name in ('CMakeLists.txt','ncnn-2026.patch')]+[(NCNN_SHA256+COMMIT).encode()]
    done = cache/('upscaler-'+hashlib.sha256(b'\0'.join(recipe)).hexdigest()[:12])
    if (done/EXE).exists(): return done
    work = cache/'upscaler-work'
    if work.exists(): raise SystemExit('Delete the unfinished build first: '+str(work))
    work.mkdir(parents=True)

    archive = cache/f'ncnn-{NCNN}-full-source.zip'
    if not archive.exists():
        url = f'https://github.com/Tencent/ncnn/releases/download/{NCNN}/{archive.name}'
        with urllib.request.urlopen(url,timeout=120) as response: archive.write_bytes(response.read())
    if hashlib.sha256(archive.read_bytes()).hexdigest()!=NCNN_SHA256: raise SystemExit('Unexpected file: '+str(archive))
    with zipfile.ZipFile(archive) as z:
        z.extractall(work/'ncnn',[n for n in z.namelist() if n.startswith(('src/','glslang/','cmake/','CMakeLists.txt','LICENSE.txt'))])

    git = ['git','-c','core.autocrlf=false','-c','safe.directory=*','-c','advice.detachedHead=false']
    source = work/'source'
    sp.run(git+['clone','-q','--depth','1','--branch',TAG,SOURCE,source],check=True)
    if sp.check_output(git+['rev-parse','HEAD'],cwd=source).decode().strip()!=COMMIT: raise SystemExit('Unexpected upstream commit')
    (work/'patch').write_bytes(text(HERE/'ncnn-2026.patch'))
    sp.run(git+['apply','--directory=src',work/'patch'],cwd=source,check=True)

    cmake, generator = visual_studio()
    sp.run([cmake,'-S',HERE,'-B',work/'build','-G',generator,'-A','x64','-DNCNN_DIR='+(work/'ncnn').as_posix(),
            '-DSOURCE_DIR='+(source/'src').as_posix()],check=True)
    sp.run([cmake,'--build',work/'build','--config','Release','--target','realesrgan-ncnn-vulkan','--','-m','-v:q','-nologo'],check=True)
    part = work/'done'
    part.mkdir()
    shutil.copy2(work/'build/Release'/EXE,part/EXE)
    shutil.copy2(source/'LICENSE',part/'LICENSE-realesrgan-ncnn-vulkan.txt')
    shutil.copy2(work/'ncnn/LICENSE.txt',part/'LICENSE-ncnn.txt')
    shutil.copy2(work/'ncnn/glslang/LICENSE.txt',part/'LICENSE-glslang.txt')
    part.rename(done)
    return done

if __name__=='__main__':
    result = build(sys.argv[1])
    print(result/EXE, hashlib.sha256((result/EXE).read_bytes()).hexdigest())
