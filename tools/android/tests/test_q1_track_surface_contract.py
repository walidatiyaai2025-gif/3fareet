"""Q1-TRACK-001 contract: track surface / corridor clearance (Gate Q1).

Static source audit only -- this never proves device behaviour. It locks the
Q1 end-state constants the team is implementing (see
docs/qa/Q1_TRACK_SURFACE_AUDIT.md and NFS instructions ss0/ss1/ss2/ss15):

  hero + Downtown/Giza/Nile: drivable 14 m (half 7), shoulder 2.5 m,
      guardrail inner face at 9.5 m, collidable props behind the guardrail
  RingRoad: drivable 18 m (half 9), guardrail inner face at 11.5 m
  environment props: MinRouteClearance >= 9.5 m

The audit is deliberately expression-aware (constants may be written as
``RoadWidth * .5f + ShoulderWidth`` etc.) and tolerant of in-flight edits in
disjoint files: a missing/renamed constant fails with a diagnostic naming the
file, the expected Q1 value, and what was found instead, rather than crashing
the whole suite. Grep-based prop checks use an explicit allowlist with a
justification per entry; anything not allowlisted must clear the corridor.
"""

import ast
import re
import unittest
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
WORLD = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/World"
RACE = REPO_ROOT / "unity_game/Assets/Afareet/Scripts/Race"

HERO = WORLD / "CairoTrackBuilder.cs"
CHEVRON_PASS = WORLD / "CornerChevronIdentityPass.cs"
SIDEWALK = WORLD / "CairoSidewalkGutterPass.cs"
ENV_POLICY = WORLD / "Environment/EnvironmentDetailPolicy.cs"
ENV_STREET = WORLD / "Environment/EnvironmentStreetBuilders.cs"
BOUNDARY_RUNTIME = RACE / "TrackBoundaryRuntime.cs"
RACE_DIRECTOR = RACE / "RaceDirector.cs"
STAGES = {
    "Downtown": (WORLD / "Stages/DowntownStage.cs", 14.0, 9.5),
    "Giza": (WORLD / "Stages/GizaStage.cs", 14.0, 9.5),
    "NileCorniche": (WORLD / "Stages/NileCornicheStage.cs", 14.0, 9.5),
    "RingRoad": (WORLD / "Stages/RingRoadStage.cs", 18.0, 11.5),
}

SHOULDER = 2.5
HERO_GUARDRAIL = 9.5
RING_GUARDRAIL = 11.5
EPS = 1e-3

CONST_RE = re.compile(
    r"const\s+float\s+(\w+)\s*=\s*([^;]+);")


def read(path: Path) -> str:
    if not path.is_file():
        raise AssertionError(
            f"Q1 audit: expected source file missing: {path.relative_to(REPO_ROOT)} "
            "(renamed/moved by in-flight work? update this audit in the same PR)")
    return path.read_text(encoding="utf-8")


def _eval_expr(expr: str, env: dict):
    """Evaluate a C# float constant expression (+-*/ parens, f suffix)."""
    expr = re.sub(r"(\d(?:\.\d*)?|\.\d+)f\b", r"\1", expr.strip())
    expr = re.sub(r"\bMathf\.\w+\(([^()]*)\)", r"(\1)", expr)
    expr = re.sub(r"\b[A-Za-z_]\w*\.([A-Za-z_]\w*)\b", r"\1", expr)  # ClassName.Constant
    try:
        tree = ast.parse(expr, mode="eval")
    except SyntaxError:
        return None

    def ev(node):
        if isinstance(node, ast.Expression):
            return ev(node.body)
        if isinstance(node, ast.Constant) and isinstance(node.value, (int, float)):
            return float(node.value)
        if isinstance(node, ast.Name):
            return env.get(node.id)
        if isinstance(node, ast.UnaryOp) and isinstance(node.op, (ast.UAdd, ast.USub)):
            v = ev(node.operand)
            return None if v is None else (v if isinstance(node.op, ast.UAdd) else -v)
        if isinstance(node, ast.BinOp) and isinstance(
                node.op, (ast.Add, ast.Sub, ast.Mult, ast.Div)):
            a, b = ev(node.left), ev(node.right)
            if a is None or b is None:
                return None
            return {ast.Add: a + b, ast.Sub: a - b,
                    ast.Mult: a * b, ast.Div: a / b if b else None}[type(node.op)]
        return None

    return ev(tree)


