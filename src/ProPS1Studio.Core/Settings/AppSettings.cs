using System.Text.Json;
using System.Text.Json.Serialization;
using ProPS1Studio.Core.Errors;
using ProPS1Studio.Core.Logging;

namespace ProPS1Studio.Core.Settings;

/// <summary>A completed conversion shown on the dashboard.</summary>
public sealed class RecentConversion
{
    public DateTime Timestamp { get; set; }
    public string InputPath { get; set; } = string.Empty;
    public string OutputPath { get; set; } = string.Empty;
    public bool Success { get; set; }
    public string? ErrorSummary { get; set; }
    public long OutputSizeBytes { get; set; }
    public bool RequireAdministrator { get; set; }
    public bool CompressedWithUpx { get; set; }
}

/// <summary>All persisted application settings. Never contains passwords or tokens.</summary>
public sealed class AppSettings
{
    public string? Ps2exeModulePath { get; set; }
    public string? UpxPath { get; set; }
    public string? DefaultOutputDirectory { get; set; }
    public bool CompressWithUpx { get; set; }
    public bool UpxForce { get; set; }
    public bool EnableSecretScan { get; set; } = true;
    public bool EncryptScript { get; set; } = true;
    public bool ProtectOutput { get; set; } = true;
    public List<string> ExtraSecretPatterns { get; set; } = new();
    public int ConversionTimeoutSeconds { get; set; } = 180;
    public string TimestampServer { get; set; } = "https://timestamp.digicert.com";
    public string? SignCertificateThumbprint { get; set; }
    public string? SignCertificateStoreLocation { get; set; } = "CurrentUser";
    public string? SignPfxPath { get; set; }
    public bool SignAfterConversion { get; set; }
    public string LogLevel { get; set; } = "Info";
    public bool OpenOutputFolderAfterConversion { get; set; } = true;

    /// <summary>Output file name template used when deriving the output path from the input:
    /// {name} input file name, {ext} input extension, {date} yyyyMMdd, {time} HHmmss.</summary>
    public string OutputPathTemplate { get; set; } = "{name}.exe";

    /// <summary>UI theme: "dark" or "light".</summary>
    public string Theme { get; set; } = "dark";

    public List<RecentConversion> RecentConversions { get; set; } = new();
    public string? LastInputDirectory { get; set; }
    public string? LastOutputDirectory { get; set; }

    /// <summary>True once the user has authenticated with KeyAuth at least once (drives register-first flow).</summary>
    public bool AuthCompleted { get; set; }

    /// <summary>Last remembered username. Never a password.</summary>
    public string? AuthLastUsername { get; set; }

    /// <summary>Named, reusable conversion option sets; applied with one click in Convert/BatToExe.</summary>
    public List<ConversionPreset> Presets { get; set; } = new();

    public AppSettings Clone() => JsonSerializer.Deserialize<AppSettings>(
        JsonSerializer.Serialize(this, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;
}

/// <summary>A named set of conversion options that can be applied to a Convert or Bat-to-exe run.</summary>
public sealed record ConversionPreset
{
    public required string Name { get; init; }
    public bool RequireAdmin { get; init; }
    public bool NoConsole { get; init; }
    public bool CompressWithUpx { get; init; }
    public bool Encrypt { get; init; }
    public bool ProtectOutput { get; init; }
    public bool SignAfterConversion { get; init; }
    public int TimeoutSeconds { get; init; } = 180;
}

public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly string _filePath;
    private readonly IAppLogger _logger;
    private readonly object _sync = new();

    public SettingsStore(string filePath, IAppLogger logger)
    {
        _filePath = filePath;
        _logger = logger;
    }

    public string FilePath => _filePath;

    public AppSettings Load()
    {
        lock (_sync)
        {
            AppSettings? settings = null;
            Exception? readError = null;
            try
            {
                if (File.Exists(_filePath))
                {
                    var json = File.ReadAllText(_filePath);
                    settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                    if (settings is null)
                    {
                        throw new JsonException("Settings deserialized to null.");
                    }
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                or NotSupportedException or ArgumentException)
            {
                readError = ex;
            }

            if (readError is null)
            {
                var loaded = settings ?? new AppSettings();
                Normalize(loaded);
                return loaded;
            }

            if (readError is JsonException)
            {
                // Genuinely corrupt: keep a backup, then reset on disk.
                _logger.Write(LogLevel.Warn, nameof(SettingsStore),
                    $"Settings file was corrupt and has been reset: {readError.Message}");
                TryBackUpCorruptFile();
                var defaults = new AppSettings();
                try
                {
                    Save(defaults);
                }
                catch
                {
                    // Defaults remain in memory even if persistence fails.
                }

                return defaults;
            }

            // Transient IO problem (file locked, access denied): fall back to in-memory
            // defaults WITHOUT overwriting the file - the user's settings survive the next start.
            _logger.Write(LogLevel.Warn, nameof(SettingsStore),
                $"Settings file could not be read this time ({readError.Message}); using defaults until it becomes available again.");
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        lock (_sync)
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tempPath = _filePath + ".tmp";
            File.WriteAllText(tempPath, json);
            if (File.Exists(_filePath))
            {
                File.Replace(tempPath, _filePath, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _filePath);
            }
        }
    }

    private void TryBackUpCorruptFile()
    {
        try
        {
            if (File.Exists(_filePath))
            {
                File.Copy(_filePath, _filePath + ".bak", overwrite: true);
            }
        }
        catch
        {
            // ignored
        }
    }

    private static void Normalize(AppSettings settings)
    {
        if (settings.ConversionTimeoutSeconds < 15)
        {
            settings.ConversionTimeoutSeconds = 15;
        }

        if (settings.ConversionTimeoutSeconds > 3600)
        {
            settings.ConversionTimeoutSeconds = 3600;
        }

        if (settings.RecentConversions.Count > 50)
        {
            settings.RecentConversions = settings.RecentConversions.Take(50).ToList();
        }

        settings.ExtraSecretPatterns ??= new List<string>();
        settings.RecentConversions ??= new List<RecentConversion>();
        settings.Presets ??= new List<ConversionPreset>();
    }
}

/// <summary>Well-known application folders under the user profile.</summary>
public static class AppPaths
{
    public static string RootDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ProPS1Studio");

    public static string LogsDirectory => Path.Combine(RootDirectory, "logs");
    public static string ToolsDirectory => Path.Combine(RootDirectory, "tools");
    public static string TempDirectory => Path.Combine(RootDirectory, "temp");
    public static string SettingsFilePath => Path.Combine(RootDirectory, "settings.json");
    public static string DiagnosticsDirectory => Path.Combine(RootDirectory, "diagnostics");
}
