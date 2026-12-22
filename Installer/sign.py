"""Release signing in the minisign format (https://jedisct1.github.io/minisign/), Ed25519, prehashed (BLAKE2b-512).

  python Installer/sign.py keygen --key <secret key file> --pub <public key file>
  python Installer/sign.py sign   --key <secret key file> <file> [--trusted-comment TEXT]   -> <file>.minisig
  python Installer/sign.py verify --pub <public key file> <file>

The secret key is encrypted the way minisign does it (scrypt, BLAKE2b-256 checksum), so the real minisign tool
can sign with it too. The password comes from REBORN_SIGNING_PASSWORD, else from --password-file (default: the file
"<secret key>.password" beside the key), else it is asked for. Needs: pip install cryptography.
"""
import argparse, base64, getpass, hashlib, os, secrets, struct, sys, time
from pathlib import Path
from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey, Ed25519PublicKey
from cryptography.hazmat.primitives import serialization
from cryptography.exceptions import InvalidSignature

# libsodium crypto_pwhash_scryptsalsa208sha256 OPSLIMIT_SENSITIVE / MEMLIMIT_SENSITIVE, as minisign uses
OPSLIMIT, MEMLIMIT = 33554432, 1073741824

def scrypt_params(opslimit, memlimit):
    """libsodium pickparams: (N, r, p) for an opslimit/memlimit pair."""
    opslimit = max(opslimit, 32768)
    r = 8
    if opslimit < memlimit // 32:
        p = 1
        max_n = opslimit // (r * 4)
        n_log2 = 1
        while n_log2 < 63 and (1 << n_log2) <= max_n // 2: n_log2 += 1
    else:
        max_n = memlimit // (r * 128)
        n_log2 = 1
        while n_log2 < 63 and (1 << n_log2) <= max_n // 2: n_log2 += 1
        max_rp = min((opslimit // 4) // (1 << n_log2), 0x3fffffff)
        p = max_rp // r
    return 1 << n_log2, r, p

def stream(password, salt, opslimit, memlimit, length):
    n, r, p = scrypt_params(opslimit, memlimit)
    return hashlib.scrypt(password, salt=salt, n=n, r=r, p=p, maxmem=128 * r * n * p + 256 * 1024 * 1024, dklen=length)

def xor(a, b): return bytes(x ^ y for x, y in zip(a, b))

def password(args, key, confirm=False):
    if os.environ.get('REBORN_SIGNING_PASSWORD'): return os.environ['REBORN_SIGNING_PASSWORD'].encode()
    pw_file = Path(args.password_file) if args.password_file else Path(str(key) + '.password')
    if pw_file.is_file(): return pw_file.read_text(encoding='utf-8').strip().encode()
    pw = getpass.getpass('Password for ' + str(key) + ': ')
    if confirm and pw != getpass.getpass('Again: '): sys.exit('Passwords differ.')
    return pw.encode()

def read_b64(path, line=1):
    lines = Path(path).read_text(encoding='utf-8').splitlines()
    return base64.b64decode(lines[line])

def load_public(path):
    raw = read_b64(path)
    if len(raw) != 42 or raw[:2] != b'Ed': sys.exit('Not a minisign Ed25519 public key: ' + str(path))
    return raw[2:10], Ed25519PublicKey.from_public_bytes(raw[10:])

def load_secret(path, pw):
    raw = read_b64(path)
    if len(raw) != 158 or raw[:2] != b'Ed' or raw[4:6] != b'B2': sys.exit('Not a minisign secret key: ' + str(path))
    kdf, salt = raw[2:4], raw[6:38]
    ops, mem = struct.unpack('<QQ', raw[38:54])
    enc = raw[54:158]
    plain = xor(enc, stream(pw, salt, ops, mem, 104)) if kdf == b'Sc' else enc
    keynum, sk, chk = plain[:8], plain[8:72], plain[72:104]
    if hashlib.blake2b(b'Ed' + keynum + sk, digest_size=32).digest() != chk: sys.exit('Wrong password or damaged key.')
    return keynum, Ed25519PrivateKey.from_private_bytes(sk[:32])

def keygen(args):
    key, pub = Path(args.key), Path(args.pub)
    if key.exists() and not args.force: sys.exit(str(key) + ' exists; never overwrite a release key (use --force for a test key).')
    pw = password(args, key, confirm=True)
    private = Ed25519PrivateKey.generate()
    seed = private.private_bytes(serialization.Encoding.Raw, serialization.PrivateFormat.Raw, serialization.NoEncryption())
    pk = private.public_key().public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
    keynum, sk, salt = secrets.token_bytes(8), seed + pk, secrets.token_bytes(32)
    chk = hashlib.blake2b(b'Ed' + keynum + sk, digest_size=32).digest()
    enc = xor(keynum + sk + chk, stream(pw, salt, OPSLIMIT, MEMLIMIT, 104))
    blob = b'Ed' + b'Sc' + b'B2' + salt + struct.pack('<QQ', OPSLIMIT, MEMLIMIT) + enc
    key.parent.mkdir(parents=True, exist_ok=True)
    key.write_text('untrusted comment: minisign encrypted secret key\n' + base64.b64encode(blob).decode() + '\n', encoding='ascii', newline='\n')
    key_id = keynum[::-1].hex().upper()
    pub.write_text('untrusted comment: minisign public key ' + key_id + '\n' + base64.b64encode(b'Ed' + keynum + pk).decode() + '\n',
                   encoding='ascii', newline='\n')
    print('Key', key_id, 'secret', key, 'public', pub)

def sign(args):
    key, target = Path(args.key), Path(args.file)
    keynum, private = load_secret(key, password(args, key))
    data = target.read_bytes()
    sig = private.sign(hashlib.blake2b(data, digest_size=64).digest())
    trusted = args.trusted_comment or 'timestamp:%d\tfile:%s\thashed' % (int(time.time()), target.name)
    if '\n' in trusted or '\r' in trusted: sys.exit('One-line trusted comment only.')
    global_sig = private.sign(sig + trusted.encode())
    out = Path(str(target) + '.minisig')
    out.write_text('untrusted comment: signature from Voyage Century Reborn release key\n' + base64.b64encode(b'ED' + keynum + sig).decode()
                   + '\ntrusted comment: ' + trusted + '\n' + base64.b64encode(global_sig).decode() + '\n', encoding='utf-8', newline='\n')
    print('Signed', target, '->', out)

def verify(args):
    keynum, public = load_public(args.pub)
    target = Path(args.file)
    lines = Path(str(target) + '.minisig').read_text(encoding='utf-8').splitlines()
    raw = base64.b64decode(lines[1])
    if len(raw) != 74 or raw[2:10] != keynum: sys.exit('Signature is from another key.')
    data = target.read_bytes()
    message = hashlib.blake2b(data, digest_size=64).digest() if raw[:2] == b'ED' else data if raw[:2] == b'Ed' else sys.exit('Unknown algorithm.')
    if not lines[2].startswith('trusted comment: '): sys.exit('Missing trusted comment.')
    trusted = lines[2][len('trusted comment: '):].encode()
    try:
        public.verify(raw[10:], message)
        public.verify(base64.b64decode(lines[3]), raw[10:] + trusted)
    except InvalidSignature: sys.exit('BAD signature for ' + str(target))
    print('Signature and comment signature verified. Trusted comment:', trusted.decode())

p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
sub = p.add_subparsers(dest='cmd', required=True)
k = sub.add_parser('keygen'); k.add_argument('--key', required=True); k.add_argument('--pub', required=True); k.add_argument('--force', action='store_true')
s = sub.add_parser('sign'); s.add_argument('--key', required=True); s.add_argument('file'); s.add_argument('--trusted-comment')
v = sub.add_parser('verify'); v.add_argument('--pub', required=True); v.add_argument('file')
for c in (k, s): c.add_argument('--password-file')
args = p.parse_args()
{'keygen': keygen, 'sign': sign, 'verify': verify}[args.cmd](args)
