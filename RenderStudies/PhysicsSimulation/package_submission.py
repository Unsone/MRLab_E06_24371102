"""Package only verified outputs, with the required nested submission layout."""
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent
FINAL = ROOT / 'final'
PREFIX = '24371102+赵开明'
required = ['view01.png', 'view02.png', 'simulation.mp4', 'pouring.blend']
frames = list((FINAL / 'frames_cycles_fullview').glob('*.png'))
if len(frames) != 144:
    raise RuntimeError('Corrected video frames are not complete')
if (FINAL / 'simulation.mp4').stat().st_mtime < max(p.stat().st_mtime for p in frames):
    raise RuntimeError('Video has not been re-encoded from corrected frames')
for name in required:
    path = FINAL / name
    if not path.is_file() or path.stat().st_size < 1024:
        raise RuntimeError('Missing or invalid output: ' + str(path))
meshes = list((FINAL / 'cache/mesh').glob('*.bobj.gz'))
if len(meshes) != 144:
    raise RuntimeError('Expected 144 baked liquid meshes')
inner = ROOT / (PREFIX + '-第3次小作业-物理仿真.zip')
with zipfile.ZipFile(inner, 'w', zipfile.ZIP_DEFLATED) as archive:
    for index in (1, 2):
        archive.write(FINAL / ('view%02d.png' % index), PREFIX + '-物理仿真场景-视角%d.png' % index)
    archive.write(FINAL / 'simulation.mp4', PREFIX + '-07-仿真特效.mp4')
    archive.write(FINAL / 'pouring.blend', '场景工程/pouring.blend')
    for path in sorted((FINAL / 'cache').rglob('*')):
        if path.is_file():
            archive.write(path, '场景工程/' + path.relative_to(FINAL).as_posix())
    for name in ('simulate.py', 'render_delivery.py'):
        archive.write(ROOT / name, '制作脚本/' + name)
outer = ROOT / (PREFIX + '-第3次小作业.zip')
with zipfile.ZipFile(outer, 'w', zipfile.ZIP_STORED) as archive:
    archive.write(inner, inner.name)
    document = ROOT / (PREFIX + '-06-仿真算法描述.txt')
    archive.write(document, document.name)
for path in (inner, outer):
    with zipfile.ZipFile(path) as archive:
        bad = archive.testzip()
        if bad:
            raise RuntimeError('ZIP integrity failed: ' + bad)
print(outer)
