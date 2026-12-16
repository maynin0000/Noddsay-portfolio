"""Publish the four approved FBX files and their UV textures without remodelling.

Run with Blender in background mode. Final/ is an immutable source snapshot;
Unity outputs can be rebuilt without restoring the superseded proposal models.
"""
import argparse
import hashlib
import json
import shutil
import sys
from pathlib import Path

import bpy


def rgba(value):
    return dict(zip('rgba', map(float, value)))


def unity(value):
    return dict(x=float(value.x), y=float(value.z), z=float(value.y))


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--project', required=True)
    args = parser.parse_args(sys.argv[sys.argv.index('--') + 1:])
    project = Path(args.project).resolve()
    source = project / 'SourceArt/Items'
    final = source / 'Final'
    models = project / 'Assets/_Project/Art/Models/Items/Blender'
    texture_path = 'Assets/_Project/Art/Textures/Items'
    textures = project / texture_path
    final.mkdir(parents=True, exist_ok=True)
    textures.mkdir(parents=True, exist_ok=True)

    manifest_path = source / 'reference-items-final.import.json'
    previous = json.loads(manifest_path.read_text(encoding='utf-8'))
    approved = [item['name'] for item in previous['items']]
    previous_parts = {item['name']: {p['name']: p for p in item['parts']} for item in previous['items']}
    surfaces = {m['name']: m for m in previous['materials']}
    # The saved final manifest is the sole source for material and texture settings.
    # No proposal folders, machine-specific paths or legacy material palettes are used.
    for name in approved:
        if not (final / (name + '.fbx')).is_file():
            raise FileNotFoundError(final / (name + '.fbx'))
    for surface in surfaces.values():
        if surface.get('baseMap'):
            snapshot = final / Path(surface['baseMap']).name
            if not snapshot.is_file():
                raise FileNotFoundError(snapshot)
            shutil.copyfile(snapshot, project / surface['baseMap'])

    items, used, report = [], set(), []
    for name in approved:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        snapshot = final / (name + '.fbx')
        bpy.ops.import_scene.fbx(filepath=str(snapshot), use_custom_normals=True)
        parts, triangle_count = [], 0
        for obj in sorted(bpy.context.scene.objects, key=lambda o: o.name):
            if obj.type != 'MESH':
                continue
            mesh = obj.data
            assert len(mesh.materials) == 1, (name, obj.name, 'Expected a single material per exported part')
            mat = mesh.materials[0]
            used.add(mat.name)
            points = [obj.matrix_world @ v.co for v in mesh.vertices]
            from mathutils import Vector
            low = Vector(tuple(min(p[i] for p in points) for i in range(3)))
            high = Vector(tuple(max(p[i] for p in points) for i in range(3)))
            old = previous_parts.get(name, {}).get(obj.name, {})
            parts.append(dict(name=obj.name, material=mat.name, vertices=[unity(low), unity(high)],
                              colors=old.get('colors', []),
                              flipFaces=old.get('flipFaces', False),
                              castShadows=old.get('castShadows', True), receiveShadows=True))
            triangle_count += sum(len(p.vertices) - 2 for p in mesh.polygons)
            if mat.name not in surfaces:
                bsdf = next(n for n in mat.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
                surfaces[mat.name] = dict(name=mat.name, shader='Universal Render Pipeline/Lit',
                    baseColor=rgba(bsdf.inputs['Base Color'].default_value),
                    emission=rgba((0, 0, 0, 1)), metallic=float(bsdf.inputs['Metallic'].default_value),
                    smoothness=1-float(bsdf.inputs['Roughness'].default_value), glass=False)
            if surfaces[mat.name].get('baseMap'):
                assert mesh.uv_layers, (name, obj.name, 'Missing UV coordinates')
        items.append(dict(name=name, parts=parts))
        # Copy bytes only: retain every existing Unity .meta GUID.
        shutil.copyfile(snapshot, models / snapshot.name)
        report.append(dict(name=name, triangles=triangle_count,
                           sha256=hashlib.sha256(snapshot.read_bytes()).hexdigest(),
                           materials=[p['material'] for p in parts]))
    manifest = dict(schemaVersion=2, coordinateSystem='Unity local, Y up, forward +Z', colorSpace='Linear',
                    items=items, materials=[surfaces[name] for name in sorted(used)])
    (source / 'reference-items-final.import.json').write_text(json.dumps(manifest, indent=2), encoding='utf-8')
    (final / 'selection.json').write_text(json.dumps(dict(
        wings='WingedSkiffV6', siren='SirenConchV10',
        box='Latest clear crystal with outward glyph masks', arrow='Latest short blue-and-gold lightning arrow',
        items=report), indent=2), encoding='utf-8')
    print('FINAL_ITEMS_PUBLISHED', json.dumps(report), flush=True)


if __name__ == '__main__':
    main()
