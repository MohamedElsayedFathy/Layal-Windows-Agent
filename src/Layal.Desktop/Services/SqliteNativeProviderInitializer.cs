namespace Layal.Services;

/// <summary>Initializes the bundled SQLite provider exactly once for the process.</summary>
internal static class SqliteNativeProviderInitializer
{
    static SqliteNativeProviderInitializer()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    public static void EnsureInitialized()
    {
        // Trigger the static constructor before the first SQLite connection is opened.
    }
}
