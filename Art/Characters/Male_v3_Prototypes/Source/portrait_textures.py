"""Raster artwork in front-projection and ear-bowl UV space."""
import math
import struct
import zlib

import bpy
import numpy as np


FACE_X = (-1.08, 1.08)
FACE_Z = (0.40, 1.87)
SKIN = "#D98043"
ROSE = "#CB785B"
BOWL = "#A96E63"
INK = "#302123"
BROW = "#41251F"
HIGHLIGHT = "#FBE0AA"
MARK = "#91E2DA"


def rgb(hex_code):
    return np.array([int(hex_code[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)


def linear_color(hex_code):
    color = rgb(hex_code)
    values = np.where(color > 0.04045, ((color + 0.055) / 1.055) ** 2.4, color / 12.92)
    return (*values.tolist(), 1.0)


def encode_png(pixels):
    """Encode top-down RGB or RGBA uint8 data with an sRGB tag."""
    height, width, channels = pixels.shape

    def chunk(tag, data):
        return (struct.pack(">I", len(data)) + tag + data
                + struct.pack(">I", zlib.crc32(tag + data)))

    rows = b"".join(b"\x00" + row.tobytes() for row in pixels)
    return (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8,
                                         {3: 2, 4: 6}[channels], 0, 0, 0))
            + chunk(b"sRGB", b"\x00")
            + chunk(b"IDAT", zlib.compress(rows, 6))
            + chunk(b"IEND", b""))


class Paint:
    def __init__(self, width, height, x_range, y_range, color):
        self.x_range, self.y_range = x_range, y_range
        self.dx = (x_range[1] - x_range[0]) / width
        self.dy = (y_range[1] - y_range[0]) / height
        self.x = x_range[0] + (np.arange(width, dtype=np.float32) + 0.5) * self.dx
        self.y = y_range[0] + (np.arange(height, dtype=np.float32) + 0.5) * self.dy
        self.color = np.broadcast_to(rgb(color), (height, width, 3)).copy()
        self.glow = np.zeros((height, width), np.float32)
        self.aa = max(self.dx, self.dy)

    def _region(self, left, right, bottom, top):
        x = slice(*np.searchsorted(self.x, [left - self.aa, right + self.aa]))
        y = slice(*np.searchsorted(self.y, [bottom - self.aa, top + self.aa]))
        return y, x

    def _blend(self, region, coverage, color, glow=0):
        base = self.color[region]
        base += (rgb(color) - base) * coverage[..., None]
        if glow:
            target = self.glow[region]
            np.maximum(target, coverage * glow, out=target)

    def wash(self, center, size, color, strength):
        x = (self.x[None, :] - center[0]) / size[0]
        y = (self.y[:, None] - center[1]) / size[1]
        self._blend(np.s_[:, :], np.exp(-x*x-y*y) * strength, color)

    def oval_mask(self, center, size, angle, bounds, almond=0):
        x = self.x[bounds[1]][None, :] - center[0]
        y = self.y[bounds[0]][:, None] - center[1]
        u = (x * math.cos(angle) + y * math.sin(angle)) / size[0]
        v = (-x * math.sin(angle) + y * math.cos(angle)) / size[1]
        v = v / (1 - almond * np.minimum(np.abs(u), 1))
        distance = (1 - np.sqrt(u*u + v*v)) * min(size)
        return np.clip(0.5 + distance / self.aa, 0, 1)

    def oval(self, center, size, color, angle=0, almond=0, crescent=None):
        bound = 1.35 * max(size)
        x, y = center
        region = self._region(x-bound, x+bound, y-bound, y+bound)
        mask = self.oval_mask(center, size, angle, region, almond)
        self._blend(region, mask, color)
        if crescent:
            # A flat cream edge left by shifting a smaller, painted dark oval.
            offset, fill = crescent
            interior = self.oval_mask((x+offset[0], y+offset[1]), fill, angle, region, almond)
            self._blend(region, np.minimum(mask, interior), INK)

    def stroke(self, paths, width, color, glow=0, taper=0.45):
        """Paint rounded, softly tapered cubic strokes at pixel coverage."""
        t = np.linspace(0, 1, 28, dtype=np.float32)[:, None]
        for path in paths:
            p0, p1, p2, p3 = np.asarray(path, dtype=np.float32)
            points = (1-t)**3*p0 + 3*(1-t)**2*t*p1 + 3*(1-t)*t*t*p2 + t**3*p3
            envelope = np.maximum(0, np.sin(np.pi * t[:, 0]))
            radii = width / 2 * (taper + (1-taper) * envelope**0.55)
            region = self._region(points[:, 0].min()-width, points[:, 0].max()+width,
                                  points[:, 1].min()-width, points[:, 1].max()+width)
            x = self.x[region[1]][None, :]
            y = self.y[region[0]][:, None]
            distance = np.full((y.size, x.size), -1, np.float32)
            for start, end, r0, r1 in zip(points[:-1], points[1:], radii[:-1], radii[1:]):
                dx, dy = end - start
                u, v = x - start[0], y - start[1]
                along = np.clip((u*dx + v*dy) / (dx*dx + dy*dy), 0, 1)
                signed = r0 + (r1-r0)*along - np.hypot(u-dx*along, v-dy*along)
                np.maximum(distance, signed, out=distance)
            self._blend(region, np.clip(0.5 + distance/self.aa, 0, 1), color, glow)

    def pack(self, name):
        rgba = np.concatenate((self.color, self.glow[..., None]), axis=2)
        png = encode_png(np.rint(rgba[::-1] * 255).astype(np.uint8))
        height, width = self.glow.shape
        image = bpy.data.images.new(name, width, height)
        image.source = "FILE"
        image.filepath = f"//{name}.png"
        image.alpha_mode = "CHANNEL_PACKED"
        image.pack(data=png, data_len=len(png))
        return image


# Positions are in cage units. All highlights point in the same direction.
FACES = {
    "A": dict(eye=(0.366, 1.225), eye_size=(0.079, 0.114), tilt=0.035, almond=0,
              brow=((0.261, 1.407), (0.313, 1.458), (0.408, 1.469), (0.475, 1.425)),
              brow_width=0.058, smile=0.198, mouth=0.869, smile_depth=0.085),
    "B": dict(eye=(0.389, 1.239), eye_size=(0.147, 0.151), tilt=0.12, almond=0.05,
              brow=((0.244, 1.429), (0.323, 1.505), (0.460, 1.517), (0.537, 1.453)),
              brow_width=0.091, smile=0.285, mouth=0.874, smile_depth=0.111),
    "C": dict(eye=(0.381, 1.253), eye_size=(0.129, 0.111), tilt=0.23, almond=0.20,
              brow=((0.247, 1.425), (0.315, 1.473), (0.433, 1.524), (0.531, 1.490)),
              brow_width=0.060, smile=0.233, mouth=0.885, smile_depth=0.073),
}


def face_map(preset):
    spec = FACES[preset]
    paint = Paint(1280, 960, FACE_X, FACE_Z, SKIN)
    # Compensate for the studio's soft fill and AgX when matching the concept tan.
    paint.wash((0.0, 1.27), (0.72, 0.53), "#EE9B52", 0.75)
    paint.wash((0.0, 1.071), (0.170, 0.104), "#D48758", 0.43)
    for side in (-1, 1):
        paint.wash((side * 0.63, 1.034), (0.27, 0.166), ROSE, 0.58)
        center = (side * spec["eye"][0], spec["eye"][1])
        size = spec["eye_size"]
        tilt = side * spec["tilt"]
        if preset == "A":
            paint.oval(center, size, INK, tilt)
        else:
            # Cream forms one narrow off-center crescent, with no iris rings.
            shift = (-0.023 if preset == "B" else -0.021, 0.018)
            paint.oval(center, size, HIGHLIGHT, tilt, spec["almond"],
                       crescent=(shift, (size[0] * 1.02, size[1] * 0.99)))
        point = (center[0] - size[0] * 0.32, center[1] + size[1] * 0.37)
        paint.oval(point, (0.023, 0.022) if preset == "A" else (0.026, 0.025),
                   "#FFF1D5")
        paint.stroke([[(side*x, z) for x, z in spec["brow"]]], spec["brow_width"],
                     BROW, taper=0.47 if preset == "C" else 0.62)

        # Parallel curls around the cheekbone, with broader, tapered tails.
        cheek = {
            "A": (0.009, 0.000),
            "B": (0.029, -0.012),
            "C": (-0.019, 0.009),
        }[preset]
        curls = [
            ((0.546, 0.842), (0.490, 0.937), (0.620, 0.981), (0.576, 1.045)),
            ((0.576, 1.045), (0.546, 1.090), (0.606, 1.140), (0.651, 1.109)),
            ((0.649, 0.867), (0.593, 0.949), (0.762, 0.997), (0.696, 1.086)),
            ((0.696, 1.086), (0.676, 1.116), (0.719, 1.147), (0.751, 1.123)),
            ((0.746, 0.924), (0.723, 0.974), (0.802, 1.009), (0.791, 1.052)),
        ]
        curls = [[(side*(x+cheek[0]), z+cheek[1]) for x, z in path] for path in curls]
        paint.stroke(curls[:2], 0.032, MARK, glow=0.86, taper=0.76)
        paint.stroke(curls[2:4], 0.025, MARK, glow=0.78, taper=0.72)
        paint.stroke(curls[4:], 0.019, MARK, glow=0.65)

    w, z, depth = spec["smile"], spec["mouth"], spec["smile_depth"]
    paint.stroke([((-w, z), (-w * 0.54, z-depth), (w * 0.52, z-depth * 0.86),
                   (w, z+0.016))], 0.037 if preset == "B" else 0.033, "#693A34", taper=0.50)
    return paint.pack(f"{preset}_Face")


def ear_map():
    paint = Paint(768, 512, (0, 1), (0, 1), SKIN)
    paint.wash((0.52, 0.5), (0.29, 0.39), BOWL, 0.89)
    curls = [
        ((0.19, 0.42), (0.30, 0.28), (0.52, 0.33), (0.53, 0.53)),
        ((0.53, 0.53), (0.54, 0.71), (0.32, 0.72), (0.36, 0.54)),
        ((0.36, 0.54), (0.38, 0.47), (0.44, 0.49), (0.44, 0.55)),
        ((0.51, 0.37), (0.59, 0.39), (0.64, 0.48), (0.64, 0.58)),
        ((0.64, 0.58), (0.65, 0.68), (0.74, 0.68), (0.78, 0.59)),
        ((0.71, 0.44), (0.75, 0.46), (0.81, 0.52), (0.88, 0.53)),
    ]
    paint.stroke(curls[:3], 0.054, MARK, glow=0.88, taper=0.71)
    paint.stroke(curls[3:5], 0.046, MARK, glow=0.78, taper=0.76)
    paint.stroke(curls[5:], 0.037, MARK, glow=0.67, taper=0.60)
    return paint.pack("Ear_Swirls")


def load_rgb(path):
    image = bpy.data.images.load(str(path), check_existing=False)
    width, height = image.size
    raw = np.empty(width * height * 4, np.float32)
    image.pixels.foreach_get(raw)
    bpy.data.images.remove(image)
    return raw.reshape(height, width, 4)[::-1, :, :3]
