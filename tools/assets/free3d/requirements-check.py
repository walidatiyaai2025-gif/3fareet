#!/usr/bin/env python3
"""Check which free 3D-generation options are feasible on this machine.

Stdlib only, no tokens/keys, no network. See docs/assets/FREE_3D_GENERATION.md.
Usage: python3 requirements-check.py [--path DIR]   (disk check dir, default .)
"""
import argparse
import os
import platform
import shutil
import subprocess
import sys


def total_ram_gb():
    try:  # Linux
        with open("/proc/meminfo") as f:
            for line in f:
                if line.startswith("MemTotal:"):
                    return int(line.split()[1]) / 1024 / 1024
    except OSError:
        pass
    if sys.platform == "win32":
        try:
            import ctypes

            class MemStatus(ctypes.Structure):
                _fields_ = [("dwLength", ctypes.c_ulong),
                            ("dwMemoryLoad", ctypes.c_ulong),
                            ("ullTotalPhys", ctypes.c_ulonglong),
                            ("ullAvailPhys", ctypes.c_ulonglong),
                            ("ullTotalPageFile", ctypes.c_ulonglong),
                            ("ullAvailPageFile", ctypes.c_ulonglong),
                            ("ullTotalVirtual", ctypes.c_ulonglong),
                            ("ullAvailVirtual", ctypes.c_ulonglong),
                            ("ullAvailExtendedVirtual", ctypes.c_ulonglong)]

            m = MemStatus()
            m.dwLength = ctypes.sizeof(m)
            ctypes.windll.kernel32.GlobalMemoryStatusEx(ctypes.byref(m))
            return m.ullTotalPhys / 1024 ** 3
        except Exception:
            pass
    try:  # macOS / BSD
        return os.sysconf("SC_PHYS_PAGES") * os.sysconf("SC_PAGE_SIZE") / 1024 ** 3
    except (ValueError, OSError, AttributeError):
        return None


def gpus():
    """Return list of (name, vram_gb) via nvidia-smi, or [] if unavailable."""
    exe = shutil.which("nvidia-smi")
    if not exe:
        return []
    try:
        out = subprocess.run(
            [exe, "--query-gpu=name,memory.total", "--format=csv,noheader,nounits"],
            capture_output=True, text=True, timeout=15)
    except (OSError, subprocess.TimeoutExpired):
        return []
    result = []
    for line in out.stdout.strip().splitlines():
        parts = [p.strip() for p in line.rsplit(",", 1)]
        if len(parts) == 2:
            try:
                result.append((parts[0], int(parts[1]) / 1024))
            except ValueError:
                pass
    return result


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--path", default=".", help="directory for free-disk check")
    args = ap.parse_args()

    py = sys.version_info
    ram = total_ram_gb()
    gpu_list = gpus()
    vram = max((v for _, v in gpu_list), default=0.0)
    try:
        disk_free = shutil.disk_usage(args.path).free / 1024 ** 3
    except OSError:
        disk_free = None
    is_linux = sys.platform.startswith("linux")

    print("=== 3Fareet free-3D requirements check ===")
    print(f"OS:        {platform.system()} {platform.release()} ({platform.machine()})")
    print(f"Python:    {py.major}.{py.minor}.{py.micro}"
          + ("" if py >= (3, 8) else "  <-- TOO OLD, need >= 3.8"))
    print(f"RAM:       {ram:.1f} GB" if ram else "RAM:       unknown")
    print(f"CPU cores: {os.cpu_count()}")
    if gpu_list:
        for name, v in gpu_list:
            print(f"GPU:       {name} ({v:.1f} GB VRAM)")
    else:
        print("GPU:       none found via nvidia-smi (no NVIDIA GPU or driver missing)")
    print(f"Disk free: {disk_free:.1f} GB at {os.path.abspath(args.path)}"
          if disk_free is not None else "Disk free: unknown")
    print()

    # (name, feasible, note) -- thresholds from FREE_3D_GENERATION.md
    checks = [
        ("TRELLIS.2 HF Space (web, MIT output)", True,
         "any browser; ZeroGPU quota/queue; pre-cut input to avoid BRIA RMBG-2.0 (CC BY-NC)"),
        ("Meshy free plan (web, CC BY 4.0 output)", True,
         "100 credits/mo; commercial WITH attribution; no API on free"),
        ("Blender procedural buildings/props", True,
         "recommended for architecture; no GPU needed"),
        ("TripoSR local (MIT)", (ram or 0) >= 6,
         "CPU-only possible (slow, blockout quality)" if vram < 6
         else "GPU route, ~5-6 GB VRAM"),
        ("SF3D local (Stability Community License, <$1M revenue + register)",
         vram >= 6, "needs ~6 GB VRAM NVIDIA GPU"),
        ("TRELLIS v1 local (MIT)", vram >= 16,
         "needs ~16 GB VRAM class NVIDIA GPU (estimate)"),
        ("TRELLIS.2 local (MIT) -- RECOMMENDED local route",
         vram >= 24 and is_linux and (ram or 0) >= 32 and (disk_free or 0) >= 40,
         "needs Linux/WSL2 + >=24 GB VRAM + >=32 GB RAM + >=40 GB disk (~16 GB weights)"
         + ("" if is_linux else "; on Windows use WSL2 Ubuntu")),
        ("Hunyuan3D 2.1 local (PROTOTYPE ONLY: license excludes EU/UK/KR)",
         vram >= 10, "10 GB shape / 21 GB paint / 29 GB both; do not ship globally"),
        ("InstantMesh local (AVOID commercial: Zero123++ stage is CC-BY-NC)",
         False, "Apache-2.0 shell but NC dependency; see doc"),
        ("Tripo / Rodin free tiers (hosted)", False,
         "free output non-commercial / legacy-export only; not for this game"),
    ]

    print("Feasible on this machine:")
    for name, ok, note in checks:
        print(f"  [{'YES' if ok else ' no'}] {name}\n         {note}")
    print()
    if vram >= 24:
        print("Verdict: strong GPU -- local TRELLIS.2 via Linux/WSL2 (Path B in doc).")
    elif vram >= 6:
        print("Verdict: mid GPU -- TripoSR/SF3D locally; TRELLIS.2 via HF Space (Path A).")
    else:
        print("Verdict: no usable GPU -- TRELLIS.2 HF Space + Meshy free + Blender (Path A),")
        print("         TripoSR on CPU for blockouts only (Path C).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
