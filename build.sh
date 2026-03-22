#!/usr/bin/env bash
# build.sh — Thin orchestrator for native AOT releases.
#
# All MSBuild publish settings live in publish profiles:
#   src/MusicTools/Properties/PublishProfiles/<rid>.pubxml
#
# This script is responsible only for things MSBuild cannot do on its own:
#   • Deriving a version string from git tags
#   • Detecting the host RID for a default single-target build
#   • Renaming the published binary to include the RID in its filename
#   • Generating SHA-256 checksums
#   • Creating release archives (.tar.gz / .zip)
#
# Usage:
#   ./build.sh                        # host RID only
#   ./build.sh --all                  # all five target RIDs
#   ./build.sh --target linux-arm64   # one specific RID
#   ./build.sh --release              # also create versioned archives
#   ./build.sh --version 1.2.3        # override version
#   ./build.sh --debug                # echo every command (bash -x)
#
# Prerequisites:
#   dotnet SDK 9.x (provided by the devenv shell)
#   Cross-compile toolchains for non-host targets — see README.

set -euo pipefail

# ── Constants ─────────────────────────────────────────────────────────────────
SLN="MusicTools.sln"
DIST="dist"
ALL_RIDS=(linux-x64 linux-arm64 win-x64 osx-x64 osx-arm64)

# ── Argument parsing ───────────────────────────────────────────────────────────
BUILD_ALL=false
TARGET_RID=""
DO_RELEASE=false
DEBUG=false
VERSION=""

while [[ $# -gt 0 ]]; do
    case "$1" in
        --all)           BUILD_ALL=true ;;
        --target)        TARGET_RID="$2";  shift ;;
        --target=*)      TARGET_RID="${1#*=}" ;;
        --release)       DO_RELEASE=true ;;
        --version)       VERSION="$2";     shift ;;
        --version=*)     VERSION="${1#*=}" ;;
        --debug)         DEBUG=true ;;
        -h|--help)
            echo "Usage: ./build.sh [--all] [--target RID] [--release] [--version X.Y.Z]"
            echo "RIDs: ${ALL_RIDS[*]}"
            exit 0 ;;
        *) echo "Unknown argument: $1"; exit 1 ;;
    esac
    shift
done

[[ "$DEBUG" == true ]] && set -x

# ── Version stamp ──────────────────────────────────────────────────────────────
if [[ -z "$VERSION" ]]; then
    if git rev-parse --git-dir &>/dev/null; then
        # "v1.2.3-4-gabcdef" → strip leading "v"
        VERSION=$(git describe --tags --always --dirty 2>/dev/null | sed 's/^v//')
    fi
    VERSION="${VERSION:-0.0.0-dev}"
fi
# Numeric-only prefix for AssemblyVersion (no pre-release suffix)
VERSION_NUMERIC="${VERSION%%[-+]*}"
echo "📦  Version: $VERSION"

# ── Resolve target RID list ────────────────────────────────────────────────────
if [[ -n "$TARGET_RID" ]]; then
    RIDS=("$TARGET_RID")
elif [[ "$BUILD_ALL" == true ]]; then
    RIDS=("${ALL_RIDS[@]}")
else
    # Detect host RID from dotnet --info and map to a portable form
    RAW_RID=$(dotnet --info 2>/dev/null | awk '/^\s+RID:/{print $2}')
    case "$RAW_RID" in
        *linux*arm64*) HOST_RID=linux-arm64 ;;
        *linux*)       HOST_RID=linux-x64   ;;
        *win*x64*)     HOST_RID=win-x64     ;;
        *osx*arm64*)   HOST_RID=osx-arm64   ;;
        *osx*)         HOST_RID=osx-x64     ;;
        *)
            echo "Could not detect host RID from: '$RAW_RID'"
            echo "Pass --target <rid> explicitly."
            exit 1 ;;
    esac
    echo "🖥️   Host RID detected: $HOST_RID"
    RIDS=("$HOST_RID")
fi

# ── Build each RID via its publish profile ─────────────────────────────────────
mkdir -p "$DIST"

for RID in "${RIDS[@]}"; do
    PROFILE_FILE="src/MusicTools/Properties/PublishProfiles/${RID}.pubxml"
    if [[ ! -f "$PROFILE_FILE" ]]; then
        echo "ERROR: publish profile not found: $PROFILE_FILE"
        exit 1
    fi

    echo ""
    echo "▶  Building $RID (profile: $PROFILE_FILE)"

    # All MSBuild settings (RuntimeIdentifier, SelfContained, PublishAot,
    # PublishDir, etc.) come from the publish profile.
    # We only inject the version here because it is derived at build time from git.
    dotnet publish "$SLN" \
        --configuration    Release \
        -p:PublishProfile="${RID}" \
        -p:Version="${VERSION}" \
        -p:AssemblyVersion="${VERSION_NUMERIC}.0"

    # The profile's PublishDir is dist/publish-<rid>/.
    # The binary is always named "music-tools" (or "music-tools.exe" on Windows).
    PUB_DIR="${DIST}/publish-${RID}"
    SRC_BIN="${PUB_DIR}/music-tools"
    [[ "$RID" == win-* ]] && SRC_BIN="${PUB_DIR}/music-tools.exe"

    if [[ ! -f "$SRC_BIN" ]]; then
        echo "ERROR: expected binary not found: $SRC_BIN"
        exit 1
    fi

    # Rename to include RID so all binaries can sit in dist/ side-by-side
    DEST_BIN="${DIST}/music-tools-${RID}"
    [[ "$RID" == win-* ]] && DEST_BIN="${DEST_BIN}.exe"

    mv "$SRC_BIN" "$DEST_BIN"
    rm -rf "$PUB_DIR"

    SIZE=$(du -sh "$DEST_BIN" | cut -f1)
    echo "  ✓  $DEST_BIN  ($SIZE)"
done

# ── SHA-256 checksums ──────────────────────────────────────────────────────────
echo ""
echo "📋  Checksums:"
(
    cd "$DIST"
    sha256sum music-tools-* 2>/dev/null || shasum -a 256 music-tools-*
) | tee "$DIST/SHA256SUMS"

# ── Release archives ───────────────────────────────────────────────────────────
if [[ "$DO_RELEASE" == true ]]; then
    echo ""
    echo "📦  Creating release archives…"

    for RID in "${RIDS[@]}"; do
        BIN_BASE="music-tools-${RID}"
        [[ "$RID" == win-* ]] && BIN_BASE="${BIN_BASE}.exe"
        BIN_PATH="${DIST}/${BIN_BASE}"
        [[ ! -f "$BIN_PATH" ]] && continue

        STEM="music-tools-${RID}-${VERSION}"

        if [[ "$RID" == win-* ]]; then
            zip -j "${DIST}/${STEM}.zip" "$BIN_PATH" README.md
            echo "  → ${DIST}/${STEM}.zip"
        else
            tar -czf "${DIST}/${STEM}.tar.gz" \
                -C "$DIST"  "$(basename "$BIN_PATH")" \
                -C "$(pwd)" README.md
            echo "  → ${DIST}/${STEM}.tar.gz"
        fi
    done

    # Refresh checksums to include the archives
    (
        cd "$DIST"
        sha256sum music-tools-* 2>/dev/null || shasum -a 256 music-tools-*
    ) > "$DIST/SHA256SUMS"

    echo ""
    echo "✅  Release artefacts in $DIST/:"
    ls -lh "$DIST/"
fi
