using System.Text.Json.Serialization;

namespace MusicTools.Models;

// ─── AcousticID /v2/lookup response ──────────────────────────────────────────
// https://acoustid.org/webservice#lookup

public sealed record AcousticIdResponse(
    [property: JsonPropertyName("status")] string? Status,
    [property: JsonPropertyName("results")]
    List<AcousticResult>? Results);

public sealed record AcousticResult(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("score")] double Score,
    [property: JsonPropertyName("recordings")]
    List<AcousticRecording>? Recordings);

public sealed record AcousticRecording(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("artists")]
    List<AcousticArtist>? Artists,
    [property: JsonPropertyName("releases")]
    List<AcousticRelease>? Releases);

public sealed record AcousticArtist(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("name")] string? Name);

public sealed record AcousticRelease(
    [property: JsonPropertyName("id")] string? Id,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("date")] AcousticDate? Date,
    [property: JsonPropertyName("mediums")]
    List<AcousticMedium>? Mediums,
    [property: JsonPropertyName("releasegroup")]
    AcousticReleaseGroup? ReleaseGroup);

public sealed record AcousticDate(
    [property: JsonPropertyName("year")] int? Year,
    [property: JsonPropertyName("month")] int? Month,
    [property: JsonPropertyName("day")] int? Day);

public sealed record AcousticMedium(
    [property: JsonPropertyName("position")]
    int Position,
    [property: JsonPropertyName("track_count")]
    int TrackCount,
    [property: JsonPropertyName("tracks")] List<AcousticTrack>? Tracks);

public sealed record AcousticTrack(
    [property: JsonPropertyName("position")]
    int Position);

public sealed record AcousticReleaseGroup(
    [property: JsonPropertyName("type")] string? Type);
