# nix/dev-shell.nix — Development shell.
# Provides everything needed to build, run, and test music-tools locally.
#
# Usage (via flake):
#   nix develop        — enter the shell
#   direnv allow       — auto-enter via .envrc
{ pkgs, dotnetSdk, ... }: {
  name = "music-tools-dev";

  packages = with pkgs; [
    # Build
    dotnetSdk   # .NET 9 SDK — compile, run, test
    gcc         # C linker for native AOT

    # Runtime deps (needed to actually use the built binary)
    ffmpeg-full # ffmpeg + ffprobe
    chromaprint # fpcalc — required for --populate-metadata

    # Dev utilities
    mediainfo   # inspect output files
    id3v2       # quick tag CLI inspection
  ];

  env.DOTNET_CLI_TELEMETRY_OPTOUT = "1";
  env.DOTNET_NOLOGO               = "1";

  enterShell = ''
    echo ""
    echo "  🎵  music-tools dev"
    echo "  Run:    dotnet run --project src/MusicTools -- --help"
    echo "  Build:  ./build.sh"
    echo ""
  '';

  scripts.install-completions.exec = ''
    case "''${1:-bash}" in
      bash) cat "$DEVENV_ROOT/completions/music-convert.bash" >> ~/.bashrc
            echo "✓ bash completions → ~/.bashrc" ;;
      fish) mkdir -p ~/.config/fish/completions
            cp "$DEVENV_ROOT/completions/music-convert.fish" \
               ~/.config/fish/completions/music-tools.fish
            echo "✓ fish completions installed" ;;
      zsh)  echo "Add to .zshrc:"
            echo "  fpath+=(\"$DEVENV_ROOT/completions\")"
            echo "  autoload -Uz compinit && compinit" ;;
      *)    echo "Usage: install-completions [bash|fish|zsh]"; exit 1 ;;
    esac
  '';
}
