using MusicTools.Models;

using TagLib;
using TagLib.Id3v2;
using TagLib.Ogg;

using File = TagLib.File;
using Tag = TagLib.Tag;

namespace MusicTools.Services;

/// <summary>
///     Reads existing tags from an audio file using TagLibSharp (pure managed,
///     zero external dependencies).
///     Replaces the previous ffprobe-based implementation entirely.
///     Supported formats: MP3 (ID3v2/v1/APE), FLAC, Ogg/Opus, DSF.
///     Cover art is not read here — it is not needed for renaming.
/// </summary>
public sealed class TagReaderService
{
    /// <summary>
    ///     Reads tags from <paramref name="filePath" /> and returns a
    ///     <see cref="TrackMeta" />. Returns null on any error (unrecognised
    ///     format, corrupt file, IO error).
    /// </summary>
    public Task<TrackMeta?> ReadAsync(string filePath, CancellationToken ct = default)
    {
        // TagLib is synchronous; wrap in Task.Run so we don't block the caller
        // on large files with slow storage.
        return Task.Run<TrackMeta?>(() =>
        {
            try
            {
                using var tf = File.Create(filePath);
                Tag? tag = tf.Tag;

                uint? trackNum = tag.Track > 0 ? tag.Track : null;
                uint? trackTotal = tag.TrackCount > 0 ? tag.TrackCount : null;
                uint? year = tag.Year > 0 ? tag.Year : null;

                // Prefer JoinedPerformers for artist (comma-joined list of Performers)
                string? artist = string.IsNullOrWhiteSpace(tag.JoinedPerformers)
                    ? null
                    : tag.JoinedPerformers;
                string? albumArtist = string.IsNullOrWhiteSpace(tag.JoinedAlbumArtists)
                    ? artist
                    : tag.JoinedAlbumArtists;

                // Pull MusicBrainz IDs if present (ID3v2 TXXX or Vorbis comment)
                string? mbTrackId = GetCustomTag(tf, "MUSICBRAINZ_TRACKID")
                                    ?? GetCustomTag(tf, "MusicBrainz Track Id");
                string? mbRelId = GetCustomTag(tf, "MUSICBRAINZ_ALBUMID")
                                  ?? GetCustomTag(tf, "MusicBrainz Album Id");

                return new TrackMeta
                {
                    Title = NullIfEmpty(tag.Title),
                    Artist = artist,
                    Album = NullIfEmpty(tag.Album),
                    AlbumArtist = albumArtist,
                    Year = year,
                    TrackNumber = trackNum,
                    TrackTotal = trackTotal,
                    MbRecordingId = mbTrackId,
                    MbReleaseId = mbRelId,
                    CoverJpeg = null // not needed for renaming
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception)
            { return null; }
        }, ct);
    }

    // ── TagLibSharp helpers ───────────────────────────────────────────────────

    /// Reads a custom (user-defined) text tag by name from either
    /// ID3v2 TXXX frames or Vorbis/XiphComment fields.
    private static string? GetCustomTag(File tf, string key)
    {
        // ID3v2 — TXXX frames
        if (tf.TagTypes.HasFlag(TagTypes.Id3v2))
        {
            var id3 = (TagLib.Id3v2.Tag)tf.GetTag(TagTypes.Id3v2, false);
            if (id3 is not null)
            {
                var frame = UserTextInformationFrame.Get(id3, key, false);
                if (frame?.Text is { Length: > 0 })
                {
                    return frame.Text[0];
                }
            }
        }

        // Vorbis comment (FLAC, Opus, OGG)
        if (tf.TagTypes.HasFlag(TagTypes.Xiph))
        {
            var xiph = (XiphComment)tf.GetTag(TagTypes.Xiph, false);
            if (xiph is not null)
            {
                string[]? vals = xiph.GetField(key);
                if (vals is { Length: > 0 })
                {
                    return vals[0];
                }
            }
        }

        return null;
    }

    private static string? NullIfEmpty(string? s) =>
        string.IsNullOrWhiteSpace(s) ? null : s;
}
