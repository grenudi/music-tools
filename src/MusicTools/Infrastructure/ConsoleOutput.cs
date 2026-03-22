namespace MusicTools.Infrastructure;

/// Thread-safe, colored console output.
/// All public methods are safe to call from multiple threads simultaneously.
public sealed class ConsoleOutput
{
    private readonly object _sync = new();

    public void Header(string msg) => Print(msg, ConsoleColor.Cyan);
    public void Info(string msg) => Print(msg, null);
    public void Success(string msg) => Print(msg, ConsoleColor.Green);
    public void Warning(string msg) => Print(msg, ConsoleColor.Yellow);
    public void Error(string msg) => Print(msg, ConsoleColor.Red);
    public void Blank() => Print(string.Empty, null);

    private void Print(string msg, ConsoleColor? color)
    {
        lock (_sync)
        {
            if (color.HasValue)
            {
                Console.ForegroundColor = color.Value;
                Console.WriteLine(msg);
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine(msg);
            }
        }
    }
}