def constants(path: Path) -> dict:
    """All `const float Name = expr;` in a file, resolved against each other."""
    raw = dict(CONST_RE.findall(read(path)))
    env, pending = {}, dict(raw)
    for _ in range(len(raw) + 1):
        progressed = False
        for name, expr in list(pending.items()):
            value = _eval_expr(expr, env)
            if value is not None:
                env[name] = value
                del pending[name]
                progressed = True
        if not progressed:
            break
    return env


def require_constant(case, path, names, expected, what):
    env = constants(path)
    for name in names:
        if name in env:
            case.assertAlmostEqual(
                env[name], expected, delta=EPS,
                msg=f"{path.name}: {name}={env[name]} but Q1 {what} must be "
                    f"{expected} m (see docs/qa/Q1_TRACK_SURFACE_AUDIT.md)")
            return env[name]
    case.fail(
        f"{path.name}: no Q1 {what} constant found (looked for {names}); "
        f"expected {expected} m. Float constants present: {sorted(env)}")


class Q1RoadWidthContractTest(unittest.TestCase):
    def test_hero_road_width_is_14m(self):
        require_constant(self, HERO, ["RoadWidth"], 14.0, "hero drivable width")

    def test_stage_road_widths(self):
        for stage, (path, width, _rail) in STAGES.items():
            with self.subTest(stage=stage):
                require_constant(
                    self, path, ["RoadWidth", "RoadWidthMeters"], width,
                    f"{stage} drivable width")

    def test_sidewalk_road_half_width_is_7m(self):
        require_constant(self, SIDEWALK, ["RoadHalfWidth"], 7.0,
                         "hero road half width")


