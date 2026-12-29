import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parents[2]
CHECKER = REPOSITORY_ROOT / "scripts" / "check_assets.py"
LEGAL_NOTICE = (
    "C9 CommsClock isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games "
    "or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all "
    "associated properties are trademarks or registered trademarks of Riot Games, Inc."
)
CREDITS_HEADER = (
    "| Asset name | File path | Creator | Source | License | Attribution requirements |\n"
    "| --- | --- | --- | --- | --- | --- |\n"
)


class AssetGovernanceTests(unittest.TestCase):
    def test_exact_legal_notice_is_exempt(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "assets").mkdir()
            (root / "assets" / "CREDITS.md").write_text("# Asset Credits\n\n" + CREDITS_HEADER, encoding="utf-8")
            (root / "locales").mkdir()
            (root / "locales" / "en.json").write_text(
                json.dumps({"riot_legal_notice": LEGAL_NOTICE}), encoding="utf-8"
            )

            result = self.run_checker(root)

            self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    def test_prohibited_product_mark_in_data_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = self.make_root(Path(temporary_directory))
            (root / "data").mkdir()
            (root / "data" / "calls.json").write_text('{"label":"League of Legends"}', encoding="utf-8")

            result = self.run_checker(root)

            self.assertNotEqual(0, result.returncode)
            self.assertIn("League of Legends", result.stdout + result.stderr)

    def test_prohibited_asset_filename_and_missing_credit_are_rejected(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = self.make_root(Path(temporary_directory))
            (root / "assets" / "VALORANT.png").write_bytes(b"not an actual asset")

            result = self.run_checker(root)

            self.assertNotEqual(0, result.returncode)
            self.assertIn("VALORANT", result.stdout + result.stderr)
            self.assertIn("credit", (result.stdout + result.stderr).lower())

    def test_unverified_or_unlicensed_asset_credit_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = self.make_root(Path(temporary_directory))
            (root / "assets" / "arena.svg").write_text("<svg />", encoding="utf-8")
            (root / "assets" / "CREDITS.md").write_text(
                "# Asset Credits\n\n"
                + CREDITS_HEADER
                + "| Arena | assets/arena.svg | Unknown | Unverified source | Unknown | Unknown |\n",
                encoding="utf-8",
            )

            result = self.run_checker(root)

            self.assertNotEqual(0, result.returncode)
            self.assertIn("unverified", (result.stdout + result.stderr).lower())

    def test_unverified_source_is_rejected_when_other_credit_fields_are_complete(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = self.make_root(Path(temporary_directory))
            (root / "assets" / "arena.svg").write_text("<svg />", encoding="utf-8")
            (root / "assets" / "CREDITS.md").write_text(
                "# Asset Credits\n\n"
                + CREDITS_HEADER
                + "| Arena vector | assets/arena.svg | C9 team | Unverified download | CC0-1.0 | None required |\n",
                encoding="utf-8",
            )

            result = self.run_checker(root)

            self.assertNotEqual(0, result.returncode)
            self.assertIn("source", (result.stdout + result.stderr).lower())

    def test_complete_asset_provenance_record_passes(self):
        with tempfile.TemporaryDirectory() as temporary_directory:
            root = self.make_root(Path(temporary_directory))
            (root / "assets" / "arena.svg").write_text("<svg />", encoding="utf-8")
            (root / "assets" / "CREDITS.md").write_text(
                "# Asset Credits\n\n"
                + CREDITS_HEADER
                + "| Arena vector | assets/arena.svg | C9 CommsClock team | Original | CC0-1.0 | None required |\n",
                encoding="utf-8",
            )

            result = self.run_checker(root)

            self.assertEqual(0, result.returncode, result.stdout + result.stderr)

    @staticmethod
    def make_root(root: Path) -> Path:
        (root / "assets").mkdir(parents=True)
        (root / "assets" / "CREDITS.md").write_text(
            "# Asset Credits\n\n" + CREDITS_HEADER, encoding="utf-8"
        )
        return root

    @staticmethod
    def run_checker(root: Path) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [sys.executable, str(CHECKER), "--root", str(root)],
            check=False,
            capture_output=True,
            text=True,
            encoding="utf-8",
        )


if __name__ == "__main__":
    unittest.main()