"""Read one opt-in RexBridgeHaulCheck towPose.bin with Python 3.9+ (stdlib).

TOWPOSE1 schema, little-endian, no alignment. I = signed int32, F = float32,
V = XYZ 3F metres, A = 3x4 row-major 12F affine (implicit final row 0,0,0,1).
S = I byte length followed by UTF-8. Array indices start at zero.

Header: ASCII TOWPOSE1, direction S, head-fit I, tick seconds F, stride I,
  B body count I (cargo root + 14), H solids I, Vn vertices I, N indices I.
  B * (source name S, bind A mapping rest mesh into pivot space)
  H * (name S, body slot I, axis I (-1 sphere, 0/1/2 capsule), local center V,
       local radius F, local height F (0 sphere)). Index identifies duplicate names.
  Vn * rest V (fallen mesh local), Vn * (4I slots, 4F weights), N * I triangles.
Each pose: tow.csv step I, elapsed F, deck world center V (Y is flat top),
  flat half-width F, half-span F, 2 * (rail world min V, max V) in component order.
  B * (Rigidbody world position V, rotation XYZW 4F, source to world A,
       render pivot to cargo A). Body zero's source matrix maps cargo to world.
  H * (shape to world A, world cap center Apoint V, Bpoint V, world radius F).
  Sphere endpoints coincide. These are geometric supports, not measured contacts.
  Vn * actual baked V in cargo space. Same vertex order as rest and weights.
Footer: completion I (-1 crossed, -2 incomplete), pose count I, tow.csv row count I.
A completed crossing can fail deck/rail assertions. Consult result.txt for verdict.
The stride is 10 measured 50 Hz ticks, with one extra terminal pose if off-grid.
5 Hz depth can miss a between-sample peak. Keep tow.csv and deckPair.txt for peaks.

Usage: python Tools/Multiplayer/tow_pose.py PATH/TO/towPose.bin
Import read(path) for replay. world = transform(frame.bodies[0].source, local).
Skinning: sum weight * transform(body.pivot, transform(bind, rest)) in cargo space.
"""
from dataclasses import dataclass
import math
from pathlib import Path
import struct
import sys
from typing import NamedTuple


class Body(NamedTuple):
    position: tuple
    rotation: tuple
    source: tuple
    pivot: tuple


class Support(NamedTuple):
    matrix: tuple
    a: tuple
    b: tuple
    radius: float


class Shape(NamedTuple):
    name: str
    slot: int
    axis: int
    center: tuple
    radius: float
    height: float


@dataclass
class Frame:
    step: int
    time: float
    deck: tuple
    half_width: float
    half_span: float
    rails: tuple
    bodies: list
    supports: list
    vertices: list


@dataclass
class Sweep:
    direction: str
    head_fit: bool
    names: list
    binds: list
    shapes: list
    rest: list
    weights: list
    triangles: list
    frames: list
    samples: int


def transform(m, p):
    x, y, z = p
    return tuple(m[i]*x + m[i+1]*y + m[i+2]*z + m[i+3] for i in (0, 4, 8))


def require(ok, message):
    if not ok:
        raise ValueError(message)


class Reader:
    def __init__(self, raw):
        self.raw = memoryview(raw)
        self.at = 0

    def take(self, size):
        start = self.at
        self.at += size
        require(self.at <= len(self.raw), f"Truncated at byte {start}")
        return self.raw[start:self.at]

    def unpack(self, fmt):
        s = struct.Struct("<" + fmt)
        return s.unpack(self.take(s.size))

    def floats(self, count):
        values = self.unpack(f"{count}f")
        require(all(map(math.isfinite, values)), f"Nonfinite value near byte {self.at}")
        return values

    def label(self):
        size, = self.unpack("i")
        require(0 < size <= 4096, "Invalid label length")
        return bytes(self.take(size)).decode("utf-8")

    def points(self, size):
        points = list(struct.iter_unpack("<3f", self.take(12 * size)))
        require(all(all(map(math.isfinite, p)) for p in points), "Nonfinite vertex")
        return points