class Q1ShoulderGuardrailContractTest(unittest.TestCase):
    """Shoulder/guardrail constants, wherever a module exposes them."""

    def _audit_file(self, path, guardrail):
        env = constants(path)
        checked = []
        for name, value in sorted(env.items()):
            low = name.lower()
            if "shoulder" in low and "width" in low:
                self.assertAlmostEqual(
                    value, SHOULDER, delta=EPS,
                    msg=f"{path.name}: {name}={value}; Q1 shoulder must be "
                        f"{SHOULDER} m so the guardrail face lands at {guardrail} m")
                checked.append(name)
            elif (("guardrail" in low or "railoffset" in low or "walloffset" in low)
                  and not any(t in low for t in
                              ("thickness", "height", "radius", "extent"))):
                if "inner" in low or "face" in low:
                    self.assertAlmostEqual(
                        value, guardrail, delta=EPS,
                        msg=f"{path.name}: {name}={value}; Q1 guardrail inner "
                            f"face must be exactly {guardrail} m")
                else:  # centre/offset of the rail body: never inside the face
                    self.assertGreaterEqual(
                        value, guardrail - EPS,
                        msg=f"{path.name}: {name}={value} puts the guardrail "
                            f"inside the Q1 corridor (face {guardrail} m)")
                checked.append(name)
        return checked

    def test_shoulder_and_guardrail_constants_where_present(self):
        files = [(HERO, HERO_GUARDRAIL), (SIDEWALK, HERO_GUARDRAIL),
                 (ENV_POLICY, HERO_GUARDRAIL), (BOUNDARY_RUNTIME, HERO_GUARDRAIL)]
        files += [(p, rail) for p, _w, rail in STAGES.values()]
        for path, rail in files:
            with self.subTest(file=path.name):
                self._audit_file(path, rail)

    def test_hero_rail_placement_clears_guardrail_face(self):
        # The hero neon/barrier rail is placed at `right * (RoadWidth * k)`
        # or via a named guardrail constant; either way its lateral offset
        # must reach the 9.5 m guardrail face, not sit in the shoulder.
        source, env = read(HERO), constants(HERO)
        placements = re.findall(
            r"CreateNeonRail\([^;]*?right \* \(?([^,;)]+)\)?", source, re.S)
        named = [v for n, v in env.items() if "guardrail" in n.lower()
                 or "railoffset" in n.lower()]
        if placements:
            for expr in placements:
                value = _eval_expr(expr, env)
                self.assertIsNotNone(
                    value, f"CairoTrackBuilder: cannot evaluate rail offset "
                           f"{expr!r}; expose it as a named Q1 constant")
                self.assertGreaterEqual(
                    value, HERO_GUARDRAIL - EPS,
                    msg=f"CairoTrackBuilder: hero rail placed at {value:.2f} m "
                        f"({expr.strip()}); Q1 guardrail inner face is "
                        f"{HERO_GUARDRAIL} m (7 m road + 2.5 m shoulder). "
                        "A rail inside that is a collidable prop in the corridor.")
        else:
            self.assertTrue(
                named and max(named) >= HERO_GUARDRAIL - EPS,
                "CairoTrackBuilder: no recognisable rail placement and no "
                f"guardrail constant >= {HERO_GUARDRAIL} m; constants: {sorted(env)}")

    def test_ringroad_rail_centre_clears_guardrail_face(self):
        source, env = read(STAGES["RingRoad"][0]), constants(STAGES["RingRoad"][0])
        match = re.search(r"railCenter\s*=\s*center \+ right \* side \* \(([^)]+)\)",
                          source)
        if match:
            value = _eval_expr(match.group(1), env)
            self.assertIsNotNone(value, "RingRoadStage: railCenter offset "
                                        f"{match.group(1)!r} not evaluable; "
                                        "expose a named Q1 constant")
            self.assertGreaterEqual(
                value, RING_GUARDRAIL - EPS,
                msg=f"RingRoadStage: guardrail centre at {value:.2f} m; Q1 "
                    f"inner face is {RING_GUARDRAIL} m (9 m half + 2.5 m "
                    "shoulder), so the centre must be at/behind it.")
        else:
            named = [v for n, v in env.items() if "guardrail" in n.lower()]
            self.assertTrue(
                named and max(named) >= RING_GUARDRAIL - EPS,
                "RingRoadStage: no railCenter placement and no guardrail "
                f"constant >= {RING_GUARDRAIL} m; constants: {sorted(env)}")


class Q1BoundaryColliderContractTest(unittest.TestCase):
    def test_boundary_collider_inner_face_at_guardrail(self):
        """BuildEdges colliders must sit at the guardrail face (9.5 m),
        i.e. drivable half width + 2.5 m shoulder -- not on the road edge."""
        runtime, director = read(BOUNDARY_RUNTIME), read(RACE_DIRECTOR)
        env = {**constants(BOUNDARY_RUNTIME), **constants(RACE_DIRECTOR)}

        # (a) shoulder added inside BuildEdges (named constant or literal),
        # (b) caller passes a >=9.5 m half width, or (c) default >= 9.5 m
        # and the caller does not override it with a smaller value.
        policy = RACE / "TrackBoundaryPolicy.cs"
        shoulder_inside = (
            (any("shoulder" in n.lower() and abs(v - SHOULDER) <= EPS
                 for n, v in constants(policy).items())
             and "GuardrailInnerFaceOffset" in runtime)
            or any("shoulder" in n.lower() and abs(v - SHOULDER) <= EPS
                   for n, v in constants(BOUNDARY_RUNTIME).items())
            or re.search(r"roadHalfWidth\s*\+\s*2\.5f?\b", runtime)
            or re.search(r"offset\s*=\s*roadHalfWidth\s*\+\s*\w*[Ss]houlder", runtime))
        call = re.search(r"BuildEdges\(track,\s*boundaryRoot,\s*([\w.]+)\)", director)
        caller_value = _eval_expr(call.group(1), env) if call else None
        default = re.search(
            r"BuildEdges\([^)]*roadHalfWidth\s*=\s*([\d.]+)f?", runtime)
        default_value = float(default.group(1)) if default else None

        effective = None
        if shoulder_inside:
            base = caller_value if caller_value is not None else default_value
            effective = None if base is None else base + SHOULDER
        elif caller_value is not None:
            effective = caller_value
        elif default_value is not None:
            effective = default_value

        self.assertIsNotNone(
            effective,
            "TrackBoundaryRuntime/RaceDirector: cannot determine boundary "
            "collider offset; expose the Q1 shoulder (2.5 m) as a named "
            "constant so the audit can verify the 9.5 m face.")
        self.assertGreaterEqual(
            effective, HERO_GUARDRAIL - EPS,
            msg=f"Boundary collider inner face at {effective:.2f} m "
                f"(caller={caller_value}, default={default_value}, "
                f"shoulderInside={bool(shoulder_inside)}); Q1 requires "
                f"{HERO_GUARDRAIL} m so the car can use the full 14 m road "
                "plus 2.5 m shoulder before wall contact.")


