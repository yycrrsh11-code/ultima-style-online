"""Restore the supplied archives locally, without publishing third-party binary assets."""
from pathlib import Path, PurePosixPath
import zipfile, json, sys, collections, hashlib
root=Path(__file__).resolve().parent
source=Path(sys.argv[1]) if len(sys.argv)>1 else root/'incoming'
groups={'evol-client-data':'evol','tmwa-client-data':'classic','evol-media':'media','pvfx-foundry':'pvfx'}
registry={}
for prefix,group in groups.items():
    archives=sorted(source.glob(prefix+'*.zip'))
    if not archives:
        print('Missing:',prefix); continue
    originals=[p for p in archives if '_part' not in p.stem]
    if originals: archives=originals[:1]
    seen={}
    for archive in archives:
        with zipfile.ZipFile(archive) as z:
            for info in z.infolist():
                if info.is_dir(): continue
                path=PurePosixPath(info.filename)
                if path.is_absolute() or '..' in path.parts: raise ValueError(info.filename)
                parts=path.parts[1:] if path.parts[0].startswith(prefix) else path.parts
                rel='/'.join(parts)
                data=z.read(info)
                digest=hashlib.sha256(data).hexdigest()
                if rel in seen and seen[rel]['sha256']!=digest: raise ValueError('Conflicting file: '+rel)
                target=root/'assets'/group/rel
                target.parent.mkdir(parents=True,exist_ok=True)
                target.write_bytes(data)
                seen[rel]={'sha256':digest,'bytes':len(data)}
    registry[group]=seen
    print(group, len(seen), 'files',dict(collections.Counter(Path(k).suffix.lower() for k in seen)))
(root/'assets').mkdir(exist_ok=True)
(root/'assets'/'registry.json').write_text(json.dumps(registry,ensure_ascii=False),encoding='utf8')
if not (root/'assets/evol/maps/001-1.tmx').exists(): raise SystemExit('Evol runtime archive missing.')
