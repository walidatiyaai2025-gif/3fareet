#!/usr/bin/env python3
"""Fetch the free (CC0) PBR texture sets + night HDRIs for 3Fareet.

Sources are Poly Haven (https://polyhaven.com/license) and ambientCG
(https://docs.ambientcg.com/license/) - both CC0 1.0: commercial use,
modification and redistribution allowed, no account, no attribution
required. The set list lives in free_pbr_catalog.json next to this file;
every asset ID there was verified against the public APIs on 2026-12-30.

Why a fetch script instead of committed binaries: texture/HDRI binaries
are large and must not ride along in snapshot pushes. Run this once
locally (or in CI before the Unity build) and the files land in
unity_game/Assets/Afareet/Art/FreePBR/<Set>/ ready for Unity import.
Unity generates the .meta files on first import - this script writes a
README.md + LICENSE_CC0.txt per set instead, so provenance survives.

Usage:
    python3 tools/assets/fetch_free_pbr.py --dry-run        # list URLs only
    python3 tools/assets/fetch_free_pbr.py                  # 1k, core sets
    python3 tools/assets/fetch_free_pbr.py --res 2k         # 2k maps
    python3 tools/assets/fetch_free_pbr.py --include-optional
    python3 tools/assets/fetch_free_pbr.py --only asphalt_road hdri_night_city
    python3 tools/assets/fetch_free_pbr.py --force          # re-download all

Idempotent: files that already match the API size+md5 (Poly Haven) or the
recorded sha256 manifest (ambientCG) are skipped. Stdlib only; if Pillow
happens to be installed it is used to pack T_<Set>_Mask.png in the
Afareet/Pbr channel order metallic(R)/AO(G)/roughness(B) - note Poly
Haven's own "arm" map is AO(R)/roughness(G)/metallic(B), a different
order, so never plug ARM straight into _MaskMap.
"""
import argparse
import hashlib
import io
import json
import os
import sys
import urllib.request
import zipfile

USER_AGENT = "3Fareet-asset-fetch/1.0 (+https://polyhaven.com/license CC0 sets)"
POLYHAVEN_API = "https://api.polyhaven.com/files/{asset_id}"
# Poly Haven API map name -> (catalog suffix, filename suffix)
PH_MAPS = {
    "Diffuse": ("BC", "diff"),
    "nor_gl": ("N", "nor_gl"),      # OpenGL normal: Unity's convention
    "Rough": ("R", "rough"),
    "AO": ("AO", "ao"),
    "Metal": ("M", "metal"),
    "arm": ("ARM", "arm"),
}
# ambientCG zip member suffix -> catalog suffix (NormalDX skipped on purpose)
ACG_MAPS = {
    "_Color": "BC",
    "_NormalGL": "N",
    "_Roughness": "R",
    "_AmbientOcclusion": "AO",
    "_Metalness": "M",
    "_Emission": "E",
}
LICENSE_TEXT = """{display_name} ({asset_id}) from {source_name}
Asset page: {asset_url}
License: Creative Commons CC0 1.0 Universal (public domain dedication)
License page: {license_url}

CC0 summary: you may copy, modify, distribute and perform this work,
even for commercial purposes, without asking permission and without
giving credit. Credit is appreciated but not required; if you credit,
use: "Created using {display_name} from {source_name}, licensed under
the Creative Commons CC0 1.0 Universal License."
Fetched for 3Fareet by tools/assets/fetch_free_pbr.py. Full legal text:
https://creativecommons.org/publicdomain/zero/1.0/legalcode
"""


def http_get(url, timeout=120):
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return resp.read()


def md5_hex(data):
    return hashlib.md5(data).hexdigest()


def sha256_hex(data):
    return hashlib.sha256(data).hexdigest()


def file_matches(path, size=None, md5=None, sha256=None):
    if not os.path.isfile(path):
        return False
    if size is not None and os.path.getsize(path) != size:
        return False
    if md5 is None and sha256 is None:
        return size is not None
    with open(path, "rb") as fh:
        data = fh.read()
    if md5 is not None and md5_hex(data) != md5:
        return False
    if sha256 is not None and sha256_hex(data) != sha256:
        return False
    return True


