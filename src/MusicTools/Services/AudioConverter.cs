using MusicTools.Infrastructure;
using MusicTools.Models;

using TagLib;
using TagLib.Id3v2;
using TagLib.Ogg;

using File = TagLib.File;
using Tag = TagLib.Id3v2.Tag;

namespace MusicTools.Services;

/// <summary>
///     Two distinct operations:
///     ConvertAsync    — Transcodes FLAC/DSD to MP3 V0 using ffmpeg.
///     ffmpeg is the only external dependency; it is required
///     for audio conversion.  There is no pure-.NET alternative
///     that handles DSD and produces transparent-quality MP3.
///     InjectTagsAsync — Writes tags to an existing MP3 or Opus file using
///     TagLibSharp (pure managed, zero external deps).
///     The audio stream is never re-encoded.
///     Replaces the previous ffmpeg stream-copy approach,
///     removing the ffmpeg dependency from metadata-only paths.
/// </summary>
public sealed class AudioConverter(
    ProcessRunner runner,
    ConsoleOutput @out)
{
    /// Extensions that ConvertAsync handles.
    public static readonly IReadOnlySet<string> SourceExtensions =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".flac", ".dsf", ".dff" };

    // ── Conversion (requires ffmpeg) ──────────────────────────────────────────

    /// <summary>
    ///     Transcodes <paramref name="source" /> (FLAC/DSD) to MP3 V0 at
    ///     <paramref name="destination" />.  Cover art from <paramref name="meta" />
    ///     is embedded by ffmpeg in the same pass if present.
    ///     Text tags are NOT embedded here — <see cref="InjectTagsAsync" /> handles
    ///     that separately so the two concerns stay independent.
    /// </summary>
    public async Task<bool> ConvertAsync(
        FileInfo source,
        FileInfo destination,
        TrackMeta? meta,
        bool keepOriginal,
        CancellationToken ct)
    {
        string? tmpCover = null;
        try
        {
            List<string> args = BuildConvertArgs(source, destination, meta, out tmpCover);
            return await RunFfmpegAsync(source, destination, args, keepOriginal, ct);
        }
        finally
        {
            SafeDelete(tmpCover);
        }
    }

    // ── Tag injection (TagLibSharp — no external deps) ────────────────────────

    /// <summary>
    ///     Writes <paramref name="meta" /> tags into <paramref name="file" /> in-place
    ///     using TagLibSharp.  The audio stream is never decoded or re-encoded.
    ///     Supports MP3 (ID3v2.3 + ID3v1 + APE) and Ogg/Opus (Vorbis comments).
    ///     Cover art (JPEG) is embedded for MP3; skipped for Opus because the
    ///     Ogg/Opus muxer spec does not standardise embedded cover art.
    /// </summary>
    public Task<bool> InjectTagsAsync(
        FileInfo file,
        TrackMeta meta,
        CancellationToken ct)
    {
        return Task.Run(() =>
        {
            try
            {
                using var tf = File.Create(file.FullName);

                if (!string.IsNullOrWhiteSpace(meta.Title))
                {
                    tf.Tag.Title = meta.Title;
                }

                if (!string.IsNullOrWhiteSpace(meta.Artist))
                {
                    tf.Tag.Performers = [meta.Artist];
                }

                if (!string.IsNullOrWhiteSpace(meta.AlbumArtist))
                {
                    tf.Tag.AlbumArtists = [meta.AlbumArtist];
                }

                if (!string.IsNullOrWhiteSpace(meta.Album))
                {
                    tf.Tag.Album = meta.Album;
                }

                if (meta.Year is uint y)
                {
                    tf.Tag.Year = y;
                }

                if (meta.TrackNumber is uint tn)
                {
                    tf.Tag.Track = tn;
                }

                if (meta.TrackTotal is uint tt)
                {
                    tf.Tag.TrackCount = tt;
                }

                // MusicBrainz IDs stored as custom tags (TXXX for ID3v2,
                // plain fields for Vorbis comments)
                SetCustomTag(tf, "MUSICBRAINZ_TRACKID", meta.MbRecordingId);
                SetCustomTag(tf, "MUSICBRAINZ_ALBUMID", meta.MbReleaseId);

                // Cover art — MP3 only (Opus has no standard for embedded art)
                bool isOpus = file.Extension.Equals(".opus",
                    StringComparison.OrdinalIgnoreCase);
                if (meta.CoverJpeg is { Length: > 0 } cover && !isOpus)
                {
                    tf.Tag.Pictures =
                    [
                        new Picture(new ByteVector(cover))
                        {
                            Type = PictureType.FrontCover, MimeType = "image/jpeg", Description = "Front Cover"
                        }
                    ];
                }

                tf.Save();
                return true;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                @out.Warning($"    tag-write error: {ex.Message}");
                return false;
            }
        }, ct);
    }

    // ── ffmpeg argument builder ────────────────────────────────────────────────

    /// Builds arguments for a full FLAC/DSD → MP3 V0 transcode.
    /// Text tags are intentionally NOT embedded here (handled by InjectTagsAsync).
    /// Only cover art is embedded via ffmpeg because TagLibSharp cannot add
    /// an image to a file that does not yet have an ID3 container.
    private static List<string> BuildConvertArgs(
        FileInfo source,
        FileInfo destination,
        TrackMeta? meta,
        out string? tmpCoverPath)
    {
        tmpCoverPath = null;

        var args = new List<string>
        {
            "-hide_banner",
            "-loglevel",
            "error",
            "-i",
            source.FullName
        };

        bool hasCover = meta?.CoverJpeg is { Length: > 0 };
        int coverIdx = -1;

        if (hasCover)
        {
            tmpCoverPath = TempFile("cover", ".jpg");
            System.IO.File.WriteAllBytes(tmpCoverPath, meta!.CoverJpeg!);
            args.AddRange(["-i", tmpCoverPath]);
            coverIdx = 1;
        }

        args.AddRange([
            "-codec:a", "libmp3lame",
            "-q:a", "0", // VBR V0 ≈ 245 kbps, transparent
            "-id3v2_version", "3",
            "-write_id3v1", "1"
        ]);

        if (hasCover)
        {
            args.AddRange([
                "-map", "0:a",
                "-map", $"{coverIdx}:v",
                "-codec:v", "copy",
                "-metadata:s:v", "title=Album cover",
                "-metadata:s:v", "comment=Cover (front)"
            ]);
        }

        // No -map_metadata or ffmetadata file — text tags written by TagLibSharp
        args.AddRange(["-y", destination.FullName]);
        return args;
    }

    // ── TagLibSharp helpers ───────────────────────────────────────────────────

    private static void SetCustomTag(File tf, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        if (tf.TagTypes.HasFlag(TagTypes.Id3v2))
        {
            var id3 = (Tag)tf.GetTag(TagTypes.Id3v2, true);
            var frame = UserTextInformationFrame.Get(id3, key, true);
            frame.Text = [value];
        }

        if (tf.TagTypes.HasFlag(TagTypes.Xiph))
        {
            var xiph = (XiphComment)tf.GetTag(TagTypes.Xiph, true);
            xiph.SetField(key, value);
        }
    }

    // ── ffmpeg execution + validation ─────────────────────────────────────────

    private async Task<bool> RunFfmpegAsync(
        FileInfo source,
        FileInfo destination,
        List<string> args,
        bool keepOriginal,
        CancellationToken ct)
    {
        try
        {
            ProcessRunner.Result result = await runner.RunAsync("ffmpeg", args, ct);

            if (result.ExitCode != 0 || !IsValidOutput(destination))
            {
                string err = result.Stderr.Trim();
                if (!string.IsNullOrEmpty(err))
                {
                    @out.Warning($"    ffmpeg: {Truncate(err, 300)}");
                }

                SafeDelete(destination.FullName);
                return false;
            }

            if (!keepOriginal)
            {
                SafeDelete(source.FullName);
            }

            return true;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            @out.Warning($"    converter error: {ex.Message}");
            SafeDelete(destination.FullName);
            return false;
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static bool IsValidOutput(FileInfo fi)
    {
        fi.Refresh();
        return fi is { Exists: true, Length: >= 8 * 1024 };
    }

    private static string TempFile(string tag, string ext) =>
        Path.Combine(Path.GetTempPath(), $"music-tools-{tag}-{Guid.NewGuid():N}{ext}");

    private static void SafeDelete(string? path)
    {
        if (path is null)
        {
            return;
        }

        try
        {
            if (System.IO.File.Exists(path))
            {
                System.IO.File.Delete(path);
            }
        }
        catch
        {
            /* best-effort */
        }
    }

    private static string Truncate(string s, int max) =>
        s.Length <= max ? s : s[..max] + "…";
}
