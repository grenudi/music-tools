# nix/package.nix — Reproducible Nix derivation for music-tools.
#
# Produces a wrapped native AOT binary with ffmpeg and fpcalc on PATH,
# so `nix run` works with zero manual setup.
#
# Before the first `nix build` you must populate nuget-deps.nix:
#
#   # 1. Enter the dev shell
#   nix develop
#
#   # 2. Generate the lockfile
#   nix build .#packages.x86_64-linux.default.passthru.fetch-deps
#   ./result nuget-deps.nix
#
#   # 3. Commit nuget-deps.nix, then nix build works offline
#   git add nuget-deps.nix && git commit -m "chore: populate nuget lockfile"
#
{ pkgs, dotnetSdk, version ? "0.0.0-dev" }:

pkgs.buildDotnetModule {
  pname   = "music-tools";
  inherit version;
  src     = ./..;    # repo root (one level up from nix/)

  projectFile = "MusicTools.sln";
  nugetDeps   = ./../nuget-deps.nix;

  dotnet-sdk     = dotnetSdk;
  dotnet-runtime = pkgs.dotnetCorePackages.runtime_9_0;

  nativeBuildInputs = with pkgs; [
    gcc     # C linker for native AOT link step
    zlib    # compression library linked by the AOT runtime
  ];

  selfContainedBuild = true;

  dotnetFlags = [
    "-p:PublishProfile=linux-x64"
    "-p:Version=${version}"
  ];

  executables = [ "music-tools" ];

  # Wrap the binary so ffmpeg and fpcalc are always on PATH.
  # This makes `nix run` work with zero manual PATH setup.
  runtimeDeps = with pkgs; [
    ffmpeg-full  # ffmpeg + ffprobe (required for conversion)
    chromaprint  # fpcalc (required for --populate-metadata)
  ];

  postInstall = ''
    install -Dm644 completions/music-convert.bash \
      $out/share/bash-completion/completions/music-tools
    install -Dm644 completions/music-convert.fish \
      $out/share/fish/vendor_completions.d/music-tools.fish
    install -Dm644 completions/_music-convert \
      $out/share/zsh/site-functions/_music-tools
  '';
}
