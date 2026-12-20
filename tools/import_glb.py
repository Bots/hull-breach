#!/usr/bin/env python3
"""Turn a Sketchfab .glb into something Unity imports without a glTF package.

    python3 tools/import_glb.py <model.glb> <name> [--max-tex 2048] [--length 1.2]

Writes unity/HullBreach/Assets/Art/ThirdParty/Sketchfab/<name>/:
  <name>.obj          every mesh baked into one file (node transforms applied), one group
                      per material so Unity gives each material its own submesh
  textures/           the glTF images (shrunk to --max-tex), plus an HDRP mask map
                      (R metal, G occlusion, A smoothness) built from each
                      metallic-roughness texture
  materials.json      per material: base colour, normal, mask, emission, alpha mode,
                      read by Editor/SketchfabModels.cs to make HDRP/Lit materials

Needs numpy and Pillow.
"""
import argparse
import io
import json
import os
import struct

import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "unity", "HullBreach", "Assets", "Art", "ThirdParty", "Sketchfab")

COMPONENTS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}
DTYPES = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}


def read_glb(path):
    data = open(path, "rb").read()
    magic, _, length = struct.unpack("<III", data[:12])
    assert magic == 0x46546C67, "not a glb"
    off, gltf, binary = 12, None, b""
    while off < length:
        size, kind = struct.unpack("<II", data[off:off + 8])
        chunk = data[off + 8:off + 8 + size]
        if kind == 0x4E4F534A:
            gltf = json.loads(chunk)
        elif kind == 0x004E4942:
            binary = chunk
        off += 8 + size
    return gltf, binary


def accessor(gltf, binary, i):
    a = gltf["accessors"][i]
    view = gltf["bufferViews"][a["bufferView"]]
    n = COMPONENTS[a["type"]]
    dt = np.dtype(DTYPES[a["componentType"]])
    start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
    stride = view.get("byteStride", 0) or dt.itemsize * n
    count = a["count"]
    raw = np.frombuffer(binary, dtype=np.uint8, count=stride * (count - 1) + dt.itemsize * n, offset=start)
    rows = np.lib.stride_tricks.as_strided(raw, shape=(count, dt.itemsize * n), strides=(stride, 1))
    out = np.frombuffer(rows.copy().tobytes(), dtype=dt).reshape(count, n).astype(np.float64)
    if a.get("normalized"):
        out /= np.iinfo(dt).max
    return out


def node_matrix(node):
    if "matrix" in node:
        return np.array(node["matrix"], dtype=np.float64).reshape(4, 4).T
    t = np.array(node.get("translation", [0, 0, 0]), dtype=np.float64)
    x, y, z, w = node.get("rotation", [0, 0, 0, 1])
    r = np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)],
    ])
    s = np.array(node.get("scale", [1, 1, 1]), dtype=np.float64)
    m = np.eye(4)
    m[:3, :3] = r * s
    m[:3, 3] = t
    return m


def walk(gltf, i, parent, out):
    node = gltf["nodes"][i]
    m = parent @ node_matrix(node)
    if "mesh" in node:
        out.append((node["mesh"], m))
    for c in node.get("children", []):
        walk(gltf, c, m, out)