class Q1PropOffsetContractTest(unittest.TestCase):
    """Chevrons/bollards/planters at or behind the guardrail face."""

    def test_named_prop_offsets_clear_guardrail(self):
        files = [(SIDEWALK, HERO_GUARDRAIL), (CHEVRON_PASS, HERO_GUARDRAIL),
                 (HERO, HERO_GUARDRAIL)]
        files += [(p, rail) for p, _w, rail in STAGES.values()]
        for path, rail in files:
            for name, value in sorted(constants(path).items()):
                if re.search(r"(bollard|planter|chevron|cluster).*offset", name, re.I):
                    with self.subTest(file=path.name, constant=name):
                        self.assertGreaterEqual(
                            value, rail - EPS,
                            msg=f"{path.name}: {name}={value} is inside the "
                                f"Q1 corridor; collidable props belong at/"
                                f"behind the {rail} m guardrail face.")

    def test_sidewalk_bollard_and_planter_offsets(self):
        env = constants(SIDEWALK)
        for name in ("BollardOffset", "PlanterOffset"):
            self.assertIn(name, env, f"CairoSidewalkGutterPass: {name} missing")
            self.assertGreaterEqual(
                env[name], HERO_GUARDRAIL - EPS,
                msg=f"CairoSidewalkGutterPass: {name}={env[name]} < "
                    f"{HERO_GUARDRAIL} m guardrail face (Q1). Move it behind "
                    "the guardrail or remove its collision/visual from the "
                    "shoulder; do not narrow the drivable corridor.")

    def test_corner_chevron_cluster_offset(self):
        source, env = read(CHEVRON_PASS), constants(CHEVRON_PASS)
        match = re.search(r"wp\.right \* side \* ([\w.]+)f?", source)
        self.assertIsNotNone(match, "CornerChevronIdentityPass: cluster "
                                    "lateral offset not found")
        value = _eval_expr(match.group(1), env)
        self.assertIsNotNone(value, f"chevron offset {match.group(1)!r} "
                                    "not evaluable; use a named constant")
        self.assertGreaterEqual(
            value, HERO_GUARDRAIL - EPS,
            msg=f"Corner chevrons at {value} m; Q1 guardrail face is "
                f"{HERO_GUARDRAIL} m.")

    def test_downtown_bollard_chevron_planter_literals(self):
        # Q1 end state: pre-Q1 bollards (8.05 m) became reflector posts
        # behind the rail; placements are named constants.
        env = constants(STAGES["Downtown"][0])
        for what, name in {
            "reflector post": "ReflectorPostLateralMeters",
            "tree planter": "TreePlanterLateralMeters",
            "chevron board": "ChevronLateralMeters",
        }.items():
            with self.subTest(prop=what):
                self.assertIn(name, env,
                              f"DowntownStage: {name} constant missing")
                self.assertGreaterEqual(
                    env[name], HERO_GUARDRAIL - EPS,
                    msg=f"DowntownStage: {what} at {env[name]} m is "
                        f"inside the Q1 corridor (guardrail {HERO_GUARDRAIL} m).")

    def test_giza_chevron_offset_clears_guardrail(self):
        path = STAGES["Giza"][0]
        source, env = read(path), constants(path)
        match = re.search(
            r"outside \* \(GuardrailFaceOffsetMeters \+ ([\d.]+)f?\)", source)
        if match:
            value = env.get("GuardrailFaceOffsetMeters", 0) \
                + float(match.group(1))
            self.assertGreaterEqual(value, HERO_GUARDRAIL - EPS,
                                    f"GizaStage chevron at {value} m")
        else:
            named = [v for n, v in env.items() if "chevron" in n.lower()]
            self.assertTrue(named and max(named) >= HERO_GUARDRAIL - EPS,
                            "GizaStage: chevron offset not recognisable")

    def test_environment_min_route_clearance(self):
        env = constants(ENV_POLICY)
        self.assertIn("MinRouteClearance", env,
                      "EnvironmentDetailPolicy: MinRouteClearance missing")
        self.assertGreaterEqual(
            env["MinRouteClearance"], HERO_GUARDRAIL - EPS,
            msg=f"EnvironmentDetailPolicy: MinRouteClearance="
                f"{env['MinRouteClearance']} m lets environment props "
                f"(crates/barriers/cones/kiosks) into the Q1 corridor; "
                f"must be >= {HERO_GUARDRAIL} m (guardrail face).")

    def test_environment_barrier_and_cone_offsets(self):
        # Jersey barriers / cone lines are collidable-looking furniture:
        # ground-level placement (centre minus roadward half-extent) must
        # stay at/behind the 9.5 m guardrail face. Named policy constants
        # are preferred; legacy elevated/ground literals are also accepted
        # for the ground profile. (Whether the elevated profile ever runs
        # on RingRoad, whose face is 11.5 m, is flagged in the audit doc.)
        env = constants(ENV_POLICY)
        if "BarrierOffset" in env and "ConeOffset" in env:
            for name in ("BarrierOffset", "ConeOffset"):
                extent = env.get(name.replace("Offset", "HalfExtent"), 0.0)
                self.assertGreaterEqual(
                    env[name] - extent, HERO_GUARDRAIL - EPS,
                    msg=f"EnvironmentDetailPolicy: {name}={env[name]} minus "
                        f"half-extent {extent} intrudes past the "
                        f"{HERO_GUARDRAIL} m guardrail face.")
            return
        source = read(ENV_STREET)
        matches = re.findall(
            r"side \* \(elevated \? ([\d.]+)f? : ([\d.]+)f?\)", source)
        self.assertTrue(matches, "EnvironmentStreetBuilders: barrier/cone "
                                 "offsets not found in named or literal form")
        for _elevated, ground in matches[:2]:  # barrier, then cone line
            self.assertGreaterEqual(
                float(ground), HERO_GUARDRAIL - EPS,
                msg=f"Environment barrier/cone at {ground} m (ground "
                    f"profile) is inside the Q1 corridor "
                    f"({HERO_GUARDRAIL} m guardrail face).")