def polyhaven_plan(entry, res):
    """Return [(suffix, url, size, md5)] for one Poly Haven set.

    Queries the public API for exact URLs/sizes/md5. If the API is
    unreachable, falls back to the documented dl.polyhaven.org URL
    pattern (verified 2026-12-30) with unknown size/md5, flagged in
    the returned note.
    """
    wanted = set(entry["maps"])
    try:
        api = json.loads(http_get(POLYHAVEN_API.format(
            asset_id=entry["asset_id"]), timeout=30).decode("utf-8"))
    except Exception as exc:  # offline fallback, URLs still constructed
        plan = []
        aid = entry["asset_id"]
        if entry["kind"] == "hdri":
            plan.append(("HDRI",
                         f"https://dl.polyhaven.org/file/ph-assets/HDRIs/"
                         f"hdr/{res}/{aid}_{res}.hdr", None, None))
        else:
            for api_name, (suffix, file_suffix) in PH_MAPS.items():
                if suffix in wanted:
                    plan.append((suffix,
                                 f"https://dl.polyhaven.org/file/ph-assets/"
                                 f"Textures/jpg/{res}/{aid}/"
                                 f"{aid}_{file_suffix}_{res}.jpg",
                                 None, None))
        return plan, f"API unreachable ({exc}); constructed URLs, unverified"
    plan = []
    if entry["kind"] == "hdri":
        info = api.get("hdri", {}).get(res, {}).get("hdr")
        if info:
            plan.append(("HDRI", info["url"], info.get("size"),
                         info.get("md5")))
    else:
        for api_name, (suffix, _fs) in PH_MAPS.items():
            if suffix not in wanted:
                continue
            info = api.get(api_name, {}).get(res, {}).get("jpg")
            if info:
                plan.append((suffix, info["url"], info.get("size"),
                             info.get("md5")))
            else:
                print(f"  ! {entry['key']}: API has no {api_name} {res} jpg")
    return plan, "verified via api.polyhaven.com"


def ambientcg_zip_url(entry, res):
    if entry["kind"] == "hdri":
        return (f"https://ambientcg.com/get?file="
                f"{entry['asset_id']}_{res.upper()}.zip")
    return (f"https://ambientcg.com/get?file="
            f"{entry['asset_id']}_{res.upper()}-JPG.zip")


def target_name(entry, suffix, res):
    if suffix == "HDRI":
        return f"{entry['file_prefix']}_{res}.hdr"
    return f"{entry['file_prefix']}_{suffix}.jpg"


def write_set_docs(entry, folder, catalog):
    lic = catalog["licenses"][entry["source"]]
    source_name = "Poly Haven" if entry["source"] == "polyhaven" else "ambientCG"
    with open(os.path.join(folder, "LICENSE_CC0.txt"), "w",
              encoding="utf-8") as fh:
        fh.write(LICENSE_TEXT.format(
            display_name=entry["display_name"], asset_id=entry["asset_id"],
            source_name=source_name, asset_url=entry["asset_url"],
            license_url=lic["license_url"]))
    lines = [
        f"# {entry['display_name']} ({entry['asset_id']})",
        "",
        f"- Source: {source_name} - {entry['asset_url']}",
        f"- License: {entry['license']} ({lic['license_url']}) - "
        "commercial use OK, no attribution required",
        f"- Intended use: {entry['intended_use']}",
        f"- Shader mapping: {entry['shader_mapping']}",
        "- Import settings: see docs/assets/FREE_PBR_HDRI.md "
        "(BC/E sRGB; N = Normal map; R/AO/M/Mask linear, sRGB off)",
        "- Fetched by tools/assets/fetch_free_pbr.py; Unity generates "
        ".meta files on import.",
        "",
    ]
    with open(os.path.join(folder, "README.md"), "w", encoding="utf-8") as fh:
        fh.write("\n".join(lines))


