# 🎵 music-tools

Native AOT command-line tool that:
- Converts **FLAC / DSD** (`.dsf`, `.dff`) → **MP3 V0** (VBR, transparent quality)
- Fetches and embeds **tags + album art** from free open APIs
- **Renames files** using a `{token}` template
- Preserves original folder structure throughout

`.opus` files are never re-encoded. They can be re-tagged with `--tag-opus`.

---

## External dependencies

### Runtime (binaries on PATH)

| Dependency | Required for | Install |
|---|---|---|
| **ffmpeg** (with `libmp3lame`) | `--input` conversion, cover art embedding | see below |
| **fpcalc** (`chromaprint`) | `--populate-metadata` fingerprinting only | see below |
| **ffprobe** | ships with ffmpeg — no separate install | — |

`--rename-only` has **zero external dependencies** — tag reading and writing uses the embedded TagLibSharp library.

### NuGet (embedded in binary, no install required)

| Package | Version | Purpose |
|---|---|---|
| `TagLibSharp` | 2.3.0 | Tag read/write for MP3, FLAC, Opus, DSF |
| `Microsoft.Extensions.DependencyInjection` | 9.0.0 | DI container |

### Install instructions

**NixOS / Nix** (recommended — use the provided shells):
```bash
nix develop          # dev shell: ffmpeg + fpcalc + .NET SDK
nix develop .#release  # release shell: + cross-compile toolchains
```

**Ubuntu / Debian:**
```bash
sudo apt install ffmpeg libchromaprint-tools
```

**macOS (Homebrew):**
```bash
brew install ffmpeg chromaprint
```

**Windows:**
```bash
winget install Gyan.FFmpeg acoustid.chromaprint
# or: scoop install ffmpeg chromaprint
```

---

## Download

Grab a binary from [Releases](../../releases) — no runtime required.

| Platform | File |
|---|---|
| Linux x64 | `music-tools-linux-x64` |
| Linux arm64 | `music-tools-linux-arm64` |
| Windows x64 | `music-tools-win-x64.exe` |
| macOS Intel | `music-tools-osx-x64` |
| macOS Apple Silicon | `music-tools-osx-arm64` |

Verify: `sha256sum --check SHA256SUMS`

---

## Usage

```
music-tools --input <dir> [options]

Core:
  -i, --input <dir>              Root music folder  [required]
  -n, --dry-run                  Preview without modifying files
  -p, --parallel <n>             Parallel ffmpeg jobs  [default: nproc/2]
  -h, --help                     Show this help

Conversion:
      --skip-conversion          Skip FLAC/DSD→MP3; work on existing files
      --keep-originals           Keep source FLAC/DSD after conversion

Metadata  (requires fpcalc + AcousticID key):
  -m, --populate-metadata        Fetch tags via AcousticID + MusicBrainz
      --tag-opus                 Also tag .opus files
  -k, --acoustid-key <key>       AcousticID key  (or ACOUSTID_API_KEY env)

Rename:
  -r, --rename-template <tmpl>   Rename using {token} template
      --rename-only              Rename from embedded tags only (no network)
```

### Rename tokens

`{title}` `{artist}` `{album}` `{album_artist}` `{year}` `{track}` `{track_total}`

### Examples

```bash
# Convert everything, delete originals
music-tools -i ~/Music

# Convert + fetch metadata + rename
music-tools -i ~/Music -m -k $KEY -r "{track}. {artist} - {title}"

# Skip conversion; fetch metadata for existing MP3s, rename
music-tools -i ~/Music --skip-conversion -m -k $KEY -r "{artist} - {title} ({year})"

# Rename from existing embedded tags — zero external dependencies
music-tools -i ~/Music --rename-only -r "{track}. {artist} - {title}"

# Dry-run preview
music-tools -i ~/Music --rename-only --dry-run -r "{artist} - {title} ({year})"
```

---

## Metadata pipeline

```
fpcalc (chromaprint)
  → AcousticID  (free key — https://acoustid.org/login)
  → MusicBrainz (free, no key)
  → Cover Art Archive (free, no key)
  → TagLibSharp writes ID3v2.3 (MP3) or Vorbis comments (Opus)
```

MusicBrainz rate limit (1 req/s) is respected automatically.
Matches below 85% confidence are rejected to prevent mis-tagging.

---

## Building from source

### Dev shell (NixOS / devenv)

```bash
git clone https://github.com/your-org/music-tools
cd music-tools
direnv allow           # or: nix develop

dotnet run --project src/MusicTools -- --help
./build.sh             # host AOT binary → dist/
```

### Release shell (cross-compilation)

```bash
nix develop .#release
./build.sh --all              # all five RIDs
./build.sh --all --release    # + versioned archives in dist/
```

