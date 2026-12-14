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
# WildlifePreview -1539486963. IDs are specific to this run.
SLOPES = {24: (-34.454, 4.955, 20.973), 25: (-24.274, 1.524, 24.290)}
FLATS = {26: (-56.576, -.035, 48.471), 27: (-68.951, -.050, 42.651)}
OUTCROP_25 = (-37.105, 2.976, 17.217)  # NightAfterOutcrop seed 647226642
MIN_UP = .788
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
                   for i in tri for pose in (INLAND, STEEP, OUTCROP_25, *SLOPES.values(), *FLATS.values()))]


@lru_cache
def cell(x, z):
    return [tri for tri in terrain()
            if all(min(p[k] for p in tri) <= start+1 and max(p[k] for p in tri) >= start
                   for k, start in ((0, x), (2, z)))]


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


def surface(x, z, *, face=False):
    for (ax, ay, az), (bx, by, bz), (cx, cy, cz) in (bank_strip(math.floor(x)) if z >= 62 else cell(math.floor(x), math.floor(z))):
        det = (bx-ax)*(cz-az) - (bz-az)*(cx-ax)
        u = ((x-ax)*(cz-az) - (z-az)*(cx-ax))/det
        v = ((z-az)*(bx-ax) - (x-ax)*(bz-az))/det
        if min(1-u-v, u, v) >= -1e-7:
            if face:
                return {(ax, ay, az), (bx, by, bz), (cx, cy, cz)}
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


def downhill(start, direction, *, ground=surface, blocked=lambda x, z: False):
    """Offline feasibility only. Check a whole descent before allowing its first step."""
    x, feet, z = start
    dx, dz = direction
    try:
        y, up = ground(x, z)
    except ValueError:
        return None
    if up >= MIN_UP or abs(feet-y) > RADIUS or y <= -.62 or blocked(x, z):
        return None
    for step in range(1, 101):
        length = .05*step
        px, pz = x+dx*length, z+dz*length
        try:
            lower, normal = ground(px, pz)
        except ValueError:
            return None
        if not (0 < y-lower <= .35+.79*.05 and lower > -.62) or blocked(px, pz):
            return None
        if normal >= MIN_UP:
            return length, lower
        y = lower
    return None


class EscapeTests(unittest.TestCase):
    def test_outcrop_25_diagonal_landing(self):
        x, _, z = OUTCROP_25
        h, up = surface(x, z)
        self.assertAlmostEqual(h, 2.9239144, places=6)
        self.assertAlmostEqual(math.degrees(math.acos(up)), 41.553, places=3)
        yaw = math.atan2(h-surface(x+.001, z)[0], h-surface(x, z+.001)[0])
        def sample(offset, distance):
            theta = yaw + math.radians(offset)
            return surface(x+distance*math.sin(theta), z+distance*math.cos(theta))
        for offset in (0, 32, -32, 64, -64, -77):
            self.assertTrue(all(sample(offset, min(.05*i, .82))[1] < MIN_UP for i in range(1, 18)))
        for offset in (90, -90):
            self.assertAlmostEqual(sample(offset, .05)[0], h, places=7)
        path = [sample(77, i*.05) for i in range(12)]
        self.assertTrue(all(a[0] > b[0] for a,b in zip(path, path[1:])))
        self.assertTrue(all(n < MIN_UP for _, n in path[:8]))
        self.assertTrue(all(n >= MIN_UP for _, n in path[8:]))
        self.assertAlmostEqual(path[8][0], 2.838179, places=5)

    def test_after_stride_slopes_and_flat_controls(self):
        for i, pose in {**SLOPES, **FLATS}.items():
            x, _, z = pose
            passing = sum(surface(x+dx*.1025, z+dz*.1025)[1] >= MIN_UP for dx, dz in DIRECTIONS)
            self.assertEqual(passing, 0 if i in SLOPES else 360, i)
            if i in SLOPES:
                angle = math.degrees(math.acos(surface(x, z)[1]))
                self.assertAlmostEqual(angle, {24: 38.291, 25: 41.593}[i], places=3)
            else:
                self.assertFalse(any(downhill(pose, d) for d in DIRECTIONS))

    def test_downhill_routes(self):
        for pose in (STEEP, *SLOPES.values()):
            routes = [d for d in DIRECTIONS if downhill(pose, d)]
            self.assertTrue(routes, pose)
            self.assertFalse(downhill(pose, tuple(-v for v in routes[0])))
            self.assertFalse(downhill(pose, routes[0], blocked=lambda x,z: (x,z) != pose[::2]))

    def test_continuous_descent_across_shared_edge(self):
        # Each straight route crosses exactly two adjacent planar triangles.
        # Check the exact seam height as well as the sampled route, continuing
        # past the first legal point to leave room for the controller radius.
        for i, direction in ((24, (-1, 0)), (25, (0, 1))):
            x, _, z = SLOPES[i]
            dx, dz = direction
            end = downhill(SLOPES[i], direction)[0] + RADIUS
            ex, ez = x+dx*end, z+dz*end
            a, b = surface(x, z, face=True) & surface(ex, ez, face=True)
            axis = 2 if dx else 0
            ratio = ((z if dx else x)-a[axis])/(b[axis]-a[axis])
            self.assertTrue(0 < ratio < 1)
            sx, sy, sz = (u+ratio*(v-u) for u, v in zip(a, b))
            self.assertTrue(0 < (sx-x)*dx+(sz-z)*dz < end)
            self.assertTrue(surface(x, z)[0] > sy > surface(ex, ez)[0] > -.62)
            self.assertGreaterEqual(surface(ex, ez)[1], MIN_UP)

    def test_reject_unsafe_descent_before_moving(self):
        for heights in ([0, -.04, -.03], [0, -.04, -.04], [0, -.04, -.5],
                        [0, -.3, -.63], [0, -.04, None], [-.005*i for i in range(102)]):
            def profile(x, z):
                i = round(z/.05)
                if heights[i] is None:
                    raise ValueError("missing support")
                return heights[i], 1 if i == len(heights)-1 else .7
            self.assertIsNone(downhill((0, 0, 0), (0, 1), ground=profile))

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
