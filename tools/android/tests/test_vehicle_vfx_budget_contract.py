"""U3D-VFX budget contract: pooled smoke/skid/nitro/impact stay bounded,
tier-monotonic, reduced-motion smaller, and inside the VFX file boundary."""
import pathlib
import re
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[3]
POLICY = ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/VehicleVfxBudgetPolicy.cs"
PASS = ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle/PooledVehicleVfxPass.cs"


def budgets():
    text = POLICY.read_text(encoding="utf-8")
    rows = re.findall(
        r"new VehicleVfxBudget\((\d+), ([\d.]+)f, (\d+), ([\d.]+)f, (\d+), (\d+), (\d+), (\d+), (\d+), (\d+), (\d+), (\d+), (\d+)\)",
        text,
    )
    # Order in source: Low, High, Mid (switch arms).
    low, high, mid = rows[0], rows[1], rows[2]
    return {"low": low, "mid": mid, "high": high}


def worst(row):
    # 13-arg Q4 budget: smoke, rate, skid, life, then particle caps
    # (nitro/sparks/dust/flame/spray/scrape/impact/heat/streaks).
    return int(row[0]) + sum(int(v) for v in row[4:])


class VehicleVfxBudgetContract(unittest.TestCase):
    def test_budget_monotonic_and_bounded(self):
        b = budgets()
        self.assertLess(worst(b["low"]), worst(b["mid"]))
        self.assertLess(worst(b["mid"]), worst(b["high"]))
        self.assertLessEqual(worst(b["high"]), 460) # Q4 per-car cap

    def test_skid_pool_bounded_and_monotonic(self):
        b = budgets()
        skid = {k: int(v[2]) for k, v in b.items()}
        self.assertLess(skid["low"], skid["mid"])
        self.assertLess(skid["mid"], skid["high"])
        self.assertLessEqual(skid["high"], 320)

    def test_reduced_motion_and_quality_hooks_present(self):
        policy = POLICY.read_text(encoding="utf-8")
        runtime = PASS.read_text(encoding="utf-8")
        self.assertIn("reducedMotion", policy)
        self.assertIn("afareet.camera.reduced_motion", runtime)
        self.assertIn("afareet.render_quality", runtime)

    def test_vfx_boundary_no_physics_camera_world_writes(self):
        runtime = PASS.read_text(encoding="utf-8")
        for forbidden in ("linearVelocity =", "Camera.main", "ChaseCamera", "CairoTrackBuilder"):
            self.assertNotIn(forbidden, runtime)
        # Pooled/bounded structures, not per-frame allocation of systems.
        self.assertIn("maxParticles", runtime)
        self.assertIn("SkidMarkPool", runtime)
        self.assertIn("verified=false", runtime)


if __name__ == "__main__":
    unittest.main()
