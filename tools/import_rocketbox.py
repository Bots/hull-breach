#!/usr/bin/env python3
"""Copy Microsoft Rocketbox avatars (MIT) into the Unity project, ready for HDRP.

Usage: tools/import_rocketbox.py <download dir>
  <download dir>/<Avatar>/Export/<Avatar>.fbx and <Avatar>/Textures/*.tga, plus anims/*.fbx

Per texture set (body, head, helmet, mask, flashlight, opacity) this writes:
  <prefix>_<part>_color.png   base colour (the visor's alpha is kept: it is glass)
  <prefix>_<part>_normal.png  normal map, as shipped
  <prefix>_<part>_mask.png    HDRP mask map: R metallic 0, G AO 1, B 0, A smoothness from the specular map
The 2K TGAs are uncompressed, so PNG is lossless and about a third of the size.
"""
import glob
import os
import shutil
import sys

import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'unity', 'HullBreach', 'Assets', 'Art', 'ThirdParty', 'Rocketbox')


def smoothness(spec):
    # Rocketbox speculars are mostly dark with bright reflective strips and buckles.
    s = np.asarray(spec.convert('L'), dtype=np.float32) / 255.0
    return np.clip(0.18 + s * 1.05, 0.0, 0.92)


def convert(src_dir, dst_dir):
    os.makedirs(dst_dir, exist_ok=True)
    # some suits ship their colour maps with a camo suffix (sf003_body_color_acu.tga)
    for color in sorted(glob.glob(os.path.join(src_dir, '*_color*.tga'))):
        base = os.path.basename(color).split('_color')[0]
        im = Image.open(color)
        im = im.convert('RGBA') if im.mode == 'RGBA' else im.convert('RGB')
        im.save(os.path.join(dst_dir, base + '_color.png'), optimize=True)
        normal = os.path.join(src_dir, base + '_normal.tga')
        if os.path.exists(normal):
            Image.open(normal).convert('RGB').save(os.path.join(dst_dir, base + '_normal.png'), optimize=True)
        spec = os.path.join(src_dir, base + '_specular.tga')
        if os.path.exists(spec):
            a = smoothness(Image.open(spec))
            h, w = a.shape
            mask = np.zeros((h, w, 4), dtype=np.uint8)
            mask[..., 1] = 255
            mask[..., 3] = (a * 255).astype(np.uint8)
            Image.fromarray(mask, 'RGBA').save(os.path.join(dst_dir, base + '_mask.png'), optimize=True)


def main():
    src = sys.argv[1]
    for avatar_dir in sorted(glob.glob(os.path.join(src, '*', 'Export'))):
        avatar = os.path.basename(os.path.dirname(avatar_dir))
        dst = os.path.join(ROOT, avatar)
        os.makedirs(dst, exist_ok=True)
        shutil.copy(os.path.join(avatar_dir, avatar + '.fbx'), os.path.join(dst, avatar + '.fbx'))
        convert(os.path.join(src, avatar, 'Textures'), os.path.join(dst, 'Textures'))
        print('imported', avatar)
    anims = os.path.join(src, 'anims')
    if os.path.isdir(anims):
        dst = os.path.join(ROOT, 'Animations')
        os.makedirs(dst, exist_ok=True)
        for f in glob.glob(os.path.join(anims, '*.fbx')):
            shutil.copy(f, os.path.join(dst, os.path.basename(f).replace('.max.fbx', '.fbx')))
        print('imported animations')


if __name__ == '__main__':
    main()
