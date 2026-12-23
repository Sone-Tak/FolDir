# source して使う。プロジェクト内の .dotnet に SDK を置き、システムの .NET には触れない。
root=${0:A:h:h:h}
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
if [[ ! -x $root/.dotnet/dotnet ]]; then
  curl -fsSL https://dot.net/v1/dotnet-install.sh -o $root/.dotnet-install.sh
  bash $root/.dotnet-install.sh --channel 10.0 --install-dir $root/.dotnet --no-path
  rm -f $root/.dotnet-install.sh
fi
export DOTNET_ROOT=$root/.dotnet PATH=$root/.dotnet:$PATH
