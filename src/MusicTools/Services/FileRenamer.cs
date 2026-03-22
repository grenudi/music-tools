using System.Text;
using System.Text.RegularExpressions;

using MusicTools.Models;

namespace MusicTools.Services;

/// <summary>
///     Applies a user-supplied filename template to a <see cref="TrackMeta" />
///     and renames the file, preserving its directory and extension.
///     Template syntax
///     ───────────────
///     Tokens are written as <c>{token_name}</c>.  Unknown tokens are left as-is.
///     Available tokens:
///     {title}        Track title
///     {artist}       Primary artist
///     {album}        Album name
///     {album_artist} Album artist (falls back to artist)
///     {year}         Four-digit release year (empty string if unknown)
///     {track}        Zero-padded track number, e.g. "03"  (empty if unknown)
///     {track_total}  Total tracks on the disc, e.g. "12"  (empty if unknown)
///     Example templates
///     ─────────────────
///     "{track}. {title}"                      →  "03. One More Time"
///     "{artist} - {title}"                    →  "Daft Punk - One More Time"
///     "{artist} - {title} ({year})"           →  "Daft Punk - One More Time (2001)"
///     "{track}. {artist} - {title} [{album}]" →  "03. Daft Punk - One More Time [Discovery]"
///     Note on richer templating
///     ─────────────────────────
///     This engine intentionally covers the common cases with zero dependencies.
///     If you need conditionals, filters, or loops, <c>Scriban</c> (NuGet) is the
///     recommended C# template library — it is Liquid-compatible, actively
///     maintained, and has good AOT support via source generators as of v4.
/// </summary>
public static class FileRenamer
{
    // Characters forbidden in filenames on Windows (most restrictive superset).
    // We strip path separators too so a rogue tag cannot escape its directory.
    private static readonly char[] ForbiddenChars =
        ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    // Compiled regexes — built once, reused for every rename call.
    private static readonly Regex MultiWhitespace = new(@"\s{2,}", RegexOptions.Compiled);
    private static readonly Regex MultiHyphen = new(@"-{2,}", RegexOptions.Compiled);
    private static readonly Regex TrailingDotsSpaces = new(@"[. ]+$", RegexOptions.Compiled);
    private static readonly Regex LeadingDotsSpaces = new(@"^[. ]+", RegexOptions.Compiled);
    private static readonly Regex TokenPattern = new(@"\{(\w+)\}", RegexOptions.Compiled);

    // Windows reserved base names (case-insensitive).
    private static readonly HashSet<string> WindowsReserved = new(
        StringComparer.OrdinalIgnoreCase)
    {
        "CON",
        "PRN",
        "AUX",
        "NUL",
        "COM1",
        "COM2",
        "COM3",
        "COM4",
        "COM5",
        "COM6",
        "COM7",
        "COM8",
        "COM9",
        "LPT1",
        "LPT2",
        "LPT3",
        "LPT4",
        "LPT5",
        "LPT6",
        "LPT7",
        "LPT8",
        "LPT9"
    };

