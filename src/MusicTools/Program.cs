using Microsoft.Extensions.DependencyInjection;

using MusicTools.Commands;
using MusicTools.Infrastructure;

using var cts = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cts.Cancel();
    Console.Error.WriteLine("\n⚠  Cancellation requested…");
};
AppDomain.CurrentDomain.ProcessExit += (_, _) => cts.Cancel();

// Parse at the boundary — interior receives a typed, proven-valid value (§6.2)
switch (CliParser.Parse(args))
{
    case CliParseResult.Help:
        CliParser.PrintHelp();
        return 0;

    case CliParseResult.Invalid(var msg):
        Console.Error.WriteLine($"Invalid: {msg}");
        Console.Error.WriteLine("Run --help for usage.");
        return 2;

    case CliParseResult.Ok(var opts):
        ServiceProvider services =
            new ServiceCollection()
                .AddMusicTools()
                .BuildServiceProvider();


        ConvertCommandHandler handler = services.GetRequiredService<ConvertCommandHandler>();
        try
        {
            return await handler.ExecuteAsync(opts, cts.Token);
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Cancelled.");
            return 130;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Fatal: {ex.Message}");
            return 1;
        }

    default:
        return 1;
}
