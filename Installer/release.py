"""Build the player, publish offline tools for the target and assemble a data-free installer."""
import argparse, json, os, re, shutil, subprocess as sp, tarfile
from pathlib import Path
import upscaler, innoextract, item_models

client = Path(__file__).resolve().parents[1]
targets = {'win-x64': ('Win64','OpenVCO2007.exe'), 'linux-x64': ('Linux64','OpenVCO2007.x86_64'),
           'osx-x64': ('OSXUniversal','OpenVCO2007.app'), 'osx-arm64': ('OSXUniversal','OpenVCO2007.app')}
p = argparse.ArgumentParser(description=__doc__)
p.add_argument('rid', choices=targets)
p.add_argument('--server', type=Path, default=client.parent/'vco-server-emulator')
p.add_argument('--out', type=Path, required=True, help='Build staging outside the source tree')
p.add_argument('--version',required=True)
p.add_argument('--unity',default=os.getenv('UNITY_EDITOR'))
p.add_argument('--iscc',default=os.getenv('ISCC','ISCC.exe'))
p.add_argument('--reuse-player',action='store_true',help='Use a previously built clean Unity player')
p.add_argument('--reuse-tools',action='store_true',help='Use a previous publication for this RID')
args = p.parse_args()
rid = args.rid
server = args.server.resolve()
out = args.out.resolve()
if not re.fullmatch(r'\d+\.\d+\.\d+(?:-[a-zA-Z0-9.-]+)?',args.version):
    p.error('Use a numeric release version, for example 0.1.0 or 0.1.0-rc1')
if out.is_relative_to(client) or out.is_relative_to(server): p.error('--out must be outside both repositories')
out.mkdir(parents=True,exist_ok=True)
target, app = targets[rid]
player = out/target
windows = rid.startswith('win')
ext = '.exe' if windows else ''
# the version every part reports (StreamingAssets/version.txt, Application.version, the server's /version and console)
client_commit = sp.check_output(['git','rev-parse','HEAD'],cwd=client).decode().strip()
server_commit = sp.check_output(['git','rev-parse','HEAD'],cwd=server).decode().strip()
if not args.reuse_player:
    if not args.unity: p.error('Pass --unity or set UNITY_EDITOR')
    sp.run([args.unity,'-batchmode','-quit','-nographics','-job-worker-count','3','-buildTarget',target,'-projectPath',client,
            '-executeMethod','OpenVCO.EditorTools.OpenVCOBuild.BuildRelease','-logFile',out/(target+'.log')],
           check=True,env={**os.environ,'OPENVCO_RELEASE_PLAYER':str(player/app),'OPENVCO_RELEASE_VERSION':args.version,
                                'OPENVCO_CLIENT_COMMIT':client_commit,'OPENVCO_SERVER_COMMIT':server_commit})
if not (player/app).exists(): raise SystemExit('Missing player '+app)
publish = out/'publish'/rid
tools = [(client/'Installer/Setup','ImportAssets','Tools'),
         (client/'Installer/GenerateHD','GenerateHD','Tools'),
         (server/'tools/OpenVCO.ContentGen','OpenVCO.ContentGen','Tools'),
         (server/'src/VoyageCentury.Server','VoyageCentury.Server','Server')]
package = out/('package-'+rid+'-'+args.version)
payload = package/'payload'
payload.mkdir(parents=True,exist_ok=False)
def copy(src,dst):
    dst.parent.mkdir(parents=True,exist_ok=True)
    if src.is_dir(): shutil.copytree(src,dst,symlinks=True)
    else: shutil.copy2(src,dst)
# Explicit allow-list. A regular dev build can also contain a server, audit scenes and saves.
# Windows: the launcher takes over OpenVCO2007.exe, the file every existing shortcut and taskbar pin starts; the Unity
# player becomes "Reborn Game.exe" with its "Reborn Game_Data" (Unity finds <exe name>_Data beside the exe).
rename = {'OpenVCO2007.exe':'Reborn Game.exe','OpenVCO2007_Data':'Reborn Game_Data'} if windows else {}
data_dir = rename.get('OpenVCO2007_Data','OpenVCO2007_Data')
for name in [app]+(['OpenVCO2007_Data','UnityPlayer.dll','UnityCrashHandler64.exe','MonoBleedingEdge',
                    'D3D12','dstorage.dll','dstoragecore.dll'] if windows else
                    ['OpenVCO2007_Data','UnityPlayer.so','UnityCrashHandler64','libdecor-0.so.0','libdecor-cairo.so'] if rid.startswith('linux') else []):
    if (player/name).exists(): copy(player/name,payload/rename.get(name,name))
