# nix/release-shell.nix — Release shell.
# Extends the dev shell with cross-compilation toolchains for all five targets.
#
# Usage:
#   nix develop .#release
#   ./build.sh --all --release
#
# Targets and their linker requirements:
#   linux-x64    — host gcc (already present)
#   linux-arm64  — aarch64-linux-gnu cross toolchain
#   win-x64      — x86_64-w64-mingw32 cross toolchain
#   osx-x64      — only buildable on macOS (requires Apple linker + SDK)
#   osx-arm64    — only buildable on macOS (requires Apple linker + SDK)
#
# macOS targets must be built on a macOS GitHub Actions runner.
# The GitHub Actions workflow handles this correctly via the matrix strategy.
{ pkgs, dotnetSdk, ... }: {
  name = "music-tools-release";

  packages = with pkgs; [
    # Build
    dotnetSdk
    gcc

    # Linux arm64 cross-compile
    pkgsCross.aarch64-multiplatform.stdenv.cc

    # Windows x64 cross-compile (MinGW)
    pkgsCross.mingwW64.stdenv.cc

    # Runtime deps (for local smoke-testing after build)
    ffmpeg-full
    chromaprint

    # Release tooling
    zip
    git
  ];

  env.DOTNET_CLI_TELEMETRY_OPTOUT = "1";
  env.DOTNET_NOLOGO               = "1";

  enterShell = ''
    echo ""
    echo "  🎵  music-tools release shell"
    echo "  Build host only:  ./build.sh"
    echo "  Build all RIDs:   ./build.sh --all"
    echo "  Full release:     ./build.sh --all --release --version X.Y.Z"
    echo ""
    echo "  Note: osx-* targets require a macOS machine."
    echo ""
  '';
}
