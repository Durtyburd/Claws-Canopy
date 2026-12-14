"""Saved east bridge geometry only. No PhysX, bank terrain or AI simulation."""
import math
from pathlib import Path
import re
import struct
import unittest


ASSETS = Path(__file__).resolve().parents[2] / "Assets"


def field(block, key):
    return re.search(r"^ +" + key + r": (.+)$", block, re.M)[1]


def vector(block, key):
    return tuple(float(v.split(": ")[1]) for v in field(block, key)[1:-1].split(", "))


def triangles(mesh):
    data = bytes.fromhex(field(mesh, "_typelessdata"))
    indices = bytes.fromhex(field(mesh, "m_IndexBuffer"))
    if field(mesh, "m_IndexFormat") != "0" or len(data) != 24 * int(field(mesh, "m_VertexCount")):
        raise ValueError("Review Road_7 vertex/index layout")
    for tri in struct.iter_unpack("<HHH", indices):
        yield tuple(struct.unpack_from("<fff", data, i * 24) for i in tri)


def support(faces, x, z):
    for (ax, ay, az), (bx, by, bz), (cx, cy, cz) in faces:
        det = (bz-cz)*(ax-cx) + (cx-bx)*(az-cz)
        u = ((bz-cz)*(x-cx) + (cx-bx)*(z-cz)) / det
        v = ((cz-az)*(x-cx) + (ax-cx)*(z-cz)) / det
        if min(u, v, 1-u-v) >= -1e-9:
            return u*ay + v*by + (1-u-v)*cy
    return None


