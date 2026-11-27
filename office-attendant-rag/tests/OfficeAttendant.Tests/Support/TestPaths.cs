namespace OfficeAttendant.Tests.Support;

public static class TestPaths
{
    /// <summary>The seed knowledge file, copied next to the test binaries by the web project reference.</summary>
    public static string Knowledge { get; } = Path.Combine(AppContext.BaseDirectory, "knowledge", "office.md");
}
