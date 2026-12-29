#!/usr/bin/env bash
set -euo pipefail

script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if command -v python3 >/dev/null 2>&1; then
  exec python3 "$script_dir/check_assets.py" "$@"
fi

if command -v python >/dev/null 2>&1; then
  exec python "$script_dir/check_assets.py" "$@"
fi

printf '%s\n' 'Python 3 is required to validate asset governance.' >&2
exit 2