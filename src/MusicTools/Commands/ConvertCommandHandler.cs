using System.Collections.Concurrent;

using MusicTools.Infrastructure;
using MusicTools.Models;
using MusicTools.Services;

namespace MusicTools.Commands;

/// Orchestrates the three optional pipeline phases.
/// Phase selection is driven by
/// <see cref="RunMode" />
/// (§6.1 — no bool flags here).
public sealed class ConvertCommandHandler(
    AudioConverter converter,
    FingerprintService fingerprinter,
    TagReaderService tagReader,
    DependencyChecker depChecker,
    ConsoleOutput @out)
{
    public async Task<int> ExecuteAsync(ConvertOptions opts, CancellationToken ct)
    {
        PrintBanner(opts);

        return opts.Mode switch
        {
            RunMode.Convert => await RunConvertPipelineAsync(opts, ct),
            RunMode.TagOnly => await RunTagAndRenameAsync(opts, ct),
            RunMode.RenameFromTags => await RunRenameOnlyAsync(opts, ct),
            _ => 1
        };
    }

    // ── Convert mode: phase 1 [+ optional phase 2 + 3] ───────────────────────

    private async Task<int> RunConvertPipelineAsync(ConvertOptions opts, CancellationToken ct)
    {
        if (!await depChecker.CheckForConversionAsync(ct))
        {
            return 1;
        }

        List<FileInfo> sources = GatherSources(opts.Input);
        @out.Info($"  FLAC/DSD files : {sources.Count}");
        @out.Blank();

        (int converted, ConcurrentBag<string> failed) = await ConvertAllAsync(sources, opts, ct);

        @out.Blank();
        @out.Info($"Conversion done.  ✓ {converted}  ✗ {failed.Count}");

        if (!failed.IsEmpty)
        {
            @out.Blank();
            @out.Error("Failed:");
            foreach (string f in failed)
            {
                @out.Error($"  {f}");
            }
        }

        int exitCode = !failed.IsEmpty ? 1 : 0;

        if (opts is { PopulateMetadata: true, DryRun: false })
        {
            exitCode |= await TagFilesAsync(opts, ct);
        }

        if (opts.RenameTemplate is not null)
        {
            await RenameFilesAsync(opts, ct);
        }

        return exitCode;
    }

    // ── Tag-only mode: skip conversion ────────────────────────────────────────

    private async Task<int> RunTagAndRenameAsync(ConvertOptions opts, CancellationToken ct)
    {
        int exitCode = 0;

        if (opts is { PopulateMetadata: true, DryRun: false })
        {
            exitCode = await TagFilesAsync(opts, ct);
        }

        if (opts.RenameTemplate is not null)
        {
            await RenameFilesAsync(opts, ct);
        }

        return exitCode;
    }

    // ── Rename-only mode: no conversion, no network calls ────────────────────

    private async Task<int> RunRenameOnlyAsync(ConvertOptions opts, CancellationToken ct)
    {
        await RenameFilesAsync(opts, ct);
        return 0;
    }

    // ── Phase 1: parallel conversion ─────────────────────────────────────────

    private async Task<(int Converted, ConcurrentBag<string> Failed)> ConvertAllAsync(
#pragma warning disable CA1859
        IReadOnlyList<FileInfo> sources, ConvertOptions opts, CancellationToken ct)
#pragma warning restore CA1859
    {
        int converted = 0;
        var failed = new ConcurrentBag<string>();
        var sem = new SemaphoreSlim(opts.Parallel);
        int total = sources.Count;

        await Task.WhenAll(sources.Select(async src =>
        {
            await sem.WaitAsync(ct);
            try
            {
                var dest = new FileInfo(Path.ChangeExtension(src.FullName, ".mp3"));
                string rel = Path.GetRelativePath(opts.Input.FullName, src.FullName);

                if (opts.DryRun)
                {
                    @out.Info($"  [dry] {rel}  →  {dest.Name}");
                    Interlocked.Increment(ref converted);
                    return;
                }

                if (await converter.ConvertAsync(src, dest, null, opts.KeepOriginals, ct))
                {
                    @out.Success($"  ✓ [{Interlocked.Increment(ref converted)}/{total}] {rel}");
                }
                else
                {
                    failed.Add(src.FullName);
                    @out.Error($"  ✗ FAILED  {rel}");
                }
            }
            finally { sem.Release(); }
        }));

        return (converted, failed);
    }

    // ── Phase 2: metadata lookup + tag writing ────────────────────────────────

    private async Task<int> TagFilesAsync(ConvertOptions opts, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(opts.AcoustidKey))
        {
            @out.Warning("--populate-metadata requires an AcousticID key.");
            @out.Warning("Pass --acoustid-key KEY or set ACOUSTID_API_KEY.");
            return 1;
        }

        if (!await depChecker.CheckForFingerprintAsync(ct))
        {
            return 1;
        }

        @out.Blank();
        @out.Header("🏷️  Populating metadata…");

        List<FileInfo> files = GatherFilesToTag(opts);
        @out.Info($"  Files to tag   : {files.Count}");
        @out.Blank();

        int tagged = 0;
        using var lookup = new MetadataLookupService(opts.AcoustidKey);

        foreach (FileInfo file in files)
        {
            ct.ThrowIfCancellationRequested();
            string rel = Path.GetRelativePath(opts.Input.FullName, file.FullName);
            try
            {
                FingerprintService.FingerprintResult? fp = await fingerprinter.FingerprintAsync(file.FullName, ct);
                if (fp is null)
                {
                    @out.Warning($"  ? no fingerprint  {rel}");
                    continue;
                }

                TrackMeta? meta = await lookup.LookupAsync(fp.Value, ct);
                if (meta is null)
                {
                    @out.Warning($"  ? no match        {rel}");
                    continue;
                }

                if (await converter.InjectTagsAsync(file, meta, ct))
                {
                    tagged++;
                    @out.Success($"  ✓ [{tagged}] {rel}  [{meta.Artist} – {meta.Title}]");
                }
                else
                {
                    @out.Warning($"  ! tag-write failed  {rel}");
                }
            }
            catch (OperationCanceledException) { throw; }
#pragma warning disable CA1031
            catch (Exception ex) { @out.Warning($"  ! error  {rel}: {ex.Message}"); }
#pragma warning restore CA1031
        }

        @out.Blank();
        @out.Info($"Metadata done.   ✓ {tagged}/{files.Count}");
        return 0;
    }

    // ── Phase 3: rename ───────────────────────────────────────────────────────

    private async Task RenameFilesAsync(ConvertOptions opts, CancellationToken ct)
    {
        @out.Blank();
        @out.Header("✏️  Renaming files…");

        List<FileInfo> files = GatherFilesToRename(opts);
        @out.Info($"  Files to rename: {files.Count}");
        @out.Blank();

        int renamed = 0;
        string tmpl = opts.RenameTemplate!;

        foreach (FileInfo file in files)
        {
            ct.ThrowIfCancellationRequested();
            string rel = Path.GetRelativePath(opts.Input.FullName, file.FullName);
            try
            {
                TrackMeta? meta = await tagReader.ReadAsync(file.FullName, ct);
                if (meta is null)
                {
                    @out.Warning($"  ? no tags  {rel}");
                    continue;
                }

                FileInfo? newFile = FileRenamer.Rename(file, meta, tmpl, opts.DryRun);
                if (newFile is null)
                {
                    @out.Info($"  – unchanged  {Path.GetFileName(rel)}");
                    continue;
                }

                renamed++;
                if (opts.DryRun)
                {
                    @out.Info($"  [dry] {Path.GetFileName(rel)}  →  {newFile.Name}");
                }
                else
                {
                    @out.Success($"  ✓ [{renamed}] {Path.GetFileName(rel)}  →  {newFile.Name}");
                }
            }
            catch (OperationCanceledException) { throw; }
#pragma warning disable CA1031
            catch (Exception ex) { @out.Warning($"  ! rename error  {rel}: {ex.Message}"); }
#pragma warning restore CA1031
        }

        @out.Blank();
        @out.Info($"Rename done.     ✓ {renamed}/{files.Count}");
    }

    // ── File gathering ────────────────────────────────────────────────────────

    private static List<FileInfo> GatherSources(DirectoryInfo root) =>
        root.EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => AudioConverter.SourceExtensions.Contains(f.Extension))
            .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static List<FileInfo> GatherFilesToTag(ConvertOptions opts)
    {
        var files = opts.Input
            .EnumerateFiles("*.mp3", SearchOption.AllDirectories)
            .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (opts.TagOpus)
        {
            files.AddRange(opts.Input.EnumerateFiles("*.opus", SearchOption.AllDirectories)
                .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase));
        }

        return files;
    }

    private static List<FileInfo> GatherFilesToRename(ConvertOptions opts)
    {
        var fileExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".mp3" };
        if (opts.TagOpus || opts.Mode is RunMode.RenameFromTags)
        {
            fileExtensions.Add(".opus");
        }

        return opts.Input
            .EnumerateFiles("*", SearchOption.AllDirectories)
            .Where(f => fileExtensions.Contains(f.Extension))
            .OrderBy(f => f.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // ── Banner ────────────────────────────────────────────────────────────────

    private void PrintBanner(ConvertOptions opts)
    {
        @out.Header("🎵 music-tools");
        @out.Info($"  Input     : {opts.Input.FullName}");
        @out.Info($"  Mode      : {opts.Mode switch {
            RunMode.Convert => $"convert → MP3 V0 (parallel: {opts.Parallel})",
            RunMode.TagOnly => "skip conversion",
            RunMode.RenameFromTags => "rename from existing tags (offline)",
            _ => opts.Mode.ToString()
        }}");
        if (opts.PopulateMetadata)
        {
            @out.Info($"  Metadata  : AcousticID + MusicBrainz{(opts.TagOpus ? " (+ .opus)" : "")}");
        }

        if (opts.RenameTemplate is not null)
        {
            @out.Info($"  Rename    : {opts.RenameTemplate}");
        }

        @out.Info($"  Dry run   : {(opts.DryRun ? "yes" : "no")}");
        @out.Blank();
    }
}
