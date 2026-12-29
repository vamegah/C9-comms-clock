import argparse
import re
import sys
from pathlib import Path


LEGAL_NOTICE = (
    "C9 CommsClock isn't endorsed by Riot Games and doesn't reflect the views or opinions of Riot Games "
    "or anyone officially involved in producing or managing Riot Games properties. Riot Games, and all "
    "associated properties are trademarks or registered trademarks of Riot Games, Inc."
)
PROHIBITED_MARKS = re.compile(r"\b(?:Riot\s+Games|League\s+of\s+Legends|VALORANT)\b", re.IGNORECASE)
REQUIRED_CREDIT_COLUMNS = (
    "asset name",
    "file path",
    "creator",
    "source",
    "license",
    "attribution requirements",
)
MISSING_VALUES = {"", "unknown", "unverified", "tbd", "to be determined", "no license", "n/a"}


def fail(message: str, failures: list[str]) -> None:
    failures.append(message)


def check_mark_content(path: Path, root: Path, failures: list[str]) -> None:
    try:
        content = path.read_text(encoding="utf-8")
    except (OSError, UnicodeError) as error:
        fail(f"Cannot read {path.relative_to(root)}: {error}", failures)
        return

    content = content.replace(LEGAL_NOTICE, "")
    matches = sorted({match.group(0) for match in PROHIBITED_MARKS.finditer(content)})
    if matches:
        fail(f"Prohibited product mark(s) {', '.join(matches)} found in {path.relative_to(root)}.", failures)


def parse_credit_rows(path: Path, root: Path, failures: list[str]) -> dict[str, dict[str, str]]:
    if not path.is_file():
        fail("assets/CREDITS.md is missing.", failures)
        return {}

    lines = path.read_text(encoding="utf-8").splitlines()
    header_index = next((index for index, line in enumerate(lines) if line.strip().startswith("|")), None)
    if header_index is None:
        fail("assets/CREDITS.md has no asset provenance table.", failures)
        return {}

    headers = [cell.strip().lower() for cell in lines[header_index].strip().strip("|").split("|")]
    if tuple(headers) != REQUIRED_CREDIT_COLUMNS:
        fail("assets/CREDITS.md provenance table must list asset name, file path, creator, source, license, and attribution requirements.", failures)
        return {}

    rows: dict[str, dict[str, str]] = {}
    for line in lines[header_index + 1 :]:
        stripped = line.strip()
        if not stripped.startswith("|") or set(stripped.replace("|", "").replace(" ", "")) <= {"-", ":"}:
            continue

        cells = [cell.strip() for cell in stripped.strip("|").split("|")]
        if len(cells) != len(REQUIRED_CREDIT_COLUMNS):
            fail("assets/CREDITS.md contains a malformed provenance row.", failures)
            continue

        record = dict(zip(REQUIRED_CREDIT_COLUMNS, cells, strict=True))
        file_path = record["file path"].replace("\\", "/")
        if not file_path.startswith("assets/") or file_path == "assets/CREDITS.md":
            fail(f"Invalid credited asset path: {file_path}.", failures)
            continue

        if file_path in rows:
            fail(f"Duplicate asset credit for {file_path}.", failures)
        rows[file_path] = record

        missing = [
            column
            for column, value in record.items()
            if not value.strip()
            or any(marker in value.strip().casefold() for marker in MISSING_VALUES if marker)
        ]
        if missing:
            fail(f"Asset credit for {file_path} is incomplete or unverified: {', '.join(missing)}.", failures)

    return rows


def check_assets(root: Path) -> list[str]:
    failures: list[str] = []
    root = root.resolve()

    data_directory = root / "data"
    if data_directory.is_dir():
        for path in sorted(data_directory.rglob("*.json")):
            check_mark_content(path, root, failures)

    locale_directory = root / "locales"
    if locale_directory.is_dir():
        for path in sorted(locale_directory.rglob("*.json")):
            check_mark_content(path, root, failures)

    source_directory = root / "src"
    if source_directory.is_dir():
        for suffix in ("*.axaml", "*.cs"):
            for path in sorted(source_directory.rglob(suffix)):
                check_mark_content(path, root, failures)

    assets_directory = root / "assets"
    credits = parse_credit_rows(assets_directory / "CREDITS.md", root, failures)
    if (assets_directory / "CREDITS.md").is_file():
        check_mark_content(assets_directory / "CREDITS.md", root, failures)
    actual_assets: set[str] = set()
    if assets_directory.is_dir():
        for path in sorted(assets_directory.rglob("*")):
            if not path.is_file() or path.name.casefold() == "credits.md":
                continue

            relative_path = path.relative_to(root).as_posix()
            actual_assets.add(relative_path)
            matches = sorted({match.group(0) for match in PROHIBITED_MARKS.finditer(relative_path)})
            if matches:
                fail(f"Prohibited product mark(s) {', '.join(matches)} found in asset filename {relative_path}.", failures)
            if relative_path not in credits:
                fail(f"Asset {relative_path} has no provenance credit.", failures)

    for credited_path in sorted(credits.keys() - actual_assets):
        fail(f"Credit points to missing asset {credited_path}.", failures)

    if failures:
        return failures

    return []


def main() -> int:
    parser = argparse.ArgumentParser(description="Validate approved asset provenance and product-mark rules.")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[1])
    arguments = parser.parse_args()

    failures = check_assets(arguments.root)
    if failures:
        for failure in failures:
            print(f"ERROR: {failure}", file=sys.stderr)
        return 1

    print("Asset governance checks passed.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())