def pack_mask(entry, folder):
    """Pack T_<Set>_Mask.png = metallic(R)/AO(G)/roughness(B).

    Afareet/Pbr _MaskMap contract (ProceduralPbrTextures.cs). Needs
    Pillow; without it the separate R/AO/M maps stay on disk and the
    caller is told to pack in Unity/an image tool instead.
    """
    if entry["kind"] != "texture":
        return None
    prefix = entry["file_prefix"]
    rough = os.path.join(folder, f"{prefix}_R.jpg")
    ao = os.path.join(folder, f"{prefix}_AO.jpg")
    metal = os.path.join(folder, f"{prefix}_M.jpg")
    if not (os.path.isfile(rough) and os.path.isfile(ao)):
        return None
    try:
        from PIL import Image
    except ImportError:
        print(f"  ! {entry['key']}: Pillow not installed, skipping "
              f"{prefix}_Mask.png (pip install Pillow, then re-run; "
              "separate R/AO/M maps are on disk)")
        return None
    rough_img = Image.open(rough).convert("L")
    ao_img = Image.open(ao).convert("L").resize(rough_img.size)
    if os.path.isfile(metal):
        metal_img = Image.open(metal).convert("L").resize(rough_img.size)
    else:
        metal_img = Image.new("L", rough_img.size, 0)  # dielectric
    mask = Image.merge("RGB", (metal_img, ao_img, rough_img))
    out = os.path.join(folder, f"{prefix}_Mask.png")
    mask.save(out)
    return out


def fetch_polyhaven(entry, res, folder, dry_run, force, manifest):
    plan, note = polyhaven_plan(entry, res)
    print(f"[{entry['key']}] Poly Haven {entry['asset_id']} {res} ({note})")
    total = 0
    for suffix, url, size, md5 in plan:
        name = target_name(entry, suffix, res)
        dest = os.path.join(folder, name)
        total += size or 0
        if dry_run:
            print(f"  {name}  <-  {url}"
                  + (f"  ({size} bytes, md5 {md5})" if size else ""))
            continue
        if not force and file_matches(dest, size=size, md5=md5):
            print(f"  = {name} (already present, md5 ok)")
        else:
            data = http_get(url)
            if size is not None and len(data) != size:
                raise SystemExit(f"{name}: size {len(data)} != API {size}")
            if md5 is not None and md5_hex(data) != md5:
                raise SystemExit(f"{name}: md5 mismatch vs Poly Haven API")
            with open(dest, "wb") as fh:
                fh.write(data)
            print(f"  + {name} ({len(data)} bytes, md5 verified)"
                  if md5 else f"  + {name} ({len(data)} bytes)")
        manifest[f"{entry['folder']}/{name}"] = {
            "url": url, "bytes": os.path.getsize(dest),
            "sha256": sha256_hex(open(dest, "rb").read())}
    return total


def fetch_ambientcg(entry, res, folder, dry_run, force, manifest):
    url = ambientcg_zip_url(entry, res)
    expected = (entry.get("zip_bytes") or {}).get(res)
    print(f"[{entry['key']}] ambientCG {entry['asset_id']} {res} zip")
    if dry_run:
        print(f"  {os.path.basename(url.split('file=')[1])}  <-  {url}"
              + (f"  ({expected} bytes, recorded 2026-12-30)"
                 if expected else ""))
        print(f"  extracts maps {entry['maps']} as "
              f"{entry['file_prefix']}_<MAP>.jpg"
              if entry["kind"] == "texture" else
              f"  extracts {target_name(entry, 'HDRI', res)}")
        return expected or 0
    # Idempotency: skip the zip if every target matches the manifest.
    targets = [target_name(entry, s, res) for s in entry["maps"]]
    if not force and all(
            file_matches(os.path.join(folder, t),
                         sha256=(manifest.get(f"{entry['folder']}/{t}")
                                 or {}).get("sha256"))
            and f"{entry['folder']}/{t}" in manifest
            for t in targets):
        print(f"  = all {len(targets)} maps present (manifest sha256 ok)")
        return expected or 0
    data = http_get(url, timeout=300)
    if expected is not None and len(data) != expected:
        print(f"  ! zip size {len(data)} != recorded {expected} "
              "(asset may have been re-released; continuing, CRC-checked)")
    archive = zipfile.ZipFile(io.BytesIO(data))
    bad = archive.testzip()
    if bad:
        raise SystemExit(f"{entry['asset_id']}: corrupt zip member {bad}")
    extracted = []
    for member in archive.namelist():
        base = os.path.basename(member)
        if entry["kind"] == "hdri":
            if not base.lower().endswith(".hdr"):
                continue
            name = target_name(entry, "HDRI", res)
        else:
            suffix = next((s for k, s in ACG_MAPS.items()
                           if f"{k}." in base and s in entry["maps"]), None)
            if suffix is None:
                continue  # NormalDX, Displacement, .blend/.usdc, previews
            name = target_name(entry, suffix, res)
        payload = archive.read(member)
        dest = os.path.join(folder, name)
        with open(dest, "wb") as fh:
            fh.write(payload)
        manifest[f"{entry['folder']}/{name}"] = {
            "url": url, "bytes": len(payload),
            "sha256": sha256_hex(payload)}
        extracted.append(name)
        print(f"  + {name} ({len(payload)} bytes, from {base})")
    missing = [t for t in targets if t not in extracted]
    if missing:
        print(f"  ! {entry['key']}: zip had no {missing} "
              "(check catalog maps against the asset page)")
    return len(data)


