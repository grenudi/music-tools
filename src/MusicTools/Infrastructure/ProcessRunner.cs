using System.Diagnostics;

namespace MusicTools.Infrastructure;

/// Thin, testable wrapper around Process.Start that captures stdout/stderr.
public sealed class ProcessRunner
{
    /// <summary>
    ///     Runs <paramref name="executable" /> with the given arguments, capturing
    ///     both stdout and stderr.  Stdout and stderr are read concurrently to
    ///     prevent pipe-buffer deadlocks regardless of output size.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Thrown when the executable cannot be found or started.
    /// </exception>
    public async Task<Result> RunAsync(
        string executable,
        IEnumerable<string> arguments,
        CancellationToken ct = default)
    {
        var psi = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false
        };

        foreach (string arg in arguments)
        {
            psi.ArgumentList.Add(arg);
        }

        Process proc;
        try
        {
            proc = Process.Start(psi)
                   ?? throw new InvalidOperationException("Process.Start returned null.");
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException(
                $"Cannot start '{executable}': {ex.Message}. " +
                "Is it installed and in PATH?", ex);
        }

        using (proc)
        {
            // Read streams and wait for exit concurrently — prevents deadlocks.
            Task<string> stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            Task<string> stderrTask = proc.StandardError.ReadToEndAsync(ct);

            try
            {
                await Task.WhenAll(proc.WaitForExitAsync(ct), stdoutTask, stderrTask);
            }
            catch (OperationCanceledException)
            {
                // Kill the entire process tree so no zombie ffmpeg jobs linger.
                try { proc.Kill(true); }
                catch
                {
                    /* best-effort */
                }

                throw;
            }

            return new Result(proc.ExitCode, await stdoutTask, await stderrTask);
        }
    }

    public readonly record struct Result(int ExitCode, string Stdout, string Stderr);
}