# Grep allowlist: (file name, substring) -> why this wood/crate/barrier
# mention cannot put a collidable prop in the drivable corridor. Every other
# placement-shaped mention must be justified here or removed/moved.
ALLOWLIST = {
    ("CairoAuthoredRoadsideClutter.cs", "SM_Prop_CairoCrateStack_A"):
        "building-attached clutter (parented to buildingRoot at the facade, "
        "buildings sit >=22 m out); not a track placement",
    ("CairoAuthoredStreetKit.cs", "SM_Prop_CairoBarrier_A"):
        "resource path only; placement offset is audited in CairoTrackBuilder",
    ("CairoStreetKitMobileLodRuntimePass.cs", "SM_Prop_CairoBarrier_A"):
        "LOD name->resource mapping, no placement",
    ("CairoStreetKitMobileLodRuntimePass.cs", "SM_Prop_CairoCrateStack_A"):
        "LOD name->resource mapping, no placement",
    ("EnvironmentDetailBuilders.cs", "CrateWood"):
        "material definition / building-local dressing; route clearance is "
        "enforced by MinRouteClearance audit",
    ("EnvironmentStreetBuilders.cs", "CrateWood"):
        "kiosk/clutter-local crates gated by ClearOfRoute(MinRouteClearance"
        "+0.6..0.8) at propOffset>=10.4 m; clearance audited separately",
    ("EnvironmentStreetBuilders.cs", "BuildBarrier"):
        "barrier builder; placement offset audited in "
        "test_environment_barrier_and_cone_offsets",
    ("DowntownStage.cs", "BenchWood"):
        "cafe chairs/benches at >=10.3 m lateral or plaza furniture, "
        "behind the 9.5 m guardrail face",
    ("DowntownStage.cs", "DoorWood"):
        "building facade material, no track placement",
    ("GizaStage.cs", "StallWood"):
        "souvenir-stall local geometry; stall sits beyond wall offset",
    ("GizaStage.cs", "wood.AddBox"):
        "stall-local crates/counter, parented to the stall frame",
    ("NileCornicheStage.cs", "HullWood"):
        "felucca boat on the river, off-corridor by construction",
    ("CairoAuthoredStreetKit.cs", "TryCreateBarrier"):
        "barrier factory definition; caller placement offset is audited "
        "in CairoTrackBuilder hero-rail test",
    ("CairoAuthoredStreetKit.cs", "Object.Instantiate(source, parent"):
        "barrier factory instantiation at caller-supplied position; "
        "offset audited at the call site",
    ("CairoTrackBuilder.cs", "TryCreateBarrier"):
        "guardrail/light-totem barrier placement; lateral offset audited "
        "in hero-rail test (>=9.5 m face)",
    ("EnvironmentStreetBuilders.cs", "BarrierOffset"):
        "placement via policy constant; offset audited in "
        "test_environment_barrier_and_cone_offsets",
    ("EnvironmentStreetBuilders.cs", "BarrierStripe"):
        "stripe material on barrier/barrel/bike local geometry; placement "
        "clearance audited via MinRouteClearance/BarrierOffset",
    ("RingRoadStage.cs", "concrete barrier"):
        "comment describing the guardrail itself; offset audited separately",
}
PLACEMENT_RE = re.compile(
    r"AddBox|AddCylinder|Instantiate|TryCreateBarrier|BuildBarrier|"
    r"BuildClutter|localPosition|GroundPoint|CreatePrimitive")
