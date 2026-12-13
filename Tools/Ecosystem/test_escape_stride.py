"""Geometry regressions for CrewPreview seed -1719103292. Offline only.

Reconstruct the measured south-bank and inland poses from serialized scene data.
The candidate samples known surfaces, not arbitrary Unity colliders. A runtime
implementation would also need a real controller sweep and the normal motor.
"""
from pathlib import Path
from functools import lru_cache
import math
import re
import struct
import unittest

ASSETS = Path(__file__).resolve().parents[2] / "Assets"
BANK = (-16.436, -.956, 65.193)
INLAND = (-43.856, .603, 20.287)
STEEP = (-26.171, 3.812, 22.195)
LIMIT = -.92
RADIUS, HEIGHT = .11, .43246284
STEP = .82
DIRECTIONS = [(math.sin(math.radians(i)), math.cos(math.radians(i))) for i in range(360)]


@lru_cache
def terrain():
    text = (ASSETS / "Art/ForestEnvironment/SouthTerrain.asset").read_text()
    def unpack(field, fmt):
        data = bytes.fromhex(re.search(field + r": (\w+)", text)[1])
        return list(struct.iter_unpack(fmt, data))
    vertices = unpack("_typelessdata", "<fff20x")
    triangles = unpack("m_IndexBuffer", "<HHH")
    # Include a margin around both ends of every tested inland stride.
    return [tuple(vertices[i] for i in tri) for tri in triangles
            if any(abs(vertices[i][0]-pose[0]) < 7 and abs(vertices[i][2]-pose[2]) < 7
                   for i in tri for pose in (INLAND, STEEP))]


@lru_cache
def bank_strip(i):
    # ForestRiverBanks.BuildSide, south direction +1, edge z=62, y=-.05.
    def column(x):
        reach = 2.6 + .76*math.sin(.12*x+1.7) + .34*math.sin(.34*x-1) + .15*math.sin(.79*x+3.6)
        return [(x, -.05, 62), (x, -.2495, 62+.52*reach),
                (x, -.62, 62+reach), (x, -2.75, 69.6)]
    left, right = column(i), column(i+1)
    return [tri for j in range(3) for tri in
            [(left[j], left[j+1], right[j]), (left[j+1], right[j+1], right[j])]]


def surface(x, z):
    for (ax, ay, az), (bx, by, bz), (cx, cy, cz) in (bank_strip(math.floor(x)) if z >= 62 else terrain()):
        det = (bx-ax)*(cz-az) - (bz-az)*(cx-ax)
        u = ((x-ax)*(cz-az) - (z-az)*(cx-ax))/det
        v = ((z-az)*(bx-ax) - (x-ax)*(bz-az))/det
        if min(1-u-v, u, v) >= -1e-7:
            dx = ((by-ay)*(cz-az) - (cy-ay)*(bz-az))/det
            dz = ((cy-ay)*(bx-ax) - (by-ay)*(cx-ax))/det
            return ay+u*(by-ay)+v*(cy-ay), 1/math.sqrt(1+dx*dx+dz*dz)
    raise ValueError("Outside fixture")


@lru_cache
def redwood():
    scene = (ASSETS / "Scenes/LoggingForestBlockout.unity").read_text()
    tree = scene.split("--- !u!1001 &2004964623\n")[1].split("--- !u!1001")[0]
    assert "Approved playable redwood 032" in tree
    props = dict(re.findall(r"propertyPath: (m_\S+)\n +value: ([^\n]+)", tree))
    def prop(key):
        return float(props["m_Local"+key])
    x, y, z = (prop("Position."+axis) for axis in "xyz")
    scale = prop("Scale.x")
    assert scale == prop("Scale.z") and prop("Rotation.x") == prop("Rotation.z") == 0
    w, q = prop("Rotation.w"), prop("Rotation.y")
    collider = tree.split("--- !u!136 &2004964629\n")[1].split("--- !u!")[0]
    assert "m_Center: {x: 0.017, y: 0.5, z: 0}" in collider and "m_Height: 1" in collider
    radius = float(re.search(r"m_Radius: (\S+)", collider)[1])*scale
    return (x+.017*scale*(1-2*q*q), y+radius, z-.034*scale*w*q), radius


