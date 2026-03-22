{
  description = "music-tools — FLAC/DSD→MP3 converter with metadata population";

  inputs = {
    nixpkgs.url     = "github:NixOS/nixpkgs/nixos-unstable";
    devenv.url      = "github:cachix/devenv";
    flake-parts.url = "github:hercules-ci/flake-parts";
    # default covers: x86_64-linux, aarch64-linux, x86_64-darwin, aarch64-darwin
    systems.url     = "github:nix-systems/default";
  };

  nixConfig = {
    extra-trusted-public-keys =
      "devenv.cachix.org-1:w1cLUi8dv3hnoSPGAuibQv+f9TZLr6cv/Hm9XgU50cw=";
    extra-substituters = "https://devenv.cachix.org";
  };

  outputs = inputs @ { flake-parts, systems, ... }:
    flake-parts.lib.mkFlake { inherit inputs; } {
      imports  = [ inputs.devenv.flakeModule ];
      systems  = import systems;

      perSystem = { pkgs, system, ... }:
      let
        # .NET 9 SDK — nixpkgs attribute is dotnet-sdk_9
        dotnetSdk = pkgs.dotnet-sdk_9;
      in
      {
        # ── Development shell: `nix develop` / `direnv allow` ────────────────
        devenv.shells.default =
          import ./nix/dev-shell.nix { inherit pkgs dotnetSdk; };

        # ── Release shell: `nix develop .#release` ───────────────────────────
        # Adds cross-compile toolchains for linux-arm64 and win-x64.
        # macOS targets still require a macOS machine.
        devenv.shells.release =
          import ./nix/release-shell.nix { inherit pkgs dotnetSdk; };

        # ── Nix package: `nix build` / `nix run` ─────────────────────────────
        # Requires nuget-deps.nix to be populated first (see nix/package.nix).
        packages.default =
          import ./nix/package.nix { inherit pkgs dotnetSdk; };
      };
    };
}
