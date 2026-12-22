"""Letters for the health display: one grey sheet and where each letter is. python3 bake_font.py FONT.ttf OUT
OUT: 'SFNT', sheet width, height, size, line height; then for characters 32 to 126: left, top, right, bottom in the sheet, x and y offset, step (floats); then the sheet."""
import struct, sys
from PIL import Image, ImageDraw, ImageFont
size, w, h = 64, 1024, 512
font = ImageFont.truetype(sys.argv[1], size)
sheet = Image.new('L', (w, h)); draw = ImageDraw.Draw(sheet)
x = y = 2; rows = []
for c in map(chr, range(32, 127)):
    l, t, r, b = font.getbbox(c)
    if x + r - l + 4 > w: x, y = 2, y + size + 12
    draw.text((x - l, y - t), c, font=font, fill=255)
    rows.append(struct.pack('<7f', x - 1, y - 1, x + r - l + 1, y + b - t + 1, l - 1, t - 1, font.getlength(c)))
    x += r - l + 4
open(sys.argv[2], 'wb').write(struct.pack('<4s4i', b'SFNT', w, h, size, sum(font.getmetrics())) + b''.join(rows) + sheet.tobytes())
