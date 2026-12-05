"""Generate the bundled PZV1 Roboto maps from the pinned Google Fonts input."""

import argparse
import gzip
import hashlib
import io
from pathlib import Path
import runpy
import struct

from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

ROOT = Path(__file__).resolve().parents[1]
SOURCE_SHA256 = 'd7598e12c5dbef095ff8272cfc55da0250bd07fbdecbac8a530b9b277872a134'


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('font_file', type=Path, help='Pinned Roboto variable TTF, downloaded separately')
    args = parser.parse_args()
    source = args.font_file.read_bytes()
    if hashlib.sha256(source).hexdigest() != SOURCE_SHA256:
        parser.error('Roboto input does not match the pinned Google Fonts SHA-256.')

    compile_face = runpy.run_path(str(ROOT / 'tools/generate-vector-font.py'))['compile_face']
    output = ROOT / 'Project Z Vector Text/Fonts'
    with TTFont(io.BytesIO(source)) as font:
        for weight, name in ((100, 'RobotoThin'), (300, 'RobotoLight')):
            with instantiateVariableFont(font, {'wdth': 100, 'wght': weight}) as instance:
                with io.BytesIO() as data:
                    instance.save(data, reorderTables=False)
                    face = compile_face(data.getvalue())
            content = b'PZV1' + struct.pack('<I', len(face)) + face
            target = output / (name + '.pzfont')
            target.write_bytes(gzip.compress(content, mtime=0))
            print(f'{target.name}: {target.stat().st_size:,} bytes')


if __name__ == '__main__':
    main()
