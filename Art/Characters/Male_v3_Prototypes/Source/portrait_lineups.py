"""Generate the comparison sheets from finished render PNGs."""
import numpy as np

from portrait_textures import encode_png, load_rgb, rgb


FONT = {
    "A": ("01110", "11011", "10001", "11111", "10001", "10001", "10001"),
    "B": ("11110", "10001", "10001", "11110", "10001", "10001", "11110"),
    "C": ("01111", "11000", "10000", "10000", "10000", "11000", "01111"),
    "D": ("11110", "10011", "10001", "10001", "10001", "10011", "11110"),
    "E": ("11111", "10000", "10000", "11110", "10000", "10000", "11111"),
    "I": ("111", "010", "010", "010", "010", "010", "111"),
    "L": ("10000", "10000", "10000", "10000", "10000", "10000", "11111"),
    "M": ("10001", "11011", "10101", "10101", "10001", "10001", "10001"),
    "N": ("10001", "11001", "11001", "10101", "10011", "10011", "10001"),
    "O": ("01110", "11011", "10001", "10001", "10001", "11011", "01110"),
    "P": ("11110", "10001", "10001", "11110", "10000", "10000", "10000"),
    "R": ("11110", "10001", "10001", "11110", "10100", "10010", "10001"),
    "S": ("01111", "10000", "10000", "01110", "00001", "00001", "11110"),
    "T": ("11111", "00100", "00100", "00100", "00100", "00100", "00100"),
    "U": ("10001", "10001", "10001", "10001", "10001", "11011", "01110"),
    "W": ("10001", "10001", "10001", "10101", "10101", "11011", "10001"),
    "X": ("10001", "10001", "01010", "00100", "01010", "10001", "10001"),
    "1": ("010", "110", "010", "010", "010", "010", "111"),
    "2": ("01110", "10001", "00001", "00010", "00100", "01000", "11111"),
    "4": ("00010", "00110", "01010", "10010", "11111", "00010", "00010"),
    "6": ("01110", "10000", "10000", "11110", "10001", "10001", "01110"),
    "8": ("01110", "10001", "10001", "01110", "10001", "10001", "01110"),
    " ": ("000",) * 7,
}
LABELS = ("A  MINIMAL", "B  ROUND", "C  SWEPT")


def caption(canvas, text, center, top, scale=2, color="#E3E8EB"):
    glyphs = [np.asarray([[c == "1" for c in row] for row in FONT[char]]) for char in text]
    left = center - sum((glyph.shape[1]+1)*scale for glyph in glyphs)//2
    for glyph in glyphs:
        mask = glyph.repeat(scale, axis=0).repeat(scale, axis=1)
        canvas[top:top+mask.shape[0], left:left+mask.shape[1]][mask] = rgb(color)
        left += mask.shape[1]+scale


def resize(source, width, height):
    # Box filtering preserves a one-pixel painted stroke in a distant portrait.
    def axis_box(array, size):
        length = len(array)
        bounds = np.linspace(0, length, size+1)
        indices = bounds.astype(int)
        tail = bounds-indices
        accum = np.concatenate((np.zeros_like(array[:1]), np.cumsum(array, axis=0)))
        sums = accum[indices]+array[np.minimum(indices, length-1)]*tail[:, None, None]
        return np.diff(sums, axis=0)*(size/length)

    return axis_box(axis_box(source, height).transpose(1, 0, 2), width).transpose(1, 0, 2)


def crop(image, rect):
    x0, y0, x1, y1 = rect
    h, w = image.shape[:2]
    return image[round(h*y0):round(h*y1), round(w*x0):round(w*x1)]


def paper(width, height):
    canvas = np.empty((height, width, 3), np.float32)
    canvas[:] = rgb("#23313A")
    return canvas


def save(canvas, path):
    path.write_bytes(encode_png(np.rint(np.clip(canvas, 0, 1)*255).astype(np.uint8)))
    print(f"SHEET {path.name}: {canvas.shape[1]}x{canvas.shape[0]}", flush=True)


def sheet(images, labels, path, width, height):
    edge, gap, label_height = 18, 6, 42
    canvas = paper(2*edge + len(images)*width + (len(images)-1)*gap, 2*edge+height+label_height)
    for i, (portrait, label) in enumerate(zip(images, labels)):
        left = edge+i*(width+gap)
        canvas[edge:edge+height, left:left+width] = resize(portrait, width, height)
        caption(canvas, label, left+width//2, height+edge+16)
    save(canvas, path)


def build_lineups(directory, concept_path):
    front = []
    quarter = []
    for letter in "ABC":
        front.append(crop(load_rgb(directory / f"{letter}_Front.png"), (0.00, 0.135, 1.00, 0.84)))
        quarter.append(crop(load_rgb(directory / f"{letter}_ThreeQuarter.png"),
                            (0.025, 0.135, 0.990, 0.84)))
    sheet(front, LABELS, directory / "Lineup_Front.png", 500, 352)
    sheet(quarter, LABELS, directory / "Lineup_ThreeQuarter.png", 500, 365)
    concept = load_rgb(concept_path)[37:314, 36:374]
    # Extend the source concept crop with its own cream paper at either side
    # so every card retains its original aspect ratio.
    h, w = concept.shape[:2]
    concept_width = round(h * 0.965 / 0.705)
    concept_card = np.broadcast_to(rgb("#F4E6D6"), (h, concept_width, 3)).copy()
    left = (concept_width-w)//2
    concept_card[:, left:left+w] = concept
    sheet([concept_card, *quarter], ("CONCEPT", *LABELS),
          directory / "Lineup_Concept.png", 435, 318)

    # Portrait panels at actual pixel sizes, with the same crop for all variants.
    canvas = paper(556, 296)
    for x, label, portrait in zip((151, 306, 461), "ABC", quarter):
        caption(canvas, label, x, 19)
        for y, size in ((47, 128), (208, 64)):
            height = round(size * portrait.shape[0] / portrait.shape[1])
            top = y + (size-height)//2
            canvas[top:top+height, x-size//2:x+size//2] = resize(portrait, size, height)
    caption(canvas, "128 PX", 46, 101, color="#95C7C2")
    caption(canvas, "64 PX", 46, 231, color="#95C7C2")
    canvas[190:191, 18:538] = rgb("#465862")
    save(canvas, directory / "Lineup_GameSize.png")
