# nuget-deps.nix — NuGet package lockfile for reproducible Nix builds.
#
# This file is generated automatically. Do not edit it by hand.
#
# To (re)generate after adding or updating NuGet packages:
#
#   1.  Enter the dev shell:
#         nix develop
#
#   2.  Run the fetch-deps helper that buildDotnetModule exposes:
#         nix build .#packages.x86_64-linux.default.passthru.fetch-deps
#         ./result nuget-deps.nix
#
#   3.  Commit the updated file:
#         git add nuget-deps.nix
#         git commit -m "chore: update nuget-deps.nix"
#
# Until this file is populated, `nix build` will fail.
# `nix develop`, `dotnet run`, and `./build.sh` do NOT require this file.
{}
