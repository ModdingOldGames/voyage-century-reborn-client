"""The list of our own item models a release may contain (Installer/item-models.sha256): SHA-256 and path of every .glb
under Assets/StreamingAssets/ItemModels, and of the houses under Assets/StreamingAssets/Rooms (names "Rooms/...").
release.py ships a .glb only when it is on this list with the same content, so a character pack or a model of the original game still stops the packaging.

  python Installer/item_models.py --write    after a delivery: checks the folder with tools/ItemModelCheck, writes the list
  python Installer/item_models.py            compares the folder with the list

Read the change of the list in git before committing it: every new line is a model that goes public."""
import hashlib, json, shutil, struct, subprocess as sp, sys, tempfile
from pathlib import Path

client = Path(__file__).resolve().parents[1]
models = client/'Assets/StreamingAssets/ItemModels'
listing = client/'Installer/item-models.sha256'
ROOMS = 'Rooms' # beside ItemModels: whole houses of our own, one folder with a LICENSE.txt each; their pictures lie once in Rooms/pictures

def found(root):
    """name -> SHA-256 of every .glb below the item model folder root and the Rooms folder beside it"""
    root = Path(root)
    return {prefix+f.relative_to(folder).as_posix(): hashlib.sha256(f.read_bytes()).hexdigest()
            for folder, prefix in ((root,''),(root.parent/ROOMS,ROOMS+'/'))
            for f in sorted(folder.rglob('*')) if f.is_file() and f.suffix.lower()=='.glb'}

def listed():
    rows = (line.split('  ',1) for line in listing.read_text(encoding='utf-8').splitlines() if line and line[0]!='#')
    return {name: digest for digest, name in rows}

def meaning(file):
    """SHA-256 of a .glb that is the same when only the spelling of its numbers differs: Unity's Mono and .NET write the 17th
    digit differently. The geometry counts byte for byte, a number as the 32-bit value the game reads"""
    data = Path(file).read_bytes()
    size = struct.unpack_from('<I',data,12)[0]
    def plain(v):
        if isinstance(v,dict): return {k: plain(x) for k,x in v.items()}
        if isinstance(v,list): return [plain(x) for x in v]
        if isinstance(v,float): return int(v) if v.is_integer() else struct.pack('<f',v).hex()
        return v
    text = json.dumps(plain(json.loads(data[20:20+size])),sort_keys=True)
    return hashlib.sha256(text.encode()+b'\0'+data[20+size:]).hexdigest()

def slimmed():
    """name -> meaning() of our reviewed models as a finished build carries them: without the pictures that lie in the .textures
    files (TexturePack.Slim, which the player build runs). Made here again from the checked source folder, never read from a build"""
    if bad := problems(models): raise SystemExit('Item models (source):\n'+'\n'.join(bad))
    with tempfile.TemporaryDirectory() as tmp:
        copy = Path(tmp)/'ItemModels'
        shutil.copytree(models,copy,ignore=shutil.ignore_patterns('*.meta'))
        sp.run(['dotnet','run','--project',client/'tools/ItemModelCheck','-c','Release','--','slim',str(copy)],check=True)
        return {f.relative_to(copy).as_posix(): meaning(f) for f in copy.rglob('*.glb')}

def problems(root, slim=None):
    """what differs between the .glb files below root and the list; empty when they are the same. slim: the result of slimmed(),
    whose files a build may hold in place of the listed ones"""
    have, want, slim = found(root), listed(), slim or {}
    def ours(n): return have[n]==want[n] or n in slim and meaning(Path(root)/n)==slim[n]
    rooms = Path(root).parent/ROOMS
    return ([f'{ROOMS}/{r.name}: no LICENSE.txt' for r in sorted(rooms.glob('*')) if r.is_dir() and r.name!='pictures' and not (r/'LICENSE.txt').is_file()] +
            [f'{n}: not on Installer/item-models.sha256' for n in have if n not in want] +
            [f'{n}: differs from Installer/item-models.sha256' for n in have if n in want and not ours(n)] +
            [f'{n}: on Installer/item-models.sha256, but missing' for n in want if n not in have])

def check_folder(root):
    """the full check of the item model folder (licence, provenance, no preview, no test model, no 0.70 export)"""
    sp.run(['dotnet','run','--project',client/'tools/ItemModelCheck','-c','Release','--','packaged',str(root)],check=True)

if __name__ == '__main__':
    if '--write' in sys.argv:
        check_folder(models)
        text = '# Our own item models, the only .glb files a release may contain. Written by Installer/item_models.py --write\n'
        listing.write_text(text+''.join(f'{d}  {n}\n' for n,d in found(models).items()),encoding='utf-8',newline='\n')
        print(len(found(models)),'models listed')
    else:
        bad = problems(models)
        print('\n'.join(bad) or 'the folder matches the list')
        sys.exit(bool(bad))
