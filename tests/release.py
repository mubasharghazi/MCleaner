"""Check built payloads, then independently fetch and compare the draft release bytes."""
import hashlib, json, os, subprocess, sys, zipfile
from pathlib import Path

names = ['MCleaner-Setup.exe', 'MCleaner-win-x64.zip', 'MCleaner-Source.zip']
root = Path('dist')
version = Path('version.txt').read_text().strip()
tag = 'v' + version

def require(condition, text):
    if not condition:
        raise RuntimeError(text)

def digest(path):
    with path.open('rb') as f:
        return hashlib.file_digest(f, 'sha256').hexdigest()

def gh(*args):
    return subprocess.check_output(['gh', *args], encoding='utf-8')

def draft_assets(expected):
    release = json.loads(gh('release','view',tag,'--json','assets,isDraft'))
    require(release['isDraft'], tag + ' is already published; refusing to modify it')
    assets = {a['name']:a for a in release['assets']}
    require(sorted(a['name'] for a in release['assets']) == sorted(expected), 'unexpected release assets')
    return assets

def check(folder):
    with zipfile.ZipFile(folder / names[2]) as z:
        require(z.testzip() is None, 'source CRC')
        for n in z.namelist():
            require(not set(Path(n.lower()).parts) & {'bin','obj','.git','publish','build','dist','out'}, n)
        require(z.read('version.txt').decode().strip() == version, 'version')
        require(b'Click="About_Click"' in z.read('src/MCleaner/MainWindow.xaml'), 'About link')
        notices = z.read('THIRD-PARTY-NOTICES.md')
        for text in ['FluentCleaner','MIT License','Copyright (c) 2026 A Belim app creation','THE SOFTWARE IS PROVIDED','Winapp2.ini','CC BY-SA 4.0']:
            require(text.encode() in notices, text)
    with zipfile.ZipFile(folder / names[1]) as z:
        require(z.testzip() is None, 'portable CRC')
        entries = {n.replace('\\','/'):n for n in z.namelist()}
        for file in Path('publish/MCleaner-win-x64').rglob('*'):
            if file.is_file():
                key = file.relative_to('publish/MCleaner-win-x64').as_posix()
                require(z.read(entries[key]) == file.read_bytes(), key)
        require(z.read(entries['THIRD-PARTY-NOTICES.md']) == notices, 'notices mismatch')
        for key,text in [('MainWindow.xbf','Made by MachXel Technologies'),('Views/AboutPage.xbf','Open-source licenses'),('Views/AboutPage.xbf','CC BY-SA 4.0')]:
            raw = z.read(entries[key])
            require(any(text.encode(enc) in raw for enc in ['utf-8','utf-16le']), key + ': ' + text)
        print('PASS: portable payload, compiled About and footer, license notices, source contents and ZIP integrity')

if os.environ.get('GITHUB_REF_TYPE') == 'tag':
    require(os.environ['GITHUB_REF_NAME'] == tag, 'version mismatch')
if sys.argv[1] == 'local':
    check(root)
else:
    dest = Path(os.environ['RUNNER_TEMP']) / 'fresh-downloads'
    dest.mkdir(exist_ok=True)
    assets = draft_assets(names)
    lines = []
    for name in names:
        gh('release','download',tag,'-p',name,'-D',str(dest),'--clobber')
        file = dest/name
        size = file.stat().st_size
        sha = digest(file)
        require(size == assets[name]['size'] == (root/name).stat().st_size > 0 and sha == digest(root/name), name)
        print('VERIFIED', name, size, sha)
        lines.append(f'{sha}  {name}\n')
    check(dest)
    manifest = root/'SHA256SUMS.txt'
    manifest.write_bytes(''.join(lines).encode('ascii'))
    draft_assets(names)
    gh('release','upload',tag,str(manifest))
    gh('release','download',tag,'-p',manifest.name,'-D',str(dest),'--clobber')
    require((dest/manifest.name).read_bytes() == manifest.read_bytes(), 'checksum manifest mismatch')
    draft_assets(names + [manifest.name])
    print('PASS: draft manifest downloaded and verified')
