#!/usr/bin/env bash
set -euo pipefail

extension_dir=$(cd -- "$(dirname -- "$0")/.." && pwd)
output_dir=${1:?Pass the npm archive output directory}

(
  cd -- "$extension_dir"
  npm ci --ignore-scripts --no-audit --no-fund >&2
  npm run typecheck >&2
  npm test >&2
)
bash "$extension_dir/scripts/pack-release.sh" "$output_dir"
