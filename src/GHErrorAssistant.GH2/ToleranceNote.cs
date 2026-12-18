namespace GHErrorAssistant.GH2;

internal static class ToleranceNote
{
    internal static string Prefix(bool reliable, double value) =>
        reliable ? $"At working tolerance {value:G6} — " :
        $"Provisional check at GH2 fallback tolerance {value:G6}. Verify your model tolerance before acting. ";
}
