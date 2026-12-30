import json, sys, tempfile, unittest
from pathlib import Path
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import generate_afareet_asset_kit as gen
import validate_afareet_asset_kit as val

class AssetKitTests(unittest.TestCase):
    def test_deterministic_budgets_and_candidate_state(self):
        with tempfile.TemporaryDirectory() as a, tempfile.TemporaryDirectory() as b:
            ma, mb = gen.generate(Path(a)), gen.generate(Path(b))
            self.assertEqual([x["sha256"] for x in ma["assets"]],
                             [x["sha256"] for x in mb["assets"]])  # determinism
            self.assertEqual(val.validate(Path(a)), [])
            self.assertTrue(all(x["reviewState"]=="candidate" for x in ma["assets"]))
            self.assertTrue(all(x["triangles"]<=x["triangleBudget"] for x in ma["assets"]))
            facades=[x for x in ma["assets"] if x["kind"]=="facade" and x["lod"]==0]
            self.assertEqual(len(facades),3)
            self.assertEqual(len({x["sha256"] for x in facades}),3)  # real variants
    def test_validator_rejects_promotion(self):
        with tempfile.TemporaryDirectory() as a:
            gen.generate(Path(a)); p=Path(a)/"asset_kit_manifest.json"
            man=json.loads(p.read_text()); man["assets"][0]["reviewState"]="approved"
            p.write_text(json.dumps(man))
            self.assertTrue(any("promoted" in e for e in val.validate(Path(a))))
if __name__=="__main__": unittest.main()
