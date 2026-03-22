using System.Text.Json.Serialization;

using MusicTools.Models;

namespace MusicTools.Json;

/// Source-generated JSON context — no reflection at runtime, fully AOT-safe.
/// FfprobeOutput was removed when tag I/O moved to TagLibSharp.
[JsonSerializable(typeof(AcousticIdResponse))]
[JsonSerializable(typeof(FpcalcOutput))]
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
internal sealed partial class AppJsonContext : JsonSerializerContext
{
}
