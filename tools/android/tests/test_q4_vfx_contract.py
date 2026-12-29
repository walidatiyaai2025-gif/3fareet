"""Q4-GRAPHICS-001 contract: pooled/budgeted smoke/sparks/nitro flame-heat/
dust/speed-streaks/tire-marks, tier budgets, zero per-frame alloc guards.
Static contract only; Q4 PASS still needs owner-judged real-device video."""
import pathlib
import re
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[3]
VEHICLE = ROOT / "unity_game/Assets/Afareet/Scripts/Vehicle"
POLICY = (VEHICLE / "VehicleVfxBudgetPolicy.cs").read_text(encoding="utf-8")
PASS = (VEHICLE / "PooledVehicleVfxPass.cs").read_text(encoding="utf-8")
HERO = (VEHICLE / "HeroCarVfx.cs").read_text(encoding="utf-8")
TRAIL = (VEHICLE / "HeroNitroTrailPass.cs").read_text(encoding="utf-8")
MATERIALS = (VEHICLE / "VfxMaterials.cs").read_text(encoding="utf-8")

# smoke, rate, skid, life, nitro, impactSparks, impactDust, flame, spray,
# scrape, dust, heat, streaks
ROW = re.compile(
    r"new VehicleVfxBudget\((\d+), ([\d.]+)f, (\d+), ([\d.]+)f, (\d+), (\d+),"
    r" (\d+), (\d+), (\d+), (\d+), (\d+), (\d+), (\d+)\)"
)


def budgets():
    rows = ROW.findall(POLICY)
    assert len(rows) == 3, f"expected 3 tier rows, got {rows}"
    low, high, mid = rows  # switch-arm order in source
    return {"low": low, "mid": mid, "high": high}


def particles(row):
    return sum(int(row[i]) for i in (0, 4, 5, 6, 7, 8, 9, 10, 11, 12))


class Q4VfxContract(unittest.TestCase):
    def test_tier_budgets_monotonic_bounded_low_gated(self):
        b = budgets()
        self.assertLess(particles(b["low"]), particles(b["mid"]))
        self.assertLess(particles(b["mid"]), particles(b["high"]))
        self.assertLessEqual(particles(b["high"]), 460)  # cap not raised
        for col in range(13):
            if col in (1, 3):
                continue
            self.assertLessEqual(int(b["low"][col]), int(b["mid"][col]))
            self.assertLessEqual(int(b["mid"][col]), int(b["high"][col]))
        # Low pays no spray/heat/streak overdraw; dust exists on every tier.
        self.assertEqual((b["low"][8], b["low"][11], b["low"][12]), ("0", "0", "0"))
        self.assertGreater(int(b["low"][10]), 0)

    def test_all_q4_hooks_present_and_budget_gated(self):
        for token in (
            "ShouldEmitDust", "ArcadeSurfaceKind.OffRoad", "CreateDust",
            "CreateHeat", "NitroHeatParticles", "CreateStreak",
            "SpeedStreakIntensity", "CurrentThrottleInput",
            "CurrentBrakeInput", "FlameRate",
        ):
            self.assertIn(token, PASS + POLICY)
        # Heat/streak systems are only created when the tier budgets them.
        self.assertIn("if (budget.NitroHeatParticles > 0)", PASS)
        self.assertIn("if (budget.SpeedStreakParticles > 0)", PASS)
        # Reduced motion must not resurrect tier-disabled systems.
        self.assertIn("budget.NitroHeatParticles / 2", POLICY)
        self.assertIn("budget.SpeedStreakParticles / 2", POLICY)

    def test_zero_per_frame_alloc_guards(self):
        # Crash-relay bind is throttled, PlayerPrefs read only via budget.
        self.assertIn("nextCrashBind", PASS)
        per_car = PASS.split("class VehiclePooledVfx", 1)[1]
        update = per_car.split("private void Update()", 1)[1].split(
            "private void UpdateFlames", 1)[0]
        for forbidden in ("PlayerPrefs", "FindObjectsByType", "GameObject.Find",
                          "Resources.Load", "new GameObject", "new Gradient"):
            self.assertNotIn(forbidden, update)
        # Skid pool: preallocated uploads, no copying mesh setters, idle skip.
        self.assertIn("mesh.SetVertices(vertices)", PASS)
        self.assertIn("mesh.SetColors(colors)", PASS)
        self.assertNotIn("mesh.vertices =", PASS)
        self.assertNotIn("mesh.colors =", PASS)
        self.assertIn("lastExpiry", PASS)
        # Hero presentation is tier/reduced-motion gated, epsilon-set.
        for src in (HERO, TRAIL):
            self.assertIn("CurrentBudget(out var reducedMotion)", src)
            self.assertIn("lastWidth", src)
            self.assertIn("OnDisable", src)
        # Missing shader is negative-cached, runtime assets DontSave.
        self.assertIn("particleShaderMissing", MATERIALS)
        self.assertIn("HideFlags.DontSave", MATERIALS)

    def test_scrape_uses_tangential_speed(self):
        self.assertIn("contact.normal", PASS)
        self.assertNotIn("collision.relativeVelocity.magnitude", PASS)

    def test_no_hero_production_asset_or_pass_claim(self):
        for src in (PASS, POLICY, HERO, TRAIL, MATERIALS):
            self.assertNotIn("HeroCarProductionAsset", src)
            self.assertNotIn("verified=true", src)
        self.assertIn("verified=false", PASS)


if __name__ == "__main__":
    unittest.main()
