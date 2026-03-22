using MusicTools.Commands;
using MusicTools.Services;

namespace MusicTools.Infrastructure;

/// Parses raw CLI arguments into a
/// <see cref="CliParseResult" />
/// (§6.2 — parse, don't validate).
/// This is the only place raw strings enter the system; everything downstream
/// receives typed, validated values.
/// Supports both
/// <c>--flag value</c>
/// and
/// <c>--flag=value</c>
/// forms.
internal static class CliParser
{
    public static CliParseResult Parse(string[] args)
    {
        if (args.Length == 0 || HasFlag(args, "--help", "-h"))
        {
            return new CliParseResult.Help();
        }

        if (GetOption(args, "--input", "-i") is not { } inputStr)
        {
            return Fail("--input / -i is required.");
        }

        if (!Directory.Exists(inputStr))
        {
            return Fail($"Directory not found: {inputStr}");
        }

        int parallel = Math.Max(1, Environment.ProcessorCount / 2);
        if (GetOption(args, "--parallel", "-p") is { } parallelStr)
        {
            if (!int.TryParse(parallelStr, out parallel) || parallel < 1)
            {
                return Fail($"--parallel must be a positive integer, got: {parallelStr}");
            }
        }

        bool tagOpus = HasFlag(args, "--tag-opus");
        bool populateMeta = HasFlag(args, "--populate-metadata", "-m");
        string? acoustidKey = GetOption(args, "--acoustid-key", "-k")
                              ?? Environment.GetEnvironmentVariable("ACOUSTID_API_KEY");
        string? renameTemplate = GetOption(args, "--rename-template", "-r");

        // Validate rename template at the boundary so no invalid template reaches the interior
        if (renameTemplate is not null)
        {
            if (FileRenamer.Validate(renameTemplate) is { } templateErr)
            {
                return Fail($"Invalid --rename-template: {templateErr}");
            }
        }

        // Determine run mode — the three cases are mutually exclusive (§6.1)
        RunMode mode;
        if (HasFlag(args, "--rename-only"))
        {
            if (populateMeta)
            {
                return Fail(
                    "--rename-only and --populate-metadata are mutually exclusive.\n" +
                    "  To fetch metadata AND rename: --skip-conversion --populate-metadata --rename-template \"...\"");
            }

            if (renameTemplate is null)
            {
                return Fail(
                    "--rename-only requires --rename-template \"<template>\".\n" +
                    "  Example: --rename-only --rename-template \"{track}. {artist} - {title}\"");
            }

            mode = new RunMode.RenameFromTags();
        }
        else if (HasFlag(args, "--skip-conversion"))
        {
            mode = new RunMode.TagOnly();
        }
        else
        {
            mode = new RunMode.Convert();
        }

        return new CliParseResult.Ok(new ConvertOptions(
            new DirectoryInfo(inputStr),
            mode,
            populateMeta,
            tagOpus,
            acoustidKey,
            HasFlag(args, "--dry-run", "-n"),
            parallel,
            HasFlag(args, "--keep-originals"),
            renameTemplate
        ));
    }

    public static void PrintHelp() => Console.WriteLine("""
                                                        music-tools — Convert FLAC/DSD to MP3 V0, populate metadata, rename files

                                                        Usage:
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
                                                              --tag-opus                 Also tag .opus files (needs -m)
                                                          -k, --acoustid-key <key>       AcousticID key  (or ACOUSTID_API_KEY env)

                                                        Rename:
                                                          -r, --rename-template <tmpl>   Rename using {token} template
                                                              --rename-only              Rename from embedded tags, no network calls
                                                                                         (requires --rename-template)

                                                        Rename tokens:
                                                          {title}  {artist}  {album}  {album_artist}  {year}  {track}  {track_total}

                                                        Register a free AcousticID key at https://acoustid.org/login

                                                        Examples:
                                                          music-tools -i ~/Music
                                                          music-tools -i ~/Music -m -k abc123 -r "{track}. {artist} - {title}"
                                                          music-tools -i ~/Music --skip-conversion -m -k abc123 -r "{artist} - {title} ({year})"
                                                          music-tools -i ~/Music --rename-only -r "{track}. {artist} - {title}"
                                                          music-tools -i ~/Music --rename-only --dry-run -r "{artist} - {title} ({year})"
                                                        """);

    private static CliParseResult.Invalid Fail(string msg) => new(msg);

    private static bool HasFlag(string[] args, params string[] names)
    {
        foreach (string arg in args)
        foreach (string name in names)
        {
            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string? GetOption(string[] args, params string[] names)
    {
        for (int i = 0; i < args.Length; i++)
        {
            foreach (string name in names)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)
                    && i + 1 < args.Length)
                {
                    return args[i + 1];
                }

                if (args[i].StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
                {
                    return args[i][(name.Length + 1)..];
                }
            }
        }

        return null;
    }
}
