#!/usr/bin/env python3
"""Build compact ClassicUO Unicode font tables from the bundled OFL font."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import struct

ROOT = Path(__file__).resolve().parents[1]
FONT = ROOT / 'Assets/Resources/Fonts/UltimaKoreanUI-Regular.otf'
OUTPUT = ROOT / 'Assets/Resources/Localization/Fonts/unifont-kor.mul.bytes'
CODE_RANGES = ((0x20, 0x024F), (0x2000, 0x206F), (0x20A0, 0x20CF),
               (0x3000, 0x303F), (0x3130, 0x318F), (0xAC00, 0xD7A3),
               (0xFF00, 0xFFEF))
CELL = 16
TABLE_SIZE = 0x10000 * 4


def main():
    font = ImageFont.truetype(str(FONT), CELL)
    offsets = bytearray(TABLE_SIZE)
    glyphs = bytearray()
    count = 0
    for low, high in CODE_RANGES:
        for codepoint in range(low, high + 1):
            char = chr(codepoint)
            if char.isspace():
                continue
            bbox = font.getbbox(char)
            if bbox is None:
                continue
            mask = font.getmask(char, mode='L')
            if mask.size[0] < 1 or mask.size[1] < 1:
                continue
            image = Image.new('L', (CELL, CELL), 0)
            draw = ImageDraw.Draw(image)
            draw.text((-bbox[0], -bbox[1]), char, font=font, fill=255)
            pixels = image.load()
            bitmap = bytearray()
            for y in range(CELL):
                for group in range(CELL // 8):
                    value = 0
                    for bit in range(8):
                        if pixels[group * 8 + bit, y] >= 72:
                            value |= 1 << (7 - bit)
                    bitmap.append(value)
            if not any(bitmap):
                continue
            record_offset = TABLE_SIZE + len(glyphs)
            struct.pack_into('<I', offsets, codepoint * 4, record_offset)
            # X=-1 compensates for ClassicUO's +1 draw origin, yielding a 16px cell.
            glyphs += struct.pack('<bbbb', -1, 0, CELL, CELL)
            glyphs += bitmap
            count += 1
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_bytes(offsets + glyphs)
    print(f'Wrote {count} glyphs, {OUTPUT.stat().st_size:,} bytes to {OUTPUT}')


if __name__ == '__main__':
    main()
