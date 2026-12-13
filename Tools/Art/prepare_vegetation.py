"""Create texture-preserving GLB vegetation LODs with Blender.

Usage: blender --background --factory-startup --python Tools/Art/prepare_vegetation.py
       --python-exit-code 1 -- <source.glb> <output-folder> [--targets L0 L1 L2]

The source is imported once and never saved over. Lower LODs are progressively decimated
copies. Referenced images are reduced in memory to at most 2048 pixels per side; UVs,
materials, and authored shading are retained as far as the collapse modifier allows.
"""

import argparse
import hashlib
import json
import os
import re
import sys
import traceback
from pathlib import Path

import bpy
from mathutils import Vector


MAX_TEXTURE_DIMENSION = 2048


def log(message):
    print("[prepare_vegetation] " + str(message), flush=True)


def parse_arguments():
    if "--" not in sys.argv:
        raise ValueError("Pass a source GLB and output folder after Blender's -- separator.")
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--targets", nargs=3, type=int, metavar=("LOD0", "LOD1", "LOD2"),
                        help="Optional triangle targets; levels below source count are decimated.")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    source = args.source.expanduser().resolve()
    output = args.output.expanduser().resolve()
    if not source.is_file() or source.suffix.lower() != ".glb":
        raise FileNotFoundError("Source must be an existing binary glTF: " + str(source))
    if source.stat().st_size > 32 * 1024 * 1024:
        raise ValueError("Refusing a source GLB larger than 32 MiB; use the approved lightweight replacement, not the archived high-density source.")
    return source, output, args.targets


def sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def mesh_stats(obj):
    mesh = obj.data
    mesh.calc_loop_triangles()
    if len(mesh.vertices) == 0:
        raise ValueError("Imported mesh has no vertices: " + obj.name)
    first = obj.matrix_world @ mesh.vertices[0].co
    low = first.copy()
    high = first.copy()
    for index in range(1, len(mesh.vertices)):
        vertex = mesh.vertices[index]
        point = obj.matrix_world @ vertex.co
        for axis in range(3):
            low[axis] = min(low[axis], point[axis])
            high[axis] = max(high[axis], point[axis])
    return {
        "vertices": len(mesh.vertices),
        "triangles": len(mesh.loop_triangles),
        "bounds_min": [round(v, 6) for v in low],
        "bounds_max": [round(v, 6) for v in high],
        "bounds_size": [round(v, 6) for v in high - low],
        "materials": [mat.name if mat else None for mat in mesh.materials],
    }


def mesh_images(objects):
    found = {}
    for obj in objects:
        for material in obj.data.materials:
            if not material or not material.use_nodes or not material.node_tree:
                continue
            for node in material.node_tree.nodes:
                image = getattr(node, "image", None)
                if image:
                    found[image.as_pointer()] = image
    return list(found.values())


def image_record(image):
    return {"name": image.name, "width": int(image.size[0]), "height": int(image.size[1]),
            "source": image.source, "packed": bool(image.packed_file)}


def resize_images(images):
    result = []
    for image in images:
        before = image_record(image)
        longest = max(before["width"], before["height"])
        if image.has_data and longest > MAX_TEXTURE_DIMENSION:
            factor = MAX_TEXTURE_DIMENSION / float(longest)
            image.scale(max(1, round(before["width"] * factor)), max(1, round(before["height"] * factor)))
        after = image_record(image)
        result.append({"before": before, "after": after})
        log("Texture " + image.name + ": " + str(before["width"]) + "x" + str(before["height"]) +
            " -> " + str(after["width"]) + "x" + str(after["height"]))
    return result


def default_targets(asset_name, triangle_count):
    name = asset_name.lower()
    if name == "fern":
        return [triangle_count, min(triangle_count, 1200), min(triangle_count, 350)]
    if name == "redwood":
        return [triangle_count, min(triangle_count, 1800), min(triangle_count, 700)]
    return [triangle_count, max(1, int(triangle_count * 0.35)), max(1, int(triangle_count * 0.1))]


def copy_mesh_object(source, name, collection):
    obj = source.copy()
    obj.data = source.data.copy()
    obj.name = name
    obj.data.name = name + "Mesh"
    collection.objects.link(obj)
    return obj


