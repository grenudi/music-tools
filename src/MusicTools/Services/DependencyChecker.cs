using System.Runtime.InteropServices;

using MusicTools.Infrastructure;

namespace MusicTools.Services;

/// <summary>
///     Checks for required external binaries at startup and prints friendly,
///     platform-specific install instructions when they are missing.
///     Dependency map
///     ─────────────
///     ffmpeg   — required for audio conversion (FLAC/DSD → MP3).
///     ffprobe ships in the same package and is always present
///     when ffmpeg is.
///     fpcalc   — required only for --populate-metadata.
///     Part of the chromaprint package, separate from ffmpeg.
///     TagLibSharp (embedded) handles all tag reading and writing, so
///     --rename-only has zero external dependencies.
/// </summary>
public sealed class DependencyChecker(ProcessRunner runner, ConsoleOutput @out)
{
    public async Task<bool> CheckForConversionAsync(CancellationToken ct)
    {
        if (await IsOnPathAsync("ffmpeg", ["-version"], ct))
        {
            return true;
        }

        @out.Error("✗  ffmpeg not found in PATH.");
        @out.Error("   ffmpeg is required for audio conversion (FLAC/DSD → MP3).");
        @out.Blank();
        PrintInstallAdvice("ffmpeg");
        return false;
    }

    public async Task<bool> CheckForFingerprintAsync(CancellationToken ct)
    {
        if (await IsOnPathAsync("fpcalc", ["-version"], ct))
        {
            return true;
        }

        @out.Error("✗  fpcalc not found in PATH.");
        @out.Error("   fpcalc (chromaprint) is required for --populate-metadata.");
        @out.Blank();
        PrintInstallAdvice("chromaprint");
        return false;
    }

    /// <summary>
    ///     Prints a dependency status table — useful as a quick smoke-test
    ///     before a long batch run.
    /// </summary>
    public async Task PrintStatusAsync(CancellationToken ct)
    {
        @out.Header("🔍  Dependency status");
        @out.Blank();

        await PrintRow("ffmpeg", ["-version"], "audio conversion", ct);
        await PrintRow("ffprobe", ["-version"], "tag reading (fallback only)", ct);
        await PrintRow("fpcalc", ["-version"], "--populate-metadata", ct);
        @out.Info("  TagLibSharp   ✓  (embedded — tag read/write, always available)");
        @out.Blank();
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private async Task<bool> IsOnPathAsync(
        string tool, string[] probeArgs, CancellationToken ct)
    {
        try
        {
            ProcessRunner.Result r = await runner.RunAsync(tool, probeArgs, ct);
            return r.ExitCode == 0;
        }
        catch { return false; }
    }

    private async Task PrintRow(
        string tool, string[] probeArgs, string purpose, CancellationToken ct)
    {
        bool found = await IsOnPathAsync(tool, probeArgs, ct);
        string mark = found ? "✓" : "✗ missing";
        @out.Info($"  {tool,-14}{mark,-12}  {purpose}");
    }

    private void PrintInstallAdvice(string pkg)
    {
        @out.Info("   Install instructions:");
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            @out.Info($"     NixOS (flake):   nix shell nixpkgs#{pkg}");
            @out.Info($"     NixOS (config):  environment.systemPackages = [ pkgs.{pkg} ];");
            @out.Info($"     Ubuntu/Debian:   sudo apt install {AptName(pkg)}");
            @out.Info($"     Arch:            sudo pacman -S {pkg}");
            @out.Info($"     Fedora:          sudo dnf install {pkg}");
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            @out.Info($"     Homebrew:        brew install {pkg}");
            @out.Info($"     MacPorts:        sudo port install {MacPortsName(pkg)}");
            @out.Info($"     Nix:             nix shell nixpkgs#{pkg}");
        }
        else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            @out.Info($"     Winget:          winget install {WingetId(pkg)}");
            @out.Info($"     Scoop:           scoop install {pkg}");
            @out.Info($"     Chocolatey:      choco install {pkg}");
            @out.Info("     Manual:          https://ffmpeg.org/download.html");
        }
    }

    private static string AptName(string pkg) =>
        pkg switch { "ffmpeg" => "ffmpeg", "chromaprint" => "libchromaprint-tools", _ => pkg };

    private static string MacPortsName(string pkg) =>
        pkg switch { "ffmpeg" => "ffmpeg", "chromaprint" => "chromaprint", _ => pkg };

    private static string WingetId(string pkg) =>
        pkg switch { "ffmpeg" => "Gyan.FFmpeg", "chromaprint" => "acoustid.chromaprint", _ => pkg };
}