if not rid.startswith('osx') and not (payload/data_dir).is_dir(): raise SystemExit('Missing player data')
stamp = payload/(app+'/Contents/Resources/Data' if rid.startswith('osx') else data_dir)/'StreamingAssets'/'version.txt'
if not stamp.is_file() or 'version='+args.version+'\n' not in stamp.read_text():
    raise SystemExit('Player lacks the version stamp '+args.version+' ('+str(stamp)+')')
for proj, exe, folder in tools:
    published = publish/proj.name
    if not args.reuse_tools:
        sp.run(['dotnet','publish',proj,'-r',rid,'--self-contained','true','-c','Release',
                '--artifacts-path',out/'compiler'/rid, '-p:PublishSingleFile=true',
                '-p:IncludeNativeLibrariesForSelfExtract=true','-p:DebugType=None','-p:DebugSymbols=false','-p:Version='+args.version,
                '-o',published],check=True)
    copy(published/(exe+ext),payload/folder/(exe+ext))
# The launcher (Installer/Launcher): OpenVCO2007.exe in the installation, and the same file as the standalone
# Voyage-Century-Reborn-Launcher.exe release asset, which installs 0.70 + Reborn on a computer without either.
standalone = None
if windows:
    published = publish/'Launcher'
    if not args.reuse_tools:
        sp.run(['dotnet','publish',client/'Installer/Launcher','-r',rid,'--self-contained','true','-c','Release',
                '--artifacts-path',out/'compiler'/rid,'-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true',
                '-p:DebugType=None','-p:DebugSymbols=false','-p:Version='+args.version,
                '-p:InnoExtract='+str(innoextract.fetch(out/'vendor')),'-o',published],check=True)
    copy(published/'OpenVCO2007.exe',payload/'OpenVCO2007.exe')
    copy(client/'Installer/Launcher/THIRD-PARTY-NOTICES.txt',payload/'LAUNCHER-NOTICES.txt')
    standalone = published/'OpenVCO2007.exe'
# Source-controlled generator inputs only. Never copy the publish directory wholesale.
inputs = sp.check_output(['git','ls-files','-z','--','data/game','data/i18n','config/emulator.json'],cwd=server).decode().split('\0')
for path in filter(None,inputs):
    f=Path(path)
    if f.suffix=='.md': continue # reports of the research, nothing the server reads
    if f.suffix not in ('.csv','.json','.tsv','.psv','.room'): raise SystemExit('Unknown kind of data file, add it here or leave it out on purpose: '+path)
    if any(s.startswith('generated') for s in f.parts): raise SystemExit('Unexpected generated input: '+path)
    copy(server/f,payload/'Server'/f)
# the player guides of the in-game Codex; a server without the repository looks for them in data/guides
guides = [Path(p) for p in sp.check_output(['git','ls-files','-z','--','docs/guides'],cwd=server).decode().split('\0') if p.endswith('.md') and not p.endswith('/README.md')]
if not guides: raise SystemExit('No player guides in docs/guides')
for f in guides: copy(server/f,payload/'Server/data/guides'/f.name)
rooms = json.loads((payload/'Server/data/game/rooms/rooms.json').read_text(encoding='utf-8'))['Rooms']
built = {int(line.split()[2]) for f in (payload/'Server/data/game/rooms').glob('*.room') for line in f.read_text(encoding='utf-8').splitlines() if line.startswith('room ')}
if missing := [r['Name'] for r in rooms if r['Room'] not in built]: raise SystemExit('Rooms without their .room file, the server would close them: '+', '.join(missing))
if windows:
    # what a player's setup makes from the packaged tables has to be the game of the working repository (server docs/releasing-data.md)
    import tempfile
    with tempfile.TemporaryDirectory(dir=out) as trial:
        shutil.copytree(payload/'Server'/'data',Path(trial)/'data')
        sp.run([payload/'Tools'/'OpenVCO.ContentGen.exe','generate','--check','--client',os.environ['VCO_CLIENT_PATH'],
                '--repo',trial,'--out',Path(trial)/'data/game/generated'],check=True,stdout=sp.DEVNULL)
copy(client/'LICENSE',payload/'LICENSE-client.txt')
copy(client/'Installer/HD-NOTICES.txt',payload/'HD-NOTICES.txt')
upscaler.bundle(rid,out/'vendor',payload/'Tools'/'Upscale')
# Unity records an absolute build path in its managed CodeView metadata even in
# non-development builds. Keep the PDB basename, leaving the record size unchanged.
def trim_debug_path(match):
    original = match[2]
    base = re.split(rb'[\\/]',original)[-1]
    return match[1]+base.ljust(len(original),b'\0')
for managed in payload.rglob('Managed'):
    for assembly in managed.glob('OpenVCO*.dll'):
        data=assembly.read_bytes()
        clean=re.sub(rb'(RSDS.{20})((?:[A-Za-z]:[\\/]|/)[^\0]{1,2048}\.pdb)(?=\0)',trim_debug_path,data,flags=re.S|re.I)
        if clean!=data: assembly.write_bytes(clean)