def clearance(x, y, z, physical):
    # Both probes are below the lower sphere centre throughout this fixture.
    centre, radius = redwood()
    r = RADIUS if physical else .15
    top = HEIGHT-r if physical else .15*1.28+.13+.72
    return math.dist((x, y+top, z), centre)-radius-r


def stride(start, direction, *, escape=False, blocked=lambda x, z: False, length=STEP):
    """Compare current discrete checks with a conservative escape-only alternative."""
    x, feet, z = start
    dx, dz = direction
    previous = surface(x, z)[0] if escape else feet
    submerged = previous < LIMIT
    gap = clearance(x, feet, z, True)
    if escape and gap <= 0:
        return False
    count = math.ceil(length/(.05 if escape else .15))
    for i in range(1, count+1):
        px, pz = x+dx*length*i/count, z+dz*length*i/count
        y, up = surface(px, pz)
        if up < .788 or abs(y-previous) > .35+.79*length/count or blocked(px, pz):
            return False
        if escape and submerged:
            # Require a strict increase at every sample, including past the cutoff.
            if y <= previous:
                return False
        elif y < LIMIT:
            return False
        next_gap = clearance(px, y, pz, escape)
        if next_gap <= 0 or (escape and not submerged and next_gap < gap):
            return False
        gap, previous = next_gap, y
    return True


class EscapeTests(unittest.TestCase):
    def test_steep_pose_is_separate_from_water_and_clearance(self):
        x, _, z = STEEP
        y, up = surface(x, z)
        self.assertAlmostEqual(y, 3.757407, places=5)
        self.assertAlmostEqual(math.degrees(math.acos(up)), 46.408, places=3)
        # Both old and revised normal-stride spacings remain on the steep face.
        for first in (.82/6, .82/8):
            self.assertTrue(all(surface(x+dx*first, z+dz*first)[1] < .788 for dx, dz in DIRECTIONS))
        # Characterize a downhill line to a level landing. No gameplay exemption.
        samples = [surface(x, z+i*.05) for i in range(1, 100)]
        end = next(i for i, (_, normal) in enumerate(samples) if normal >= .788)
        self.assertTrue(all(a[0] > b[0] for a, b in zip(samples[:end], samples[1:end+1])))
        self.assertGreater(samples[end][0], LIMIT)

    def test_water_locks_both_stride_lengths(self):
        self.assertAlmostEqual(surface(BANK[0], BANK[2])[0], -.97933, places=4)
        for length in (.82, 1.45):
            self.assertFalse(any(stride(BANK, d, length=length) for d in DIRECTIONS))

    def test_uphill_only(self):
        self.assertTrue(stride(BANK, (0, -1), escape=True))
        self.assertFalse(stride(BANK, (0, 1), escape=True))
        for dx, dz in DIRECTIONS:
            if stride(BANK, (dx, dz), escape=True):
                y = surface(BANK[0]+STEP*dx, BANK[2]+STEP*dz)[0]
                self.assertGreater(y, surface(BANK[0], BANK[2])[0])

    def test_inland_clearance(self):
        x, feet, z = INLAND
        y, up = surface(x, z)
        self.assertAlmostEqual(y, .58693, places=4)
        self.assertGreater(up, .98)
        self.assertGreater(clearance(x, feet, z, True), .46)
        self.assertLess(clearance(x, y, z, False), -.1)
        self.assertFalse(any(stride(INLAND, d) for d in DIRECTIONS))
        self.assertTrue(stride(INLAND, (0, 1), escape=True))
        self.assertFalse(stride(INLAND, (0, -1), escape=True))

    def test_no_bypass_of_obstacles_or_new_depth_violation(self):
        self.assertFalse(stride(BANK, (0, -1), escape=True, blocked=lambda x, z: z < 65))
        self.assertFalse(stride(INLAND, (0, 1), escape=True, blocked=lambda x, z: z > 20.5))
        self.assertFalse(stride((-16.436, -.75, 64.6), (0, 1), escape=True))


if __name__ == "__main__":
    unittest.main()