PROP_RE = re.compile(r"wood|crate|barrier", re.I)


class Q1NoClutterInCorridorContractTest(unittest.TestCase):
    def test_no_unallowlisted_wood_crate_barrier_placements(self):
        offenders = []
        for root in (WORLD, RACE):
            for path in sorted(root.rglob("*.cs")):
                for lineno, line in enumerate(
                        read(path).splitlines(), start=1):
                    if not (PROP_RE.search(line) and PLACEMENT_RE.search(line)):
                        continue
                    if line.strip().startswith("//"):
                        continue
                    if any(path.name == f and token in line
                           for (f, token) in ALLOWLIST):
                        continue
                    offenders.append(
                        f"{path.relative_to(REPO_ROOT)}:{lineno}: {line.strip()}")
        self.assertEqual(
            [], offenders,
            "Unallowlisted wood/crate/barrier placement(s). Q1/NFS ss1: no "
            "obstacles inside the drivable road, decoration behind "
            "guardrails. Move it behind the guardrail face, or add an "
            "ALLOWLIST entry in this test with a justification that proves "
            "it cannot enter the corridor:\n" + "\n".join(offenders))

    def test_allowlist_entries_have_justifications(self):
        for key, why in ALLOWLIST.items():
            self.assertGreater(len(why), 30, f"allowlist {key} needs a real "
                                             "justification, not a waiver")

    def test_hero_builder_has_no_crate_or_wood_props(self):
        source = read(HERO)
        for token in ("Crate", "Wood", "crate", "wood"):
            self.assertNotIn(
                token, source,
                f"CairoTrackBuilder mentions {token!r}: hero track must have "
                "zero wood/crate furniture (NFS ss1/ss2, Gate Q1).")


if __name__ == "__main__":
    unittest.main()
