#!/usr/bin/env bash
# Remove reproducible rehearsal artifacts. Keep database volumes, backups and keys.
set -euo pipefail
repo_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$repo_dir"
host_cache=false
images=false
build_cache=false
for argument in "$@"; do
  case "$argument" in
    --host-cache) host_cache=true ;;
    --images) images=true ;;
    --build-cache) build_cache=true ;;
    *) printf 'Unknown option: %s\n' "$argument" >&2; exit 1 ;;
  esac
done

if "$host_cache"; then
  test -f frontend/package-lock.json
  rm -rf -- frontend/node_modules frontend/.angular frontend/dist
  printf '%s\n' 'Removed generated frontend dependencies and build cache. Restore with npm ci.'
fi

if ! docker info >/dev/null 2>&1; then
  printf '%s\n' 'Docker is unavailable. Host cleanup is complete; managed Docker recovery is required for container cleanup.' >&2
  df -h "$repo_dir"
  exit 2
fi

for project in comunitapp-lab comunitapp-restored; do
  container_ids="$(docker ps -aq --filter "label=com.docker.compose.project=$project")"
  if [[ -n "$container_ids" ]]; then
    mapfile -t containers <<< "$container_ids"
    docker rm -f "${containers[@]}"
  fi
done

if "$images"; then
  for tag in comunitapp-api:lab comunitapp-web:lab comunitapp-operations:lab; do
    if docker image inspect "$tag" >/dev/null 2>&1; then docker image rm "$tag"; fi
  done
fi
if "$build_cache"; then
  # Explicit opt-in: this removes reusable build cache for the entire Docker engine.
  docker builder prune --force
fi
df -h "$repo_dir"
