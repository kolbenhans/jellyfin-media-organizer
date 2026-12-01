#!/usr/bin/env bash
# Baut das Plugin: dist/MediaOrganizer_<ver>.zip (DLL + meta.json im Wurzelverzeichnis; wird als GitHub-Release-Asset hochgeladen),
# manifest.json (Repository-Manifest, ins Repo einchecken) und dist/MediaOrganizer_<ver>/ für die manuelle Installation.
# Aufruf: ./build.sh            (GitHub-Repo aus $REPO, Standard kolbenhans/jellyfin-media-organizer)
set -euo pipefail
cd "$(dirname "$0")"
REPO="${REPO:-kolbenhans/jellyfin-media-organizer}"
ver=$(python3 -c "import json;print(json.load(open('meta.json'))['version'])")
dotnet build -c Release -nologo
rm -rf dist && mkdir -p "dist/MediaOrganizer_$ver"
cp bin/Release/net10.0/Jellyfin.Plugin.MediaOrganizer.dll meta.json "dist/MediaOrganizer_$ver"/
(cd "dist/MediaOrganizer_$ver" && zip -qj "../MediaOrganizer_$ver.zip" Jellyfin.Plugin.MediaOrganizer.dll meta.json)
sum=$(md5sum "dist/MediaOrganizer_$ver.zip" | cut -d' ' -f1)
python3 - "$ver" "$REPO" "$sum" <<'PY'
import json, sys
ver, repo, sum_ = sys.argv[1:]
m = json.load(open('meta.json'))
try:
    old = json.load(open('manifest.json'))[0]['versions']
except Exception:
    old = []
old = [v for v in old if v['version'] != ver]
manifest = [{
    "guid": m["guid"], "name": m["name"], "description": m["description"], "overview": m["overview"],
    "owner": m["owner"], "category": m["category"],
    "imageUrl": f"https://raw.githubusercontent.com/{repo}/main/assets/logo.png",
    "versions": [{
        "version": ver, "changelog": m.get("changelog", ""), "targetAbi": m["targetAbi"],
        "sourceUrl": f"https://github.com/{repo}/releases/download/v{ver}/MediaOrganizer_{ver}.zip", "checksum": sum_, "timestamp": __import__("datetime").datetime.now(__import__("datetime").timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }] + old,
}]
json.dump(manifest, open('manifest.json', 'w'), indent=2, ensure_ascii=False)
PY
echo "fertig: dist/MediaOrganizer_$ver.zip  md5=$sum"
echo "Repository-URL: https://raw.githubusercontent.com/$REPO/main/manifest.json"
