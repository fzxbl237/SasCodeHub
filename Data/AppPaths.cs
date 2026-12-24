namespace SasCodeHub.Data;

/// <summary>Resolves where the two local databases and the settings live.</summary>
public static class AppPaths
{
    /// <summary>Overrides the data folder, used by tests and portable runs.</summary>
    public const string DataDirectoryVariable = "SASCODEHUB_DATA_DIR";

    public static string DataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable(DataDirectoryVariable);
            if (!string.IsNullOrWhiteSpace(custom))
            {
                return Path.GetFullPath(custom);
            }
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                "SasCodeHub",
                "data");
        }
    }

    public static string SqlitePath => Path.Combine(DataDirectory, "sas_code_hub.db");

    public static string DocumentDbPath => Path.Combine(DataDirectory, "sas_documents.db");

    public static string UpdatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "SasCodeHub",
        "updates");

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "SasCodeHub",
        "settings.json");
}
