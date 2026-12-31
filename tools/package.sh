#!/bin/bash
# Makes MinishMaker-World.zip and latest.txt in dist/ from bin/Release. The build number is the UTC time. The release number is in VERSION.
set -e
cd "$(dirname "$0")/.."
build=${BUILD:-$(date -u +%Y%m%d%H%M)}
name=MinishMaker-World
rm -rf dist; mkdir -p "dist/$name"
cp -r bin/Release/. "dist/$name/"
cp READ-ME-FIRST.txt LICENCE "dist/$name/"
[ -f world-window-source.patch ] && cp world-window-source.patch "dist/$name/"
find "dist/$name" \( -name '*.mdb' -o -name '*.pdb' -o -name '*.gba' -o -name 'play-base.*' -o -name 'UpdateTest*' -o -name tile-panel.txt -o -name window-places.txt -o -name look.txt -o -name crash-report.txt -o -name Settings.cfg \) -delete
echo "$build" > "dist/$name/version.txt"
cd dist
if command -v zip >/dev/null; then zip -qr "$name.zip" "$name"; else 7z a -bso0 "$name.zip" "$name"; fi
{ echo "build=$build"; echo "tag=$(tr -d '\r\n' < ../VERSION)"; echo "sha256=$(sha256sum "$name.zip" | cut -c1-64)"
  sed -n 's/^- /note=/p' ../release-notes.txt | head -n 10; } | tr -d '\r' > latest.txt # "Update app" shows these in a small box, so only the first 10
echo "$build"
