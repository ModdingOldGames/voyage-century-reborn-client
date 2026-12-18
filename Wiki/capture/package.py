"""Turn an item capture (OpenVCO.Game.ItemCapture: capture.tsv, bag/*.png, wear/*.png, model/*.png, icon/*.png) into the
handbook's pictures.

Writes <site>/items/b/<id>.webp (the bag cell crop, lossless), items/w/<id>.webp (worn, full size), items/m/<id>.webp
(ships and creatures, full size), items/t/<id>.webp (thumbnails of both) and items/i/<id>.webp (skill and stunt icons
as the Skill Tutor and route windows draw them, lossless) and items/s/<id>.webp (those windows whole, for comparison
with the skill trees), plus <site>/images.js, which maps item, ship, creature and
skill keys to them for items.js and skills.js. Pictures are in-game captures of the
release client; the original icon, texture and model files themselves are never copied. Prints the sizes and fails when
the pictures exceed the size budget.

    python package.py <capture dir> <site dir> [--budget-mb 150]
"""
import argparse
import csv
import json
import sys
from pathlib import Path

from PIL import Image

p = argparse.ArgumentParser()
p.add_argument('capture', type=Path)
p.add_argument('site', type=Path)
p.add_argument('--budget-mb', type=float, default=150, help='fail when all item pictures together are larger')
p.add_argument('--thumb', type=int, default=120, help='thumbnail width of the worn, ship and creature pictures (px)')
args = p.parse_args()

table = args.capture / 'capture.tsv'
if not table.exists() or not (args.capture / 'done.txt').exists():
    sys.exit(f'No finished capture in {args.capture} (capture.tsv and done.txt)')
rows = list(csv.DictReader(table.open(encoding='utf-8'), delimiter='\t'))
out = args.site / 'items'
for sub in 'bwmtis':
    (out / sub).mkdir(parents=True, exist_ok=True)

index, made, missing = {}, {}, 0
def convert(src, kind):
    """One capture file -> its WebP file(s); the capture names files by their look, so each is converted once."""
    name = Path(src).stem
    if (kind, name) in made:
        return name
    with Image.open(args.capture / src) as im:
        im = im.convert('RGB')
        if kind in ('bag', 'icon'):
            im.save(out / ('b' if kind == 'bag' else 'i') / (name + '.webp'), 'WEBP', lossless=True, method=6)
        elif kind == 'window':
            im.save(out / 's' / (name + '.webp'), 'WEBP', quality=90, method=6)
        else:
            im.save(out / ('m' if kind == 'model' else 'w') / (name + '.webp'), 'WEBP', quality=82, method=6)
            h = round(im.height * args.thumb / im.width)
            im.resize((args.thumb, h), Image.LANCZOS).save(out / 't' / (name + '.webp'), 'WEBP', quality=80, method=6)
    made[(kind, name)] = True
    return name

for r in rows:
    if r['status'] not in ('ok', 'ok-item-mesh-not-found') or not r['file']:
        missing += 1
        continue
    entry = index.setdefault(r['key'], {})
    if r['picture'] == 'bag':
        entry['b'] = convert(r['file'], 'bag')
    elif r['picture'].startswith('wear-'):
        entry.setdefault('w', []).append([r['picture'][5:], convert(r['file'], 'wear')])
    elif r['picture'] == 'model':
        entry['m'] = convert(r['file'], 'model')
    elif r['picture'] == 'icon':
        entry['i'] = convert(r['file'], 'icon')
    elif r['picture'] == 'window':
        entry['s'] = convert(r['file'], 'window')

args.site.mkdir(parents=True, exist_ok=True)
(args.site / 'images.js').write_text('window.VOYAGE_IMAGES=' + json.dumps(index, separators=(',', ':'), sort_keys=True) + ';\n', encoding='utf-8')

def size(folder):
    files = list(folder.glob('*.webp'))
    return len(files), sum(f.stat().st_size for f in files)
total = 0
for sub, label in (('b', 'bag cells'), ('w', 'worn, full'), ('m', 'ships, creatures'), ('t', 'thumbnails'), ('i', 'skill icons'), ('s', 'skill windows')):
    n, b = size(out / sub)
    total += b
    print(f'{label:18} {n:6} files {b / 1e6:8.2f} MB')
js = (args.site / 'images.js').stat().st_size
print(f'{"images.js":18} {len(index):6} keys  {js / 1e6:8.2f} MB')
print(f'{"total":18} {"":6}       {(total + js) / 1e6:8.2f} MB  ({missing} pictures not captured, see capture.tsv)')
if (total + js) / 1e6 > args.budget_mb:
    sys.exit(f'Handbook pictures exceed the {args.budget_mb} MB budget')