def image_bytes(gltf, binary, i):
    img = gltf["images"][i]
    view = gltf["bufferViews"][img["bufferView"]]
    start = view.get("byteOffset", 0)
    return binary[start:start + view["byteLength"]]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("glb")
    ap.add_argument("name")
    ap.add_argument("--max-tex", type=int, default=2048)
    ap.add_argument("--length", type=float, default=0, help="scale so the longest side is this many metres")
    args = ap.parse_args()

    gltf, binary = read_glb(args.glb)
    out_dir = os.path.join(ROOT, args.name)
    tex_dir = os.path.join(out_dir, "textures")
    os.makedirs(tex_dir, exist_ok=True)

    scene = gltf["scenes"][gltf.get("scene", 0)]
    placed = []
    for i in scene["nodes"]:
        walk(gltf, i, np.eye(4), placed)

    # geometry, grouped by material
    if args.length > 0:
        lo, hi = np.full(3, np.inf), np.full(3, -np.inf)
        for mesh_i, m in placed:
            for prim in gltf["meshes"][mesh_i]["primitives"]:
                p = accessor(gltf, binary, prim["attributes"]["POSITION"])
                p = (np.c_[p, np.ones(len(p))] @ m.T)[:, :3]
                lo, hi = np.minimum(lo, p.min(0)), np.maximum(hi, p.max(0))
        k = args.length / (hi - lo).max()
        placed = [(mi, np.diag([k, k, k, 1.0]) @ m) for mi, m in placed]
    groups = {}
    for mesh_i, m in placed:
        normal_m = np.linalg.inv(m[:3, :3]).T
        flip = np.linalg.det(m[:3, :3]) < 0
        for prim in gltf["meshes"][mesh_i]["primitives"]:
            if prim.get("mode", 4) != 4:
                continue
            att = prim["attributes"]
            pos = accessor(gltf, binary, att["POSITION"])
            pos = (np.c_[pos, np.ones(len(pos))] @ m.T)[:, :3]
            nrm = accessor(gltf, binary, att["NORMAL"]) @ normal_m.T if "NORMAL" in att else None
            if nrm is not None:
                nrm /= np.maximum(np.linalg.norm(nrm, axis=1, keepdims=True), 1e-12)
            uv = accessor(gltf, binary, att["TEXCOORD_0"]) if "TEXCOORD_0" in att else np.zeros((len(pos), 2))
            idx = accessor(gltf, binary, prim["indices"]).astype(np.int64).reshape(-1, 3) if "indices" in prim else np.arange(len(pos)).reshape(-1, 3)
            if flip:
                idx = idx[:, ::-1]
            mat = prim.get("material", -1)
            groups.setdefault(mat, []).append((pos, nrm, uv, idx))

    mats = gltf.get("materials", [])

    def mat_name(i):
        return "default" if i < 0 else (mats[i].get("name") or f"mat{i}").replace(" ", "_")

    lines = [f"# {args.name}, converted from {os.path.basename(args.glb)} by tools/import_glb.py"]
    base = 1
    lo, hi = np.full(3, np.inf), np.full(3, -np.inf)
    tris = 0
    for mat, parts in groups.items():
        lines.append(f"g {mat_name(mat)}")
        lines.append(f"usemtl {mat_name(mat)}")
        for pos, nrm, uv, idx in parts:
            lo, hi = np.minimum(lo, pos.min(0)), np.maximum(hi, pos.max(0))
            lines += [f"v {p[0]:.6f} {p[1]:.6f} {p[2]:.6f}" for p in pos]
            lines += [f"vt {t[0]:.6f} {1.0 - t[1]:.6f}" for t in uv]
            if nrm is not None:
                lines += [f"vn {n[0]:.5f} {n[1]:.5f} {n[2]:.5f}" for n in nrm]
                lines += [f"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}" for a, b, c in (idx + base)]
            else:
                lines += [f"f {a}/{a} {b}/{b} {c}/{c}" for a, b, c in (idx + base)]
            base += len(pos)
            tris += len(idx)
    with open(os.path.join(out_dir, f"{args.name}.obj"), "w") as f:
        f.write("\n".join(lines) + "\n")

    # textures
    def save_image(i, suffix):
        im = Image.open(io.BytesIO(image_bytes(gltf, binary, i)))
        im.load()
        if max(im.size) > args.max_tex:
            im.thumbnail((args.max_tex, args.max_tex), Image.LANCZOS)
        return im

    written = {}

    def tex(info, kind):
        if not info:
            return None
        src = gltf["textures"][info["index"]]["source"]
        key = (src, kind)
        if key not in written:
            im = save_image(src, kind)
            name = f"img{src}_{kind}.png"
            (im.convert("RGBA") if kind == "color" else im.convert("RGB")).save(os.path.join(tex_dir, name))
            written[key] = name
        return written[key]

    masks = {}

    def mask(mr_info, occ_info, metal, rough):
        key = (mr_info and mr_info["index"], occ_info and occ_info["index"], metal, rough)
        if key in masks:
            return masks[key]
        mr = save_image(gltf["textures"][mr_info["index"]]["source"], "mr").convert("RGB") if mr_info else None
        occ = save_image(gltf["textures"][occ_info["index"]]["source"], "ao").convert("RGB") if occ_info else None
        size = (mr or occ).size
        if occ is not None and occ.size != size:
            occ = occ.resize(size, Image.LANCZOS)
        a = np.asarray(mr, dtype=np.float32) / 255 if mr is not None else np.ones(size[::-1] + (3,), np.float32)
        r = np.clip(a[..., 2] * metal, 0, 1)
        g = np.asarray(occ, dtype=np.float32)[..., 0] / 255 if occ is not None else np.ones_like(r)
        s = np.clip(1 - a[..., 1] * rough, 0, 1)
        out = np.stack([r, g, np.zeros_like(r), s], -1)
        name = f"mask{len(masks)}.png"
        Image.fromarray((out * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(tex_dir, name))
        masks[key] = name
        return name

    info = {}
    for mat in groups:
        if mat < 0:
            info["default"] = {"name": "default"}
            continue
        mdef = mats[mat]
        pbr = mdef.get("pbrMetallicRoughness", {})
        metal, rough = pbr.get("metallicFactor", 1.0), pbr.get("roughnessFactor", 1.0)
        mr, occ = pbr.get("metallicRoughnessTexture"), mdef.get("occlusionTexture")
        strength = mdef.get("extensions", {}).get("KHR_materials_emissive_strength", {}).get("emissiveStrength", 1.0)
        info[mat_name(mat)] = {
            "name": mat_name(mat),
            "baseColor": pbr.get("baseColorFactor", [1, 1, 1, 1]),
            "baseColorMap": tex(pbr.get("baseColorTexture"), "color"),
            "normalMap": tex(mdef.get("normalTexture"), "normal"),
            "normalScale": mdef.get("normalTexture", {}).get("scale", 1.0),
            "maskMap": mask(mr, occ, metal, rough) if (mr or occ) else None,
            "metallic": metal,
            "smoothness": 1 - rough,
            "emissive": [c * strength for c in mdef.get("emissiveFactor", [0, 0, 0])],
            "emissiveMap": tex(mdef.get("emissiveTexture"), "emissive"),
            "alphaMode": mdef.get("alphaMode", "OPAQUE"),
            "alphaCutoff": mdef.get("alphaCutoff", 0.5),
            "doubleSided": mdef.get("doubleSided", False),
        }
    with open(os.path.join(out_dir, "materials.json"), "w") as f:
        json.dump({"materials": list(info.values())}, f, indent=1)

    size = hi - lo
    print(f"{args.name}: {tris} triangles, {len(groups)} materials, bounds min {np.round(lo, 3)} size {np.round(size, 3)}")


if __name__ == "__main__":
    main()