def read(path):
    r = Reader(Path(path).read_bytes())
    require(r.take(8) == b"TOWPOSE1", "Unknown sweep version")
    direction = r.label()
    require(direction in ("east-north", "east-south", "west-north", "west-south"), "Bad direction")
    fit, tick, stride, bodies, hulls, verts, indices = r.unpack("if5i")
    require(fit in (0, 1) and abs(tick - .02) < 1e-7 and stride == 10 and bodies == 15 and
            bodies <= hulls <= 512 and 0 < verts <= 1000000 and 0 < indices <= 6000000 and
            indices % 3 == 0, "Unexpected topology or clock")
    names, binds, shapes = [], [], []
    for _ in range(bodies):
        names.append(r.label())
        binds.append(r.floats(12))
    require(len(set(names)) == bodies, "Ambiguous body slots")
    for _ in range(hulls):
        name = r.label()
        slot, axis = r.unpack("2i")
        center = r.floats(3)
        radius, height = r.floats(2)
        require(axis in (-1, 0, 1, 2) and radius > 0 and (height == 0 if axis < 0 else height > 0),
                "Invalid support")
        shapes.append(Shape(name, slot, axis, center, radius, height))
    require({s.slot for s in shapes} == set(range(bodies)), "Unmapped support")
    rest = r.points(verts)
    weights = [(r.unpack("4i"), r.floats(4)) for _ in range(verts)]
    for slots, amounts in weights:
        require(min(slots) >= 0 and max(slots) < bodies and min(amounts) >= 0 and
                abs(sum(amounts)-1) < .001, "Invalid skin binding")
    triangles = list(struct.iter_unpack("<3i", r.take(indices*4)))
    require(all(min(t) >= 0 and max(t) < verts for t in triangles), "Bad triangle")
    frames = []
    while True:
        step, = r.unpack("i")
        if step < 0:
            require(step == -1, "Incomplete crossing")
            count, samples = r.unpack("2i")
            require(r.at == len(r.raw) and count == len(frames) and 1 <= samples <= 2300,
                    "Invalid footer or trailing bytes")
            expected = list(range(0, samples, stride))
            if expected[-1] != samples - 1:
                expected.append(samples - 1)
            require([f.step for f in frames] == expected, "Missing, duplicate or off-grid pose")
            return Sweep(direction, bool(fit), names, binds, shapes, rest, weights, triangles, frames, samples)
        time, = r.floats(1)
        require(step < 2300 and len(frames) < 231 and abs(time - step*tick) < 1e-5, "Bad pose clock")
        deck = r.floats(3)
        width, span = r.floats(2)
        rails = tuple((r.floats(3), r.floats(3)) for _ in range(2))
        require(width > 0 and span > 0 and all(all(a <= b for a, b in zip(lo, hi))
                for lo, hi in rails), "Bad bridge bounds")
        poses = [Body(r.floats(3), r.floats(4), r.floats(12), r.floats(12)) for _ in names]
        require(all(abs(math.hypot(*b.rotation)-1) < .001 for b in poses), "Bad rotation")
        supports = [Support(r.floats(12), r.floats(3), r.floats(3), r.floats(1)[0]) for _ in shapes]
        require(all(s.radius > 0 for s in supports), "Bad support radius")
        frames.append(Frame(step, time, deck, width, span, rails, poses, supports, r.points(verts)))


def depth(frame):
    x, y, z = frame.deck
    peak = 0.
    for point in frame.vertices:
        px, py, pz = transform(frame.bodies[0].source, point)
        if abs(px-x) <= frame.half_width and abs(pz-z) <= frame.half_span:
            peak = max(peak, y-py)
    return peak


if __name__ == "__main__":
    if len(sys.argv) != 2:
        sys.exit("Usage: tow_pose.py PATH/TO/towPose.bin")
    try:
        sweep = read(sys.argv[1])
    except (OSError, ValueError) as error:
        sys.exit(f"Invalid sweep: {error}")
    peak = max(sweep.frames, key=depth)
    print(sweep.direction, "head-fit" if sweep.head_fit else "baseline",
          f"{len(sweep.frames)} poses / {sweep.samples} ticks, {len(sweep.shapes)} supports,",
          f"{len(sweep.rest)} vertices, sampled depth {depth(peak):.6f} m at step {peak.step}")