macOS targets (`osx-x64`, `osx-arm64`) require a macOS machine and are
built by the GitHub Actions matrix — they cannot be cross-compiled from Linux.

### Manual (any OS with .NET 9 SDK)

```bash
# JIT run (for development)
dotnet run --project src/MusicTools -- --help

# Host-only AOT build
./build.sh

# Specific target
./build.sh --target linux-arm64

# All targets + release archives
./build.sh --all --release --version 1.2.3
```

### Publish profiles

All MSBuild publish settings live in per-RID profile files:
```
src/MusicTools/Properties/PublishProfiles/
  linux-x64.pubxml
  linux-arm64.pubxml
  win-x64.pubxml
  osx-x64.pubxml
  osx-arm64.pubxml
```

`build.sh` passes `-p:PublishProfile=<rid>` to `dotnet publish`; the profile
sets `RuntimeIdentifier`, `SelfContained`, and `PublishDir`.

### `nix build`

Requires `nuget-deps.nix` to be populated first:

```bash
nix build .#packages.x86_64-linux.default.passthru.fetch-deps
./result nuget-deps.nix
git add nuget-deps.nix && git commit -m "chore: update nuget lockfile"
nix build
```

---

## Project layout

```
music-tools/
├── src/MusicTools/
│   ├── Commands/
│   │   ├── ConvertCommandHandler.cs   orchestrates phases via RunMode switch
│   │   ├── ConvertOptions.cs          typed, validated CLI options (§6.2)
│   │   └── RunMode.cs                 discriminated union — illegal states unrepresentable (§6.1)
│   ├── Infrastructure/
│   │   ├── CliParser.cs               parses args → CliParseResult at the boundary
│   │   ├── CliParseResult.cs          discriminated union: Ok | Help | Error
│   │   ├── ConsoleOutput.cs           thread-safe coloured output
│   │   ├── ProcessRunner.cs           async process wrapper, deadlock-safe
│   │   └── ServiceRegistration.cs     DI wiring — single source of truth for lifetimes
│   ├── Json/
│   │   └── AppJsonContext.cs          STJ source-gen (AOT-safe, no reflection)
│   ├── Models/
│   │   ├── AcousticIdModels.cs        AcousticID JSON response types
│   │   ├── FpcalcOutput.cs            fpcalc -json output
│   │   └── TrackMeta.cs               resolved metadata record
│   ├── Services/
│   │   ├── AudioConverter.cs          ffmpeg conversion + TagLibSharp tag write
│   │   ├── DependencyChecker.cs       runtime binary availability + install hints
│   │   ├── FileRenamer.cs             {token} template engine + filename sanitisation
│   │   ├── FingerprintService.cs      fpcalc wrapper → FingerprintResult
│   │   ├── MetadataLookupService.cs   AcousticID → MusicBrainz → Cover Art Archive
│   │   └── TagReaderService.cs        TagLibSharp tag reader → TrackMeta
│   ├── Properties/PublishProfiles/    one .pubxml per RID
│   ├── MusicTools.csproj
│   ├── Program.cs
│   └── TrimmerRoots.xml
├── nix/
│   ├── dev-shell.nix                  development shell (ffmpeg + fpcalc + .NET SDK)
│   ├── release-shell.nix              release shell (+ cross-compile toolchains)
│   └── package.nix                    buildDotnetModule derivation
├── completions/                       bash / fish / zsh
├── .github/workflows/release.yml      matrix AOT builds for all 5 platforms
├── Directory.Build.props              solution-wide MSBuild defaults
├── Directory.Build.targets            solution-wide MSBuild target hooks
├── MusicTools.sln
├── build.sh                           thin orchestrator — git version + archive
├── flake.nix                          Nix flake (dev + release shells + nix build)
├── global.json                        pins .NET 9.0.x
└── nuget-deps.nix                     NuGet lockfile for nix build (generate once)
```

---

## Shell completions

```bash
# Bash
source completions/music-convert.bash

# Fish
cp completions/music-convert.fish ~/.config/fish/completions/music-tools.fish

# Zsh — add to fpath then compinit
fpath+=("$PWD/completions")
autoload -Uz compinit && compinit

# Or inside the dev shell:
install-completions [bash|fish|zsh]
```

---

## ffmpeg conversion settings

```
-codec:a libmp3lame   LAME encoder
-q:a 0                VBR V0 (~245 kbps average, transparent quality)
-id3v2_version 3      ID3v2.3 — broadest player compatibility
-write_id3v1 1        Also write ID3v1 for legacy players
```

Source files are deleted only after: exit code 0 **and** output exists **and** output ≥ 8 KB.

---

## Licence

[0BSD](LICENSE).