def collapse_to_target(obj, target):
    current = mesh_stats(obj)["triangles"]
    if current <= target:
        return current
    modifier = obj.modifiers.new("LOD collapse", "DECIMATE")
    modifier.decimate_type = "COLLAPSE"
    modifier.ratio = max(0.0001, min(1.0, target / float(current)))
    if hasattr(modifier, "use_collapse_triangulate"):
        modifier.use_collapse_triangulate = True
    delimiter = modifier.bl_rna.properties.get("delimit")
    if delimiter is not None:
        available = {item.identifier for item in delimiter.enum_items}
        values = available.intersection({"UV", "MATERIAL"})
        if values:
            modifier.delimit = values
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.modifier_apply(modifier=modifier.name)
    # Collapse ratios are estimates. Refine an overshoot without attempting to restore triangles.
    for _ in range(2):
        actual = mesh_stats(obj)["triangles"]
        if actual <= int(target * 1.12):
            break
        extra = obj.modifiers.new("LOD target refinement", "DECIMATE")
        extra.decimate_type = "COLLAPSE"
        extra.ratio = max(0.0001, min(1.0, target / float(actual)))
        if hasattr(extra, "use_collapse_triangulate"):
            extra.use_collapse_triangulate = True
        bpy.ops.object.modifier_apply(modifier=extra.name)
    return mesh_stats(obj)["triangles"]


def export_mesh(obj, path):
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    operator = bpy.ops.export_scene.gltf
    supported = {prop.identifier for prop in operator.get_rna_type().properties}
    requested = {
        "export_format": "GLB", "use_selection": True, "export_apply": True,
        "export_texcoords": True, "export_normals": True, "export_materials": "EXPORT",
        "export_image_format": "AUTO", "export_animations": False,
        "export_cameras": False, "export_lights": False,
    }
    operator(filepath=str(path), **{k: v for k, v in requested.items() if k in supported})
    if not path.is_file() or path.stat().st_size == 0:
        raise IOError("GLB exporter produced no output at " + str(path))


def flush_report(path, report):
    temporary = path.with_suffix(path.suffix + ".tmp")
    with open(temporary, "w", encoding="utf-8", newline="\n") as stream:
        json.dump(report, stream, indent=2, ensure_ascii=False)
        stream.write("\n")
        stream.flush()
        os.fsync(stream.fileno())
    os.replace(temporary, path)


def run():
    source_path, output_folder, explicit_targets = parse_arguments()
    output_folder.mkdir(parents=True, exist_ok=True)
    asset_name = re.sub(r"\s*\(\d+\)$", "", source_path.stem).lower()
    report_path = output_folder / (asset_name + "_lod_report.json")
    report = {"status": "started", "source": str(source_path),
              "source_bytes": source_path.stat().st_size, "source_sha256": sha256_file(source_path),
              "textures": [], "source_mesh": None, "target_triangles": None, "lods": [], "error": None}
    flush_report(report_path, report)
    try:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        before = {obj.as_pointer() for obj in bpy.data.objects}
        log("Importing " + str(source_path))
        bpy.ops.import_scene.gltf(filepath=str(source_path))
        imported = [obj for obj in bpy.data.objects if obj.as_pointer() not in before]
        meshes = [obj for obj in imported if obj.type == "MESH"]
        if len(meshes) != 1:
            raise ValueError("Expected one mesh object in this vegetation GLB; got " + str(len(meshes)))

        original = meshes[0]
        original.name = asset_name + "_Source"
        original.data.name = asset_name + "_SourceMesh"
        report["source_mesh"] = mesh_stats(original)
        report["textures"] = resize_images(mesh_images([original]))
        targets = explicit_targets or default_targets(asset_name, report["source_mesh"]["triangles"])
        if any(target <= 0 for target in targets):
            raise ValueError("Triangle targets must all be positive integers.")
        report["target_triangles"] = targets
        flush_report(report_path, report)
        log("Source: " + str(report["source_mesh"]["vertices"]) + " vertices, " +
            str(report["source_mesh"]["triangles"]) + " triangles; targets " + str(targets))

        collection = bpy.context.scene.collection
        previous = original
        for level, target in enumerate(targets):
            name = asset_name + "_LOD" + str(level)
            obj = copy_mesh_object(previous, name, collection)
            actual = collapse_to_target(obj, target)
            path = output_folder / (name + ".glb")
            if path.resolve() == source_path:
                raise ValueError("Output path would overwrite the source GLB.")
            export_mesh(obj, path)
            entry = {"name": name, "file": path.name, "target_triangles": target,
                     "mesh": mesh_stats(obj), "glb_bytes": path.stat().st_size,
                     "reduction_from_source": round(1.0 - actual / float(report["source_mesh"]["triangles"]), 6)}
            report["lods"].append(entry)
            flush_report(report_path, report)
            log("Wrote " + path.name + ": " + str(entry["mesh"]["vertices"]) + " vertices, " +
                str(actual) + " triangles, " + str(entry["glb_bytes"]) + " bytes")
            previous = obj
        report["status"] = "complete"
        flush_report(report_path, report)
        log("Completed. Report: " + str(report_path))
    except Exception as error:
        report["status"] = "failed"
        report["error"] = str(error)
        flush_report(report_path, report)
        raise


if __name__ == "__main__":
    try:
        run()
    except Exception:
        traceback.print_exc(file=sys.stderr)
        sys.exit(1)
