using Microsoft.Extensions.DependencyInjection;

using MusicTools.Commands;
using MusicTools.Services;

namespace MusicTools.Infrastructure;

/// <summary>
///     Extension method that registers all application services into the DI
///     container.  This is the single authoritative place for service lifetimes;
///     nothing else should call <c>new SomeService(...)</c> directly.
///     Lifetime choices
///     ────────────────
///     Everything is Singleton because this is a short-lived CLI process: one
///     parse → one execution → exit.  There is no benefit to Scoped or Transient
///     lifetimes here, and Singleton avoids repeated allocation.
///     What is NOT registered
///     ──────────────────────
///     • <see cref="FileRenamer" />   — pure-static utility class; callers reference
///     it directly without going through the container.
///     • <see cref="MetadataLookupService" /> — created per-run inside
///     <see cref="ConvertCommandHandler" /> because its constructor requires the
///     AcousticID API key, which is a runtime value unknown at startup.
/// </summary>
internal static class ServiceRegistration
{
    public static IServiceCollection AddMusicTools(this IServiceCollection services)
    {
        // Infrastructure
        services.AddSingleton<ConsoleOutput>();
        services.AddSingleton<ProcessRunner>();

        // Services
        services.AddSingleton<DependencyChecker>();
        services.AddSingleton<AudioConverter>();
        services.AddSingleton<FingerprintService>();
        services.AddSingleton<TagReaderService>();

        // Command handler (top-level entry point)
        services.AddSingleton<ConvertCommandHandler>();

        return services;
    }
}