    /// <summary>
    ///     Validates that <paramref name="template" /> contains at least one
    ///     recognised token.  Returns an error message, or null if valid.
    /// </summary>
    public static string? Validate(string template)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return "Rename template must not be empty.";
        }

        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "title",
            "artist",
            "album",
            "album_artist",
            "year",
            "track",
            "track_total"
        };

        var tokens = TokenPattern.Matches(template)
            .Select(m => m.Groups[1].Value)
            .ToList();

        if (tokens.Count == 0)
        {
            return "Rename template must contain at least one {token} placeholder.";
        }

        var unknown = tokens
            .Except(known, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (unknown.Count > 0)
        {
            return $"Unknown template token(s): {string.Join(", ", unknown.Select(t => $"{{{t}}}"))}. "
                   + $"Known tokens: {string.Join(", ", known.Select(t => $"{{{t}}}"))}";
        }

        return null; // valid
    }

    /// <summary>
    ///     Expands <paramref name="template" /> using <paramref name="meta" />
    ///     and renames <paramref name="file" /> in-place, keeping its directory
    ///     and extension unchanged.
    /// </summary>
    /// <param name="dryRun">
    ///     When true, computes and returns the target <see cref="FileInfo" /> without
    ///     actually moving the file.
    /// </param>
    /// <returns>
    ///     The new <see cref="FileInfo" /> on success (or what it would be in dry-run),
    ///     or null when the name would be unchanged or the template expands to blank.
    /// </returns>
    public static FileInfo? Rename(
        FileInfo file,
        TrackMeta meta,
        string template,
        bool dryRun = false)
    {
        string expanded = Expand(template, meta);
        if (string.IsNullOrWhiteSpace(expanded))
        {
            return null;
        }

        string sanitised = Sanitise(expanded);
        if (string.IsNullOrWhiteSpace(sanitised))
        {
            return null;
        }

        string newName = sanitised + file.Extension;
        string newPath = Path.Combine(file.DirectoryName!, newName);

        // Nothing to do if the name would not change
        if (string.Equals(file.Name, newName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (dryRun)
        {
            return new FileInfo(newPath);
        }

        // If the target path is occupied by a *different* file, make it unique
        if (File.Exists(newPath) &&
            !string.Equals(file.FullName, newPath, StringComparison.OrdinalIgnoreCase))
        {
            newPath = MakeUnique(newPath);
        }

        File.Move(file.FullName, newPath);
        return new FileInfo(newPath);
    }

    // ── Template expansion ────────────────────────────────────────────────────

    private static string Expand(string template, TrackMeta m) =>
        TokenPattern.Replace(template, match =>
        {
            string token = match.Groups[1].Value.ToLowerInvariant();
            return token switch
            {
                "title" => m.Title ?? string.Empty,
                "artist" => m.Artist ?? string.Empty,
                "album" => m.Album ?? string.Empty,
                "album_artist" => m.AlbumArtist ?? m.Artist ?? string.Empty,
                "year" => m.Year?.ToString() ?? string.Empty,
                "track" => m.TrackNumber.HasValue
                    ? m.TrackNumber.Value.ToString("D2")
                    : string.Empty,
                "track_total" => m.TrackTotal?.ToString() ?? string.Empty,
                _ => match.Value // leave unknown tokens verbatim
            };
        });

    // ── Filename sanitisation ─────────────────────────────────────────────────

    private static string Sanitise(string name)
    {
        // 1. Replace each forbidden character or control character with a hyphen.
        var sb = new StringBuilder(name.Length);
        foreach (char ch in name)
        {
            if (ForbiddenChars.Contains(ch) || ch < 0x20)
            {
                sb.Append('-');
            }
            else
            {
                sb.Append(ch);
            }
        }

        string s = sb.ToString();

        // 2. Collapse runs of whitespace and runs of hyphens that result from
        //    multi-character tokens like "AC//DC" → "AC--DC" → "AC-DC".
        s = MultiWhitespace.Replace(s, " ");
        s = MultiHyphen.Replace(s, "-");

        // 3. Strip leading / trailing dots and spaces (Windows rejects these).
        s = LeadingDotsSpaces.Replace(s, string.Empty);
        s = TrailingDotsSpaces.Replace(s, string.Empty);

        // 4. Windows reserved base names: append underscore to avoid OS errors.
        string baseName = Path.GetFileNameWithoutExtension(s);
        if (WindowsReserved.Contains(baseName))
        {
            s += "_";
        }

        // 5. Truncate to 240 chars (leaves room for extension + parent path).
        if (s.Length > 240)
        {
            s = s[..240].TrimEnd();
        }

        return s.Trim();
    }

    private static string MakeUnique(string path)
    {
        string dir = Path.GetDirectoryName(path)!;
        string stem = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        int n = 2;
        string candidate;
        do { candidate = Path.Combine(dir, $"{stem} ({n++}){ext}"); } while (File.Exists(candidate));

        return candidate;
    }
}
