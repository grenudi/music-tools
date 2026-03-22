using MusicTools.Commands;

namespace MusicTools.Infrastructure;

/// <summary>
///     Result of CLI argument parsing.  Three cases, no nullables (§6.1 + §6.3).
///     Consumed at the top-level boundary in Program.cs via a switch expression;
///     the interior never sees a raw <c>bool</c> or nullable <c>ErrorMsg</c>.
/// </summary>
public abstract record CliParseResult
{
    private CliParseResult() { } // closed hierarchy

    public sealed record Ok(ConvertOptions Options) : CliParseResult;

    public sealed record Help : CliParseResult;

    public sealed record Invalid(string Message) : CliParseResult;
}
