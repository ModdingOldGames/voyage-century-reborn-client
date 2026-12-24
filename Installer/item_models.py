"""The list of our own item models a release may contain (Installer/item-models.sha256): SHA-256 and path of every .glb
under Assets/StreamingAssets/ItemModels. release.py ships a .glb only when it is on this list with the same content, so a
character pack or a model of the original game still stops the packaging.

  python Installer/item_models.py --write    after a delivery: checks the folder with tools/ItemModelCheck, writes the list
  python Installer/item_models.py            compares the folder with the list

Read the change of the list in git before committing it: every new line is a model that goes public."""
import hashlib, subprocess as sp, sys
from pathlib import Path

client = Path(__file__).resolve().parents[1]
models = client/'Assets/StreamingAssets/ItemModels'
listing = client/'Installer/item-models.sha256'

def found(root):
    """relative path -> SHA-256 of every .glb below root"""
    return {f.relative_to(root).as_posix(): hashlib.sha256(f.read_bytes()).hexdigest()
            for f in sorted(Path(root).rglob('*')) if f.is_file() and f.suffix.lower()=='.glb'}

def listed():
    rows = (line.split('  ',1) for line in listing.read_text(encoding='utf-8').splitlines() if line and line[0]!='#')
    return {name: digest for digest, name in rows}

def problems(root):
    """what differs between the .glb files below root and the list; empty when they are the same"""
    have, want = found(root), listed()
    return ([f'{n}: not on Installer/item-models.sha256' for n in have if n not in want] +
            [f'{n}: differs from Installer/item-models.sha256' for n in have if n in want and want[n]!=have[n]] +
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