# our own item models: the folder's full check, then every .glb against the reviewed list (Installer/item-models.sha256)
models = stamp.parent/'ItemModels'
item_models.check_folder(models)
if bad := item_models.problems(models, item_models.slimmed()): raise SystemExit('Item models:\n'+'\n'.join(bad))
# no package may carry a picture whose texture pack stands in for it (0.2.0's Mac packages did)
for folder in (models, models.parent/item_models.ROOMS):
    if sp.run(['dotnet','run','--project',client/'tools/ItemModelCheck','-c','Release','--','leftover',folder]).returncode:
        raise SystemExit('Leftover pictures in '+str(folder))
private = re.compile(rb'(?i)(?:[a-z]:[\\/]+Users[\\/]+|/Users/|/home/)[^\\/\0\r\n]{1,96}[\\/]')
for f in payload.rglob('*'):
    if f.is_file() and not f.is_symlink():
        data=f.read_bytes()
        # Upstream Unity and system libraries include their vendors' own build paths.
        # Check our build account in every file and any home directory in our own files.
        own = f.relative_to(payload).parts[0] in ('Tools','Server') or f.name.startswith('OpenVCO')
        # Burst's macOS install name can contain a doubly escaped host path.
        roots = (str(Path.home()),Path.home().as_posix(),str(client),str(server))
        if f.name=='lib_burst_generated.bundle':
            if private.search(data): raise SystemExit('Build macOS from a clean checkout outside user profiles.')
            # Burst writes the checkout's Temp folder into it and the file is signed, so it cannot be trimmed: a neutral
            # path outside every profile is accepted here
            roots = roots[:2]
        local = set(roots) | {path.replace('\\','\\\\') for path in roots}
        # Microsoft's macOS runtime embeds its CI source prefix in native assertions.
        inspect = data.replace(b'/Users/runner/work/1/s/src/', b'') if own and rid.startswith('osx-') else data
        if f == payload/'Tools/Upscale/realesrgan-ncnn-vulkan':
            # CI and Vulkan SDK prefixes embedded in the pinned upstream binary.
            for prefix in (b'/Users/runner/', b'/home/runner/', b'/Users/lunarg/'):
                inspect = inspect.replace(prefix,b'')
        if (own and private.search(inspect)) or any(t.encode(enc) in data for t in local for enc in ('utf-8','utf-16le')):
            raise SystemExit('Local user path in '+str(f.relative_to(payload)))
    if f.is_symlink() and not f.resolve().is_relative_to(payload.resolve()): raise SystemExit('External link '+str(f))
    if f.name.lower() in {'accounts.json','guilds.json','market.json','population.json','openvco.json','model.json',
                           'auditmodels','hd-manifest.tsv','clientdata','installed.local','player.log','characterpacks'} or \
        (f.suffix.lower()=='.glb' and not (f.is_relative_to(models) or f.is_relative_to(models.parent/item_models.ROOMS))) or \
        f.suffix.lower() in {'.gm','.tx','.dds','.bon','.ani','.fbx','.pdb','.dmp','.log','.idres','.sln'}:
        raise SystemExit('Forbidden release file: '+str(f))
# an update stops at any file it does not know: hold the finished package against the updater's own rule (InstallUpdate.cs)
sp.run(['dotnet','run','--project',client/'Installer/Setup','-c','Release','--artifacts-path',out/'compiler'/'check','--',
        '--check-package',payload,'--platform',rid.split('-')[0]],check=True)
dest = out/'dist'
dest.mkdir(exist_ok=True)
if windows:
    sp.run([args.iscc,'/Qp','/DPayload='+str(payload),'/DVersion='+args.version,'/O'+str(dest),
            client/'Installer/Windows.iss'],check=True)
    copy(standalone,dest/'Voyage-Century-Reborn-Launcher.exe')
else:
    launcher = 'Install.command' if rid.startswith('osx') else 'Install.sh'
    (package/launcher).write_bytes((client/'Installer/Install.sh').read_bytes().replace(b'\r\n',b'\n'))
    def flags(entry):
        if entry.isdir() or Path(entry.name).name in {launcher,'ImportAssets','GenerateHD','realesrgan-ncnn-vulkan','OpenVCO.ContentGen','VoyageCentury.Server',
            'OpenVCO2007.x86_64','UnityCrashHandler64'} or '/MacOS/' in entry.name or entry.name.endswith('.dylib'):
            entry.mode=0o755
        elif entry.isfile(): entry.mode=0o644
        entry.uid=entry.gid=0
        entry.uname=entry.gname=''
        return entry
    with tarfile.open(dest/f'Voyage-Century-Reborn-{args.version}-{rid}.tar.gz','w:gz',compresslevel=5) as archive:
        archive.add(package,arcname='Voyage Century Reborn Setup',filter=flags)
print('Installer ready in',dest)
