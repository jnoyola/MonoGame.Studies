#!/usr/bin/env python3
"""Measure fireball captures. Usage: python3 -I measure_frames.py frame1.png frame2.png ...
Background is read from pixel (5,5). Warm = R-B > 40 (flame + sparks). Flame body = largest warm component.
Smoke = darker than bg and not warm. Needs numpy, Pillow, scipy."""
import sys, numpy as np
from PIL import Image
from scipy import ndimage as ndi
def measure(path):
    a = np.array(Image.open(path).convert('RGB')).astype(int)
    bg = a[5, 5]
    warm = (a[..., 0] - a[..., 2]) > 40
    dark = (np.abs(a - bg).sum(2) > 6) & ~warm & (a.sum(2) < bg.sum() - 3)
    drop = (bg.sum() - a.sum(2)) / 3
    lab, n = ndi.label(warm)
    if n == 0: return dict(path=path, note='no flame')
    sizes = ndi.sum(warm, lab, range(1, n + 1))
    body = lab == (1 + int(np.argmax(sizes)))
    bx = np.nonzero(body.any(0))[0]
    rest = warm & ~body
    sx = np.nonzero(dark.any(0))[0]
    return dict(path=path.split('/')[-1], smoke_px=int(dark.sum()),
                smoke_peak_drop=round(float(drop[dark].max()), 1) if dark.any() else 0.0,
                smoke_left_x=int(sx.min()) if len(sx) else None,
                flame_tail_x=int(bx.min()), flame_head_x=int(bx.max()),
                spark_blobs=int(ndi.label(rest)[1]), spark_px=int(rest.sum()),
                warm_px_ahead_of_head=int(rest[:, bx.max() + 1:].sum()))
if __name__ == '__main__':
    for p in sys.argv[1:]: print(measure(p))