class EastTrestle(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        scene = (ASSETS / "Scenes/LoggingForestBlockout.unity").read_text()
        blocks = {}
        for entry in scene.split("\n--- !u!")[1:]:
            header, _, body = entry.partition("\n")
            if header.split()[0] in ("1", "4", "64", "65"):
                blocks[header.split("&")[1]] = body

        def components(obj, kind):
            return [blocks[i] for i in re.findall(r"component: {fileID: (\d+)}", obj)
                    if i in blocks and blocks[i].startswith(kind + ":")]

        road, = [b for b in blocks.values() if "\n  m_Name: Dirt route - East bridge\n" in b]
        transform, = components(road, "Transform")
        children = transform.split("  m_Children:")[1].split("  m_Father:")[0]
        spans = [blocks[i] for i in re.findall(r"fileID: (\d+)", children)]
        objects = [(t, blocks[re.search(r"m_GameObject: {fileID: (\d+)}", t)[1]]) for t in spans]
        (cls.span, cls.timber), = [(t, o) for t, o in objects if field(o, "m_Name") == "Timber trestle"]
        cls.parents = []
        while transform:
            cls.parents.append(transform)
            transform = blocks.get(re.search(r"m_Father: {fileID: (\d+)}", transform)[1])
        cls.road = road
        cls.deck, = components(road, "MeshCollider")
        cls.boxes = components(cls.timber, "BoxCollider")
        mesh = ASSETS / "Art/ForestEnvironment/RoadMeshes/Road_7.asset"
        cls.guid = re.search(r"guid: (\w+)", mesh.with_suffix(".asset.meta").read_text())[1]
        cls.faces = list(triangles(mesh.read_text()))
        prefab = (ASSETS / "Prefabs/Prototype/Resources/PachycephalosaurusTarget.prefab").read_text()
        cls.motor = prefab.split("\nCharacterController:\n")[1].split("\n---")[0]
        cls.radius = float(field(cls.motor, "m_Radius"))
        cls.skin = float(field(cls.motor, "m_SkinWidth"))
        cls.height = float(field(cls.motor, "m_Height"))
        cls.rails = []
        for box in cls.boxes:
            cls.rails.append(tuple((p+c-s/2, p+c+s/2) for p, c, s in zip(
                vector(cls.span, "m_LocalPosition"), vector(box, "m_Center"), vector(box, "m_Size"))))
        cls.rails.sort()

    def test_saved_colliders(self):
        for obj in self.road, self.timber:
            self.assertEqual(field(obj, "m_IsActive"), "1")
        for t in [self.span, *self.parents]:
            self.assertEqual(vector(t, "m_LocalRotation"), (0, 0, 0, 1))
            self.assertEqual(vector(t, "m_LocalScale"), (1, 1, 1))
        for t in self.parents:
            self.assertEqual(vector(t, "m_LocalPosition"), (0, 0, 0))
        self.assertIn(self.guid, field(self.deck, "m_Mesh"))
        for collider in [self.deck, *self.boxes]:
            self.assertEqual(field(collider, "m_IsTrigger"), "0")
            self.assertEqual(field(collider, "m_Enabled"), "1")
        self.assertEqual(len(self.rails), 2)
        for rail, x in zip(self.rails, [(58.505, 58.815), (71.185, 71.495)]):
            for bounds, expected in zip(rail, (x, (.1352, 1.2552), (59.65, 80.35))):
                for value, target in zip(bounds, expected):
                    self.assertAlmostEqual(value, target)
        self.assertEqual(vector(self.motor, "m_Center"), (0, self.height/2, 0))
        self.assertAlmostEqual(self.radius, .45)
        self.assertAlmostEqual(self.skin, .045)

    def gap(self, pose, rail):
        # Distance from upright capsule axis to box, less nominal radius.
        x, y, z = pose
        axis = ((x, x), (y+self.radius, y+self.height-self.radius), (z, z))
        return math.hypot(*(max(lo-b, a-hi, 0) for (a, b), (lo, hi) in zip(axis, rail))) - self.radius

    def test_recorded_flee_approach(self):
        # Seed 647226642, Pachy #28, night.csv 561.40 through 564.41.
        # Straight chords between observations, not reconstructed frame paths.
        outside = (73.978, -.005, 61.441)
        inside = (69.270, .190, 64.351)
        middle = (63.997, .190, 66.271)
        old = (58.728, .190, 68.201)
        west, east = self.rails
        for pose in outside, inside, middle:
            for rail in self.rails:
                self.assertGreater(self.gap(pose, rail), self.skin)
        self.assertLess(self.gap(old, west), 0)
        for start, end, rail in [(outside, inside, east), (middle, old, west)]:
            # Both chords head west. The last sample enters only part of the box.
            fraction = (rail[0][1]-start[0]) / (end[0]-start[0])
            self.assertTrue(0 < fraction < 1)
            crossing = tuple(a+(b-a)*fraction for a, b in zip(start, end))
            self.assertLess(self.gap(crossing, rail), 0)

    def test_bridge_turn_shoulder(self):
        code = (ASSETS / "Scripts/Prototype/WildlifeCheck.cs").read_text()
        check = code.split("void CheckBridgeTurn(")[1].split("finally")[0]

        def horizontal(name):
            args = re.search(name + r"\s*=\s*new Vector3\(([^)]+)\)", check)[1]
            x, _, z = (float(s.strip().rstrip("f")) for s in args.split(","))
            return x, z

        x, z = horizontal("start")
        dx, dz = horizontal("outward")
        sx, sz = horizontal("safe")
        self.assertEqual((x, z), (57.01, 70.16512))
        # Representative night-moves.csv request at 564.9572, relocated onto road.
        self.assertEqual((dx, dz), (-.0183221, .01855439))
        self.assertEqual((sx, sz), (.110656, -.993859))
        y = support(self.faces, x, z) + self.skin
        self.assertAlmostEqual(y, .01120133, places=6)
        self.assertAlmostEqual(self.gap((x, y, z), self.rails[0]), 1.045)
        # Vertical skin offset projected onto the sloped shoulder's plane.
        slope = (support(self.faces, x+.1, z) - support(self.faces, x, z)) / .1
        clearance = (self.radius+self.skin)/math.hypot(1, slope) - self.radius
        self.assertAlmostEqual(clearance, .04147, places=5)
        self.assertIsNone(support(self.faces, x+dx, z+dz))
        for distance in (math.hypot(dx, dz), .35, 1.45):
            px, pz = x+distance*sx/math.hypot(sx, sz), z+distance*sz/math.hypot(sx, sz)
            self.assertGreater(px, x)
            self.assertLess(pz, z)
            feet = support(self.faces, px, pz) + self.skin
            for rail in self.rails:
                self.assertGreater(self.gap((px, feet, pz), rail), self.skin)
