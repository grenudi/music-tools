using System.Text.Json.Serialization;

namespace MusicTools.Models;

/// JSON output from `fpcalc -json
/// <file>`.
public sealed record FpcalcOutput(
    [property: JsonPropertyName("fingerprint")]
    string? Fingerprint,
    [property: JsonPropertyName("duration")]
    double Duration);
