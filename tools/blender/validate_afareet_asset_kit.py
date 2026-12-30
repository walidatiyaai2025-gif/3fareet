#!/usr/bin/env python3
"""Validate generated candidate kit vs manifest: naming (UART-001 regex),
triangle budgets, LOD monotonicity, hashes, candidate-only review state."""
from __future__ import annotations
import argparse, hashlib, json, re, sys
from pathlib import Path
NAME = re.compile(r"^SM_[A-Z][A-Za-z0-9]*(?:_[A-Z][A-Za-z0-9]*)+_LOD[0-3]$")
FORBIDDEN = ("production-ready", "approved", "device verified")

def validate(root: Path) -> list[str]:
    errors=[]; man=json.loads((root/"asset_kit_manifest.json").read_text())
    if "CANDIDATE_ONLY" not in man.get("boundary",""): errors.append("boundary must stay candidate-only")
    by_base={}
    for a in man["assets"]:
        if not NAME.match(a["assetId"]): errors.append(f"bad name {a['assetId']}")
        if a["reviewState"]!="candidate": errors.append(f"{a['assetId']} reviewState promoted")
        p=root/a["path"]
        if not p.exists(): errors.append(f"missing {a['path']}"); continue
        text=p.read_text(); tris=sum(1 for l in text.splitlines() if l.startswith("f "))
        if tris!=a["triangles"]: errors.append(f"{a['assetId']} tris {tris}!={a['triangles']}")
        if tris>a["triangleBudget"]: errors.append(f"{a['assetId']} over budget")
        if hashlib.sha256(text.encode()).hexdigest()!=a["sha256"]: errors.append(f"{a['assetId']} hash drift (regenerate)")
        if any(w in text.lower() for w in FORBIDDEN): errors.append(f"{a['assetId']} forbidden claim in OBJ")
        by_base.setdefault(a["assetId"].rsplit("_LOD",1)[0],[]).append((a["lod"],tris))
    for base,lods in by_base.items():
        seq=[t for _,t in sorted(lods)]
        if seq!=sorted(seq,reverse=True): errors.append(f"{base} LOD tris not decreasing {seq}")
    return errors

if __name__=="__main__":
    ap=argparse.ArgumentParser(); ap.add_argument("--root",default="docs/assets")
    errs=validate(Path(ap.parse_args().root))
    print("\n".join(errs) if errs else "asset kit candidate validation: PASS")
    sys.exit(1 if errs else 0)
