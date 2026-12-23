#!/bin/zsh
# 開発用に起動する。アプリの形にしていないため、種類名などは英語になる。
set -e
source "${0:A:h}/env.sh"
dotnet run --project $root/src/FolDir.Mac -- "$@"