def main(argv=None):
    here = os.path.dirname(os.path.abspath(__file__))
    repo_root = os.path.abspath(os.path.join(here, "..", ".."))
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--res", choices=["1k", "2k"], default="1k",
                        help="map resolution (default 1k; 2k for hero road/"
                             "facades on high-tier devices)")
    parser.add_argument("--dry-run", action="store_true",
                        help="list download URLs and sizes, download nothing")
    parser.add_argument("--only", nargs="+", metavar="KEY",
                        help="only these catalog keys")
    parser.add_argument("--include-optional", action="store_true",
                        help="also fetch sets flagged optional in the catalog")
    parser.add_argument("--force", action="store_true",
                        help="re-download even if checksums already match")
    parser.add_argument("--out", default=os.path.join(
        repo_root, "unity_game", "Assets", "Afareet", "Art", "FreePBR"),
        help="output root (default unity_game/Assets/Afareet/Art/FreePBR)")
    parser.add_argument("--catalog", default=os.path.join(
        here, "free_pbr_catalog.json"))
    args = parser.parse_args(argv)

    with open(args.catalog, encoding="utf-8") as fh:
        catalog = json.load(fh)
    sets = [s for s in catalog["sets"]
            if (args.include_optional or not s.get("optional"))
            and (not args.only or s["key"] in args.only)]
    if args.only:
        unknown = set(args.only) - {s["key"] for s in catalog["sets"]}
        if unknown:
            parser.error(f"unknown catalog keys: {sorted(unknown)}")
    if not sets:
        parser.error("no sets selected")

    manifest_path = os.path.join(args.out, ".fetch_manifest.json")
    manifest = {}
    if os.path.isfile(manifest_path):
        with open(manifest_path, encoding="utf-8") as fh:
            manifest = json.load(fh).get("files", {})

    total = 0
    for entry in sets:
        folder = os.path.join(args.out, entry["folder"])
        if not args.dry_run:
            os.makedirs(folder, exist_ok=True)
        if entry["source"] == "polyhaven":
            total += fetch_polyhaven(entry, args.res, folder,
                                     args.dry_run, args.force, manifest)
        else:
            total += fetch_ambientcg(entry, args.res, folder,
                                     args.dry_run, args.force, manifest)
        if not args.dry_run:
            write_set_docs(entry, folder, catalog)
            packed = pack_mask(entry, folder)
            if packed:
                print(f"  + {os.path.basename(packed)} "
                      "(packed metallic/AO/roughness for Afareet/Pbr)")

    print(f"\n{len(sets)} set(s), ~{total / 1e6:.1f} MB at {args.res}"
          + (" (dry run, nothing downloaded)" if args.dry_run else ""))
    if not args.dry_run:
        os.makedirs(args.out, exist_ok=True)
        with open(manifest_path, "w", encoding="utf-8") as fh:
            json.dump({"res": args.res, "files": manifest}, fh, indent=2,
                      sort_keys=True)
        print(f"Manifest: {manifest_path}")
        print("Next: open the Unity project once so .meta files generate, "
              "then set import settings per docs/assets/FREE_PBR_HDRI.md")
    return 0


if __name__ == "__main__":
    sys.exit(main())
