"""Render the TrackLab 0.3 cover from the 1280x800, 30 fps release films.
Run from the repository root with Pillow and ffmpeg. See docs/Release.md.
"""
import os
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

from PIL import Image, ImageDraw, ImageFont

FFMPEG = [os.getenv('FFMPEG', 'ffmpeg'), '-nostdin', '-loglevel', 'error', '-y']
# Movie, first frame, camera centre, crop width, caption.
CUTS = [
    ('Intro', 216, 675, 381, 792, 'ON THE GRID'),
    ('Broadcast', 884, 580, 392, 462, 'AT THE APEX'),
    ('Intro', 416, 642, 407, 945, 'IN THE RAIN'),
    ('Broadcast', 77, 638, 394, 656, 'CHASE CAM'),
]


def panel(index, caption):
    # Supersample the game mark and typography to keep the diagonal edges clean.
    s = 4
    image = Image.new('RGBA', (410*s, 376*s))
    draw = ImageDraw.Draw(image)
    red = '#ff2436'

    def shape(points, colour):
        draw.polygon([(round(x*s), round(y*s)) for x, y in points], fill=colour)

    def stripe(x, y, w, h, dx, colour):
        shape([(x,y), (x+w,y), (x+w+dx,y+h), (x+dx,y+h)], colour)

    def label(text, x, y, size, spacing=0, display=False):
        face = 'BarlowCondensed-SemiBoldItalic' if display else 'Inter'
        font = ImageFont.truetype(f'Assets/{face}.ttf', size*s)
        if not display:
            font.set_variation_by_axes([18, 660 if spacing else 520])
        for char in text:
            draw.text((x*s, y*s), char, font=font, anchor='ls', fill='white')
            x += font.getlength(char)/s + spacing

    stripe(-2, 0, 396, 376, -80, '#0b0f1d')
    stripe(392, 0, 5, 376, -80, red)
    stripe(402, 0, 1.5, 376, -80, 'white')
    # The two paths in Assets/TrackLab.svg, without the launcher background.
    for path in [
        [(16,0),(181,0),(165,32),(101,32),(46,140),(7,140),(62,32),(0,32)],
        [(115,46),(154,46),(123,107),(164,107),(148,140),(68,140)],
    ]:
        shape([(36+x*.28, 57+y*.28) for x,y in path], red)
    label('VERSION  0.3', 105, 83, 15, 2)
    label('TRACKLAB', 30, 197, 84, -1, True)
    label('Build it. Drive it. Teach the AI.', 37, 239, 19)
    for i in range(len(CUTS)):
        stripe(43+i*15, 307, 10, 17, -6, red if i == index else 'white')
    label(caption, 113, 322, 14, 1.8)
    return image.resize((410, 376), Image.Resampling.LANCZOS)


def render(media, folder):
    for index, (movie, start, x, y, width, caption) in enumerate(CUTS):
        height = round(width*376/650)
        crop = f'crop={width}:{height}:{x-width//2}:{y-height//2}'
        template = folder / 'panel.png'
        panel(index, caption).save(template)
        filters = (rf'[0:v]select=not(mod(n\,2)),setpts=N/15/TB,{crop},'
                   'scale=650:376:flags=lanczos,pad=960:376:310:0[shot];'
                   '[shot][1:v]overlay=0:0:format=rgb')
        subprocess.run(FFMPEG + [
            '-ss', str(start/30), '-i', str(media / f'TrackLab-{movie}.mp4'),
            '-i', str(template), '-filter_complex', filters,
            '-frames:v', '15', '-r', '15', '-start_number', str(15*index),
            str(folder / '%03d.png')], check=True)

    if len(list(folder.glob('[0-9]*.png'))) != 15 * len(CUTS):
        raise ValueError('Missing frames. Verify the release film lengths.')
    filters = ('split[a][b];[a]palettegen=stats_mode=diff[p];'
               '[b][p]paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle')
    subprocess.run(FFMPEG + [
        '-framerate', '15', '-i', str(folder / '%03d.png'), '-vf', filters,
        '-loop', '0', 'docs/media/hero-03.gif'], check=True)


if __name__ == '__main__':
    with TemporaryDirectory() as work:
        render(Path(sys.argv[1]), Path(work))
