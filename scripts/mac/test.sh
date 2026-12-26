#!/bin/zsh
# Mac 版のすべてのテストを実行する。引数はそのまま dotnet test に渡す。
set -e
source "${0:A:h}/env.sh"
# テストの実行方法は global.json で決めており、今いるフォルダから探される。
cd $root/scripts/mac
failed=0
for project in $root/tests/FolDir.Mac*/*.csproj; do
  dotnet test --project $project "$@" || failed=1
done
exit $failed
