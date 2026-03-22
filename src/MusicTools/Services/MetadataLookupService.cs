using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using MusicTools.Json;
using MusicTools.Models;

namespace MusicTools.Services;

/// <summary>
///     Resolves <see cref="TrackMeta" /> for an audio file via three free APIs:
///     1. AcousticID  — fingerprint → MusicBrainz recording ID + score
///     2. MusicBrainz — recording details (title, artist, album, year, track #)
///     3. Cover Art Archive — front cover JPEG
///     Rate-limiting
///     ─────────────
///     All three APIs share a single <see cref="SemaphoreSlim" /> (_gate) so that
///     only one HTTP request is in-flight at a time.  Between every request we
///     wait at least <see cref="MinMsBetweenRequests" /> milliseconds, keeping us
///     comfortably within MusicBrainz's strict 1 req/s policy and well under
///     AcousticID's 3 req/s limit.
///     Semaphore safety
///     ────────────────
///     <c>WaitAsync(ct)</c> can throw <see cref="OperationCanceledException" />
///     before the semaphore is acquired.  Every call-site therefore uses an
///     <c>acquired</c> flag so the <c>finally</c> block only calls
///     <c>Release()</c> when the wait actually succeeded, preventing the
///     count from being inflated above 1 on cancellation.
/// </summary>
public sealed class MetadataLookupService : IDisposable
{
    private const string AcousticIdBase = "https://api.acoustid.org/v2";
    private const string CoverArtBase = "https://coverartarchive.org";
    private const double MinConfidence = 0.85;
    private const int MinMsBetweenRequests = 1_100; // safely under MB's 1 req/s
    private readonly string _acoustidKey;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private readonly HttpClient _http;
    private DateTime _lastRequest = DateTime.MinValue;

    public MetadataLookupService(string acoustidKey)
    {
        _acoustidKey = acoustidKey;

        _http = new HttpClient(new HttpClientHandler
        {
            AutomaticDecompression =
                DecompressionMethods.GZip | DecompressionMethods.Deflate,
            AllowAutoRedirect = true // Cover Art Archive 307s to S3/archive.org
        });
        // Identify ourselves per MusicBrainz user-agent policy.
        // No global Accept header — cover art returns image/jpeg, not JSON.
        _http.DefaultRequestHeaders.UserAgent.Add(
            new ProductInfoHeaderValue("music-tools", "1.0"));
        _http.Timeout = TimeSpan.FromSeconds(30);
    }

    public void Dispose()
    {
        _http.Dispose();
        _gate.Dispose();
    }

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>
    ///     Full pipeline: fingerprint result → AcousticID → best release → cover.
    ///     Returns null when no confident match is found.
    /// </summary>
    public async Task<TrackMeta?> LookupAsync(
        FingerprintService.FingerprintResult fp,
        CancellationToken ct)
    {
        AcousticRecording? recording = await QueryAcousticIdAsync(fp, ct);
        if (recording is null)
        {
            return null;
        }

        string? title = recording.Title;
        string? artist = recording.Artists?.FirstOrDefault()?.Name;
        string? mbRecId = recording.Id;

        // Pick best release: Album > EP > Single > other; within type prefer oldest.
        AcousticRelease? release = recording.Releases?
            .OrderBy(r => r.ReleaseGroup?.Type switch
            {
                "Album" => 0,
                "EP" => 1,
                "Single" => 2,
                _ => 3
            })
            .ThenBy(r => r.Date?.Year ?? 9999)
            .FirstOrDefault();

        string? mbRelId = release?.Id;
        string? album = release?.Title;
        uint? year = null;
        uint? trackNum = null;
        uint? trackTot = null;

        if (release?.Date?.Year is int rawYear and > 0)
        {
            year = (uint)rawYear;
        }

        if (release?.Mediums is [var medium, ..])
        {
            trackTot = (uint)medium.TrackCount;
            if (medium.Tracks is [var track, ..])
            {
                trackNum = (uint)track.Position;
            }
        }

        byte[]? cover = mbRelId is not null
            ? await FetchCoverAsync(mbRelId, ct)
            : null;

        return new TrackMeta
        {
            Title = title,
            Artist = artist,
            Album = album,
            AlbumArtist = artist,
            Year = year,
            TrackNumber = trackNum,
            TrackTotal = trackTot,
            MbRecordingId = mbRecId,
            MbReleaseId = mbRelId,
            CoverJpeg = cover
        };
    }

