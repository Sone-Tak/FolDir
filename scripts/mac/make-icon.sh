#!/bin/zsh
# src/FolDir.Mac/Assets/ExploreMac.icns を作り直す。
set -e
source "${0:A:h}/env.sh"
work=$(mktemp -d)
cd $root/scripts/mac
EXPLOREMAC_ICON=$work/icon.png dotnet test --project $root/tests/FolDir.Mac.Tests --filter-method '*Shots.Icon'
mkdir $work/icon.iconset
# 16px と 32px の絵を入れると、macOS がその大きさのときだけ灰色の台座に載せて小さく表示する。
# 入れなければ大きい絵から縮小され、台座は付かない。
sips -z 64 64 $work/icon.png --out $work/icon.iconset/icon_32x32@2x.png >/dev/null
for s in 128 256 512; do
  sips -z $s $s $work/icon.png --out $work/icon.iconset/icon_${s}x$s.png >/dev/null
  sips -z $((s * 2)) $((s * 2)) $work/icon.png --out $work/icon.iconset/icon_${s}x$s@2x.png >/dev/null
done
iconutil -c icns $work/icon.iconset -o $root/src/FolDir.Mac/Assets/ExploreMac.icns
cp $work/icon.png $root/src/FolDir.Mac/Assets/icon.png
