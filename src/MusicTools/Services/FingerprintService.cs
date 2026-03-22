using System.Text.Json;

using MusicTools.Infrastructure;
using MusicTools.Json;
using MusicTools.Models;

namespace MusicTools.Services;

/// Generates an AcousticID chromaprint fingerprint by invoking
/// <c>fpcalc -json</c>
/// .
public sealed class FingerprintService(ProcessRunner runner)
{
    /// Fingerprints the file at
    /// <paramref name="filePath" />
    /// .
    /// Returns null when fpcalc fails, the file is too short, or the output cannot be parsed.
    public async Task<FingerprintResult?> FingerprintAsync(
        string filePath, CancellationToken ct = default)
    {
        try
        {
            ProcessRunner.Result r = await runner.RunAsync("fpcalc", ["-json", filePath], ct);
            if (r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.Stdout))
            {
                return null;
            }

            FpcalcOutput? output = JsonSerializer.Deserialize(
                r.Stdout, AppJsonContext.Default.FpcalcOutput);

            if (output?.Fingerprint is null || output.Duration < 10)
            {
                return null;
            }

            return new FingerprintResult(output.Fingerprint, output.Duration);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    public readonly record struct FingerprintResult(string Fingerprint, double DurationSeconds);
}
