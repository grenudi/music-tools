namespace MusicTools.Commands;

/// <summary>
///     Which pipeline phases to execute.
///     Three cases, each carrying exactly what it needs (§6.1).
///     The previous <c>bool SkipConversion + bool RenameOnly</c> pair allowed the
///     illegal state <c>RenameOnly=true, SkipConversion=false</c>; this type makes
///     that combination unrepresentable.
/// </summary>
public abstract record RunMode
{
    private RunMode() { } // closed hierarchy — only the three cases below exist

    /// Convert FLAC/DSD → MP3, then optionally tag and/or rename.
    public sealed record Convert : RunMode;

    /// Skip conversion; optionally tag and/or rename existing audio files.
    public sealed record TagOnly : RunMode;

    /// Skip conversion and network tagging; rename files using their existing embedded tags.
    public sealed record RenameFromTags : RunMode;
}
