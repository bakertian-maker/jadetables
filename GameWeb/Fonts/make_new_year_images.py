"""Makes the Chinese New Year picture for shared links, one per language, from new-year-image.html.

    python GameWeb/Fonts/make_new_year_images.py

Writes wwwroot/og-new-year.png, og-new-year-zh-hans.png and og-new-year-zh-hant.png (1200 x 630). There is no year on
them, so they can stay as they are. Needs Pillow, Microsoft Edge and the Noto Serif SC and Noto Sans SC fonts.
"""
import os
import pathlib
import shutil
import subprocess
import tempfile
from concurrent.futures import ThreadPoolExecutor

from PIL import Image

HERE = pathlib.Path(__file__).resolve().parent
WWW = HERE.parent / 'wwwroot'
EDGE = r'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'



def make(lang: str, name: str) -> str:
    folder = tempfile.mkdtemp()
    try:
        shot = os.path.join(folder, 'shot.png')
        subprocess.run([EDGE, '--headless=new', '--allow-file-access-from-files', '--hide-scrollbars', '--user-data-dir=' + os.path.join(folder, 'profile'),
                        '--window-size=1200,630', '--force-device-scale-factor=1', '--virtual-time-budget=4000', '--screenshot=' + shot,
                        (HERE / 'new-year-image.html').as_uri() + '#' + lang], check=True, timeout=90, stderr=subprocess.DEVNULL)
        image = Image.open(shot).convert('RGB').crop((0, 0, 1200, 630))
        # 256 colours keep it small enough for WhatsApp, which skips big pictures.
        image.quantize(256).save(str(WWW / name), optimize=True)
        return '%s %s %d KB' % (name, image.size, os.path.getsize(str(WWW / name)) // 1024)
    finally:
        shutil.rmtree(folder, ignore_errors=True)


if __name__ == '__main__':
    pictures = {'en': 'og-new-year.png', 'zh-Hans': 'og-new-year-zh-hans.png', 'zh-Hant': 'og-new-year-zh-hant.png'}
    with ThreadPoolExecutor() as pool:
        for line in pool.map(make, pictures, pictures.values()):
            print(line)