    // ── AcousticID ────────────────────────────────────────────────────────────

    private async Task<AcousticRecording?> QueryAcousticIdAsync(
        FingerprintService.FingerprintResult fp,
        CancellationToken ct)
    {
        string url =
            $"{AcousticIdBase}/lookup"
            + $"?client={Uri.EscapeDataString(_acoustidKey)}"
            + $"&meta=recordings+releases+releasegroups+tracks"
            + $"&fingerprint={Uri.EscapeDataString(fp.Fingerprint)}"
            + $"&duration={Math.Round(fp.DurationSeconds)}";

        string? json = await ThrottledGetStringAsync(url, ct);
        if (json is null)
        {
            return null;
        }

        AcousticIdResponse? response = JsonSerializer.Deserialize(
            json, AppJsonContext.Default.AcousticIdResponse);

        if (response?.Status != "ok" || response.Results is null)
        {
            return null;
        }

        return response.Results
            .Where(r => r.Score >= MinConfidence)
            .OrderByDescending(r => r.Score)
            .FirstOrDefault()
            ?.Recordings?.FirstOrDefault();
    }

    // ── Cover Art Archive ─────────────────────────────────────────────────────

    private async Task<byte[]?> FetchCoverAsync(string mbReleaseId, CancellationToken ct)
    {
        string url = $"{CoverArtBase}/release/{mbReleaseId}/front-500";

        // Fix: track whether the semaphore was actually acquired so we don't
        // release it on OperationCanceledException thrown by WaitAsync itself.
        bool acquired = false;
        try
        {
            await _gate.WaitAsync(ct);
            acquired = true;

            await WaitForRateLimitAsync();

            // Explicit HttpRequestMessage with no Accept: application/json so
            // the image server receives a clean request.
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            HttpResponseMessage resp = await _http.SendAsync(req, ct);

            if (!resp.IsSuccessStatusCode)
            {
                return null;
            }

            return await resp.Content.ReadAsByteArrayAsync(ct);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; } // cover art is optional; swallow all other failures
        finally
        {
            if (acquired)
            {
                _gate.Release();
            }
        }
    }

    // ── HTTP + throttling helpers ─────────────────────────────────────────────

    /// Acquires
    /// <see cref="_gate" />
    /// , enforces the inter-request delay, sends the
    /// GET, and returns the response body as a string.  Releases the gate when done.
    private async Task<string?> ThrottledGetStringAsync(string url, CancellationToken ct)
    {
        bool acquired = false;
        try
        {
            await _gate.WaitAsync(ct);
            acquired = true;

            await WaitForRateLimitAsync();

            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

            HttpResponseMessage resp = await _http.SendAsync(req, ct);
            resp.EnsureSuccessStatusCode();
            return await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
        finally
        {
            if (acquired)
            {
                _gate.Release();
            }
        }
    }

    /// Waits until at least
    /// <see cref="MinMsBetweenRequests" />
    /// ms have passed
    /// since the previous request, then records the new request timestamp.
    /// Caller MUST hold
    /// <see cref="_gate" />
    /// before calling.
    private async Task WaitForRateLimitAsync()
    {
        double elapsed = (DateTime.UtcNow - _lastRequest).TotalMilliseconds;
        double wait = MinMsBetweenRequests - elapsed;
        if (wait > 0)
        {
            await Task.Delay((int)wait);
        }

        _lastRequest = DateTime.UtcNow;
    }
}
