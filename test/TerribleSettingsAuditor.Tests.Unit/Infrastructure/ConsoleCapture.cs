namespace TerribleSettingsAuditor.Core.Tests.Unit.Infrastructure;

/// <summary>
///  Redirects Console.Out for the lifetime of the instance. Console is process-wide, so any test
///  that uses this must be in the <see cref="ConsoleCollection"/> (runs without parallelization).
/// </summary>
public sealed class ConsoleCapture : IDisposable
{
    private readonly TextWriter _original;
    private readonly StringWriter _writer = new();

    public ConsoleCapture()
    {
        _original = Console.Out;
        Console.SetOut(_writer);
    }

    public string Output => _writer.ToString();

    public void Dispose()
    {
        Console.SetOut(_original);
        _writer.Dispose();
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public class ConsoleCollection
{
    public const string Name = "Console";
}
