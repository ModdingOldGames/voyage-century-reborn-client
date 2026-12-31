"""The bag icons of our own models: 32 x 32, made from the .glb files, so they may ship (no 0.70 pixel in them; the blue
ground is drawn here in the manner of the 0.70 icons).

    python tools/item-icons/item_icons.py --server <vco-server-emulator> [--blender <blender.exe>] [--only 4950001,...]

Reads the server's data/game/item-looks.json (which article wears which model and colour) and writes
Assets/StreamingAssets/ItemModels/icons/<model>[_c<colour>].png and icons/icons.json: article -> its icon, or
[a man's, a woman's] when both sexes can wear the article and have a model each. Run it again after a change to
item-looks.json or to a model. "ItemModelCheck packaged" checks the result."""
import argparse, glob, json, os, re, subprocess, sys, tempfile
import numpy as np
from PIL import Image, ImageFilter
from draw_icons import DRAWN, draw
S=32
def ground():
    y=np.linspace(0,1,S)[:,None]; top=np.array([5,18,66.]);bot=np.array([46,56,90.]); t=np.clip((y-.38)/.62,0,1)**1.25
    g=np.repeat((top+(bot-top)*t)[:,None,:],S,1); g[0]*=.93; return g
def icon(p, light=1.0, under=1.0, bold=0.0):
    a=np.asarray(Image.open(p).convert('RGBA')).astype(float)/255; k=a.shape[0]//S
    al=a[...,3]; pm=a[...,:3]*al[...,None]
    A=al.reshape(S,k,S,k).mean((1,3)); P=pm.reshape(S,k,S,k,3).mean((1,3)); C=P/np.maximum(A,1e-4)[...,None]
    if bold: A=np.clip(A*(1+bold),0,1)            # thin hilts hold at bag size
    m=A>.4; lum=(C@[.3,.59,.11])
    if m.any():                                  # the middle brightness and the contrast of the 0.70 icons
        mid=np.median(lum[m]); g=np.clip((.38/max(mid,.02))**.6,.85,1.2); C=np.clip(C*g,0,1.2); sp=np.percentile((C@[.3,.59,.11])[m],97); C=C*np.clip(.88/max(sp,.05),.85,1.15)
    rows=np.where(m.any(1))[0]
    if under<1 and len(rows): C=C*np.interp(np.arange(S),[rows[0]+.45*len(rows),rows[-1]],[1,under])[:,None,None]
    if light!=1:                                 # more light towards the hilt (upper right)
        y,x=np.mgrid[0:S,0:S]/(S-1); C=C*(1+(light-1)*np.clip((x-y+1)/1.6,0,1))[...,None]
    t=np.clip(C,0,1); C=t+.55*(t*t*(3-2*t)-t)     # a little more contrast
    B=np.asarray(Image.fromarray((np.clip(C,0,1)*255).astype('uint8')).filter(ImageFilter.GaussianBlur(.9))).astype(float)/255
    C=np.clip(C+.75*(C-B),0,1)                   # crisp at bag size
    A=np.clip((A-.12)/.62,0,1)
    sh=np.zeros((S,S)); sh[1:,:]=A[:-1,:]; sh=np.maximum(sh,A); sh=np.asarray(Image.fromarray((sh*255).astype('uint8')).filter(ImageFilter.GaussianBlur(1.0))).astype(float)/255
    G=ground()*(1-.8*np.clip(sh*1.3,0,1))[...,None]
    return Image.fromarray(np.clip(G*(1-A[...,None])+C*255*A[...,None],0,255).round().astype('uint8'))

VIEW = dict(blade=dict(zoom=.46, anchor='ur', pad=.03), axe=dict(zoom=.5, anchor='ul', pad=.05), longgun=dict(zoom=.55, anchor='ll', pad=.03),
            pistol=dict(zoom=.88, anchor='ur', pad=.04, middle=True), hat={},
            body=dict(zoom=.53, anchor='uc', pad=.02))
# per model: light = more light at the hilt, bold = thicker thin parts, under = darker lower half
TUNE = {4900001: dict(light=1.3, bold=.35), 4900010: dict(light=1.3, bold=.4), 4950003: dict(under=.5), 4950503: dict(under=.5)}

