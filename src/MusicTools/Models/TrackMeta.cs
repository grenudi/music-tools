namespace MusicTools.Models;

/// Immutable record representing resolved metadata for a single track.
public sealed record TrackMeta
{
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }
    public string? AlbumArtist { get; init; }
    public uint? Year { get; init; }
    public uint? TrackNumber { get; init; }
    public uint? TrackTotal { get; init; }
    public string? MbRecordingId { get; init; } // MusicBrainz recording MBID
    public string? MbReleaseId { get; init; } // MusicBrainz release MBID
    public byte[]? CoverJpeg { get; init; } // Front cover, JPEG bytes
}
