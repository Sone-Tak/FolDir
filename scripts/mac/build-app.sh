#!/bin/zsh
# Native AOT でビルドし、dist/ExploreMac.app を作る。
set -e
source "${0:A:h}/env.sh"
arch=$([[ $(uname -m) == arm64 ]] && echo arm64 || echo x64)
publish=$root/artifacts/publish
app=$root/dist/ExploreMac.app
rm -rf $publish $app
dotnet publish $root/src/FolDir.Mac -c Release -r osx-$arch -o $publish
mkdir -p $app/Contents/MacOS $app/Contents/Resources
cp $publish/ExploreMac $publish/*.dylib $app/Contents/MacOS/
cp $root/src/FolDir.Mac/Assets/Info.plist $app/Contents/
cp $root/src/FolDir.Mac/Assets/ExploreMac.icns $app/Contents/Resources/
# 配布用の証明書ではなく、この Mac で動かすための簡易署名。
codesign --force --deep --sign - $app
echo "できました: $app"