def view_of(j):
    if j['kind'] in ('hat', 'body'): return j['kind']
    if j.get('longGun') or j['stance'] == 6: return 'longgun'
    return {1: 'axe', 8: 'axe', 5: 'pistol'}.get(j['stance'], 'blade')

def main():
    a = argparse.ArgumentParser(); a.add_argument('--server', required=True); a.add_argument('--only', default='')
    a.add_argument('--blender', default=r'C:\Program Files\Blender Foundation\Blender 5.2\blender.exe'); a = a.parse_args()
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..', 'Assets', 'StreamingAssets', 'ItemModels'))
    game = os.path.join(a.server, 'data', 'game')
    looks = json.load(open(os.path.join(game, 'item-looks.json'), encoding='utf-8'))['Items']
    names = json.load(open(os.path.join(game, 'generated', 'strings.json'), encoding='utf-8'))['Strings']
    only = {int(x) for x in a.only.split(',') if x.isdigit()} or ({0} if a.only else set())
    name = lambda m, c: '%d%s' % (m, '_c%d' % c if c else '')
    table, want = {}, set()
    there = {int(d[:7]) for d in os.listdir(root) if d[:7].isdigit()}
    for key, l in looks.items():
        if not l.get('Model'): continue          # a number kept for a model that is not made yet
        if l['Model'] not in there: continue      # its model is not delivered yet: the article keeps the icon it has
        c = l.get('Color', 0); m, f = (l['Model'], c), (l.get('ModelF', l['Model']), c)
        title = names.get(key) or names.get('IDName_' + key) or ''
        w = [m] if title.startswith('Male ') or m == f else [f] if title.startswith('Female ') else [m, f]
        table[key] = [name(*x) for x in w]; want |= set(w)
    out = os.path.join(root, 'icons'); os.makedirs(out, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        for key, n in DRAWN.items():              # articles without a model: drawn from numbers (draw_icons.py)
            table[key] = [n]
            if not only or n in a.only.split(','): icon(draw(n, tmp)).save(os.path.join(out, n + '.png'), optimize=True)
        jobs = []
        for m, c in sorted(want):
            if only and m not in only: continue
            d = [x for x in glob.glob(os.path.join(root, '%d_*' % m)) if os.path.isdir(x)][0]
            j = json.load(open(os.path.join(d, os.path.basename(d) + '.json'), encoding='utf-8')); v = view_of(j)
            t = os.path.join(d, 'textures', name(m, c) + '.png')
            if not os.path.exists(t): sys.exit('no texture ' + t)
            jobs.append(dict(glb=os.path.join(d, os.path.basename(d) + '.glb'), tex=t, view=v, out=os.path.join(tmp, name(m, c) + '.png'), id=m, **VIEW[v]))
        left, tries = jobs, 0
        while left and tries < 4:                # in small batches: Blender's ray tracer sometimes crashes in a long run
            for i in range(0, len(left), 16):
                json.dump(left[i:i + 16], open(os.path.join(tmp, 'jobs.json'), 'w'))
                r = subprocess.run([a.blender, '-b', '-P', os.path.join(os.path.dirname(os.path.abspath(__file__)), 'render.py'), '--', os.path.join(tmp, 'jobs.json')], capture_output=True, text=True, errors='replace')
            left = [j for j in left if not os.path.exists(j['out'])]; tries += 1
        for j in jobs:
            if not os.path.exists(j['out']): sys.exit('Blender drew no ' + j['out'] + '\n' + r.stdout[-3000:] + r.stderr[-2000:])
            icon(j['out'], **TUNE.get(j['id'], {})).save(os.path.join(out, os.path.basename(j['out'])), optimize=True)
    keep = {name(*x) + '.png' for x in want} | {n + '.png' for n in DRAWN.values()}
    for p in os.listdir(out):
        if p.endswith('.png') and p not in keep: os.remove(os.path.join(out, p)); print('removed', p)
    rows = ['  "%s": %s' % (k, json.dumps(v[0] if len(v) == 1 else v)) for k, v in table.items()]
    open(os.path.join(out, 'icons.json'), 'w', encoding='utf-8', newline='\n').write('{\n' + ',\n'.join(rows) + '\n}\n')
    print('%d icons for %d articles' % (len(keep), len(table)))

if __name__ == '__main__': main()
