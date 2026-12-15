# -*- coding: utf-8 -*-
"""Generate TermDeck app icon (Resources/icon.ico) with Pillow."""
import os
from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, 'TermDeck', 'Resources', 'icon.ico')
os.makedirs(os.path.dirname(OUT), exist_ok=True)

S = 256
img = Image.new('RGBA', (S, S), (0, 0, 0, 0))

# vertical-diagonal gradient: VS Code blue -> purple
grad = Image.new('RGBA', (S, S))
px = grad.load()
c1 = (14, 99, 156)
c2 = (124, 58, 237)
for y in range(S):
    for x in range(S):
        t = (x + y) / (2 * S - 2)
        px[x, y] = (
            int(c1[0] + (c2[0] - c1[0]) * t),
            int(c1[1] + (c2[1] - c1[1]) * t),
            int(c1[2] + (c2[2] - c1[2]) * t),
            255,
        )

mask = Image.new('L', (S, S), 0)
md = ImageDraw.Draw(mask)
radius = 56
md.rounded_rectangle([8, 8, S - 8, S - 8], radius=radius, fill=255)
img.paste(grad, (0, 0), mask)

draw = ImageDraw.Draw(img)
# terminal prompt ">" and cursor block
font = None
for candidate in (
    r'C:\Windows\Fonts\segoeuib.ttf',
    r'C:\Windows\Fonts\arialbd.ttf',
    r'C:\Windows\Fonts\consolab.ttf',
):
    if os.path.exists(candidate):
        font = ImageFont.truetype(candidate, 120)
        break

# big "T" left-top area + prompt mark
if font is not None:
    # chevron ">"
    draw.line([(58, 84), (112, 128), (58, 172)], fill=(255, 255, 255, 255), width=22, joint='curve')
    # underscore cursor
    draw.rounded_rectangle([132, 158, 200, 180], radius=8, fill=(255, 255, 255, 255))
    # small bar on top to hint "terminal window"
    draw.rounded_rectangle([52, 52, 204, 66], radius=7, fill=(255, 255, 255, 150))

img.save(OUT, format='ICO', sizes=[(256, 256), (128, 128), (64, 64), (48, 48), (32, 32), (16, 16)])
print('wrote', OUT, os.path.getsize(OUT), 'bytes')
