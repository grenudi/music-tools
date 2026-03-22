namespace MusicTools.Commands;

/// Parsed, validated CLI options — the proved-valid form returned by CliParser (§6.2).
/// Every instance is constructed only by CliParser at the system boundary;
/// the interior trusts all fields without re-validating.
public sealed record ConvertOptions(
    DirectoryInfo Input,
    RunMode Mode,
    bool PopulateMetadata,
    bool TagOpus,
    string? AcoustidKey,
    bool DryRun,
    int Parallel,
    bool KeepOriginals,
    string? RenameTemplate
);
