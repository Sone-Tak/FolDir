#!/bin/zsh
# すべてのテストを実行する。引数はそのまま dotnet test に渡す。
set -e
source "${0:A:h}/env.sh"
# テストの実行方法は global.json で決めており、今いるフォルダから探される。
cd $root/scripts/mac
dotnet test --solution $root/FolDir.Mac.slnx "$@"
