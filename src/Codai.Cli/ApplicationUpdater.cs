using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Codai.Application.Abstractions;
using Codai.Configuration;
using NuGet.Versioning;

namespace Codai.Cli;

/// <summary>Selects when <c>dotnet tool update</c> runs relative to the running Codai process.</summary>
internal enum InstallMode
{
    /// <summary>Run the update now and wait for it to finish.</summary>
    Immediate,

    /// <summary>Hand the update to a detached helper that starts after this process exits.</summary>
    AfterExit,
}

internal sealed class ApplicationUpdater : IApplicationUpdater, IDisposable
{
    private const string FeedUri = "https://api.nuget.org/v3/index.json";

    private readonly HttpClient _http;
    private readonly string _currentVersion;
    private readonly string? _toolDirectory;
    private readonly Func<ProcessStartInfo, CancellationToken, Task<(int ExitCode, string Error)>> _run;
    private readonly InstallMode _mode;
    private readonly Action<ProcessStartInfo> _launch;
    private readonly int _processId;
    private readonly bool _ownsHttp;
    private string? _approvedVersion;

    public ApplicationUpdater()
        : this(new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 1024 * 1024,
        }, CodaiDefaults.Version, AppContext.BaseDirectory)
    {
        _ownsHttp = true;
    }

    internal ApplicationUpdater(HttpClient http, string currentVersion, string baseDirectory,
        Func<ProcessStartInfo, CancellationToken, Task<(int ExitCode, string Error)>>? run = null,
        InstallMode? mode = null, Action<ProcessStartInfo>? launch = null, int? processId = null)
    {
        _http = http;
        _currentVersion = currentVersion;
        _toolDirectory = FindToolDirectory(baseDirectory);
        _run = run ?? RunProcessAsync;
        // Windows keeps the running tool's DLLs locked, so the store cannot be replaced while Codai runs.
        _mode = mode ?? (OperatingSystem.IsWindows() ? InstallMode.AfterExit : InstallMode.Immediate);
        _launch = launch ?? LaunchDetached;
        _processId = processId ?? Environment.ProcessId;
    }

    public async Task<ApplicationUpdateInfo> CheckAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await CheckReleaseAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The update check timed out. Check your connection and try again.");
        }
    }

    private async Task<ApplicationUpdateInfo> CheckReleaseAsync(CancellationToken cancellationToken)
    {
        _approvedVersion = null;
        using var response = await _http.GetAsync("https://api.nuget.org/v3-flatcontainer/codai/index.json",
            cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var document = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken)
            .ConfigureAwait(false) ?? throw new InvalidDataException("NuGet returned an empty version list.");
        var latest = document.RootElement.GetProperty("versions").EnumerateArray()
            .Select(item => NuGetVersion.TryParse(item.GetString(), out var version) ? version : null)
            .Where(version => version is not null && !version.IsPrerelease)
            .OrderByDescending(version => version)
            .FirstOrDefault() ?? throw new InvalidDataException("NuGet returned no stable Codai releases.");
        if (!NuGetVersion.TryParse(_currentVersion, out var current))
        {
            throw new InvalidDataException($"Cannot compare running version '{_currentVersion}'.");
        }

        var available = latest > current;
        var versionText = latest.ToNormalizedString();
        string? reason = _toolDirectory is null
            ? "Automatic updates require a global or --tool-path .NET tool installation. Source builds, local tools, and standalone builds must be updated manually."
            : null;
        if (available && reason is null)
        {
            _approvedVersion = versionText;
        }
        return new(_currentVersion, versionText, available, reason);
    }

    public async Task InstallAsync(string version, CancellationToken cancellationToken = default)
    {
        if (_toolDirectory is null || _approvedVersion is null || version != _approvedVersion)
        {
            throw new InvalidOperationException("Check for updates before installing the latest stable version.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (_mode == InstallMode.AfterExit)
        {
            _launch(BuildDeferredInstall(_processId, _toolDirectory, version, DeferredLogPath));
            _approvedVersion = null;
            return;
        }

        var start = new ProcessStartInfo("dotnet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        };
        foreach (var argument in ToolUpdateArguments(_toolDirectory, version))
        {
            start.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(3));
        (int ExitCode, string Error) result;
        try
        {
            result = await _run(start, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("The update timed out. Run /update to check again.");
        }
        if (result.ExitCode != 0)
        {
            var detail = result.Error.Trim();
            throw new InvalidOperationException($"dotnet tool update failed (exit {result.ExitCode}). {detail[..Math.Min(detail.Length, 1000)]}");
        }
        _approvedVersion = null;
    }

    internal static string DeferredLogPath => Path.Combine(Path.GetTempPath(), "codai-update.log");

    private static string[] ToolUpdateArguments(string toolDirectory, string version) =>
        ["tool", "update", "Codai", "--tool-path", toolDirectory, "--version", version, "--source", FeedUri, "--verbosity", "minimal"];

    /// <summary>
    /// Builds a hidden PowerShell helper that waits for <paramref name="processId"/> to exit, then runs the
    /// same <c>dotnet tool update</c> command. Values are passed as an encoded command, so no shell quoting applies.
    /// </summary>
    internal static ProcessStartInfo BuildDeferredInstall(int processId, string toolDirectory, string version, string logPath)
    {
        static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
        var arguments = string.Join(' ', ToolUpdateArguments(toolDirectory, version).Select(Quote));
        var script = $"$ErrorActionPreference = 'Continue'\r\n" +
            $"Wait-Process -Id {processId} -ErrorAction SilentlyContinue\r\n" +
            $"& dotnet {arguments} *> {Quote(logPath)}\r\n";
        var start = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = Path.GetTempPath(),
        };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-EncodedCommand",
            Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) })
        {
            start.ArgumentList.Add(argument);
        }
        return start;
    }

    private static void LaunchDetached(ProcessStartInfo start)
    {
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start the update helper.");
    }

    internal static string? FindToolDirectory(string baseDirectory)
    {
        var directory = new DirectoryInfo(baseDirectory);
        while (directory.Parent is not null)
        {
            if (directory.Name.Equals(".store", StringComparison.OrdinalIgnoreCase))
            {
                var parts = Path.GetRelativePath(directory.FullName, baseDirectory)
                    .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return parts.Length >= 7 && parts[0].Equals("codai", StringComparison.OrdinalIgnoreCase) &&
                    parts[2].Equals("codai", StringComparison.OrdinalIgnoreCase) && parts[1] == parts[3] &&
                    NuGetVersion.TryParse(parts[1], out _) && parts[4] == "tools"
                    ? directory.Parent.FullName : null;
            }
            directory = directory.Parent;
        }
        return null;
    }

    private static async Task<(int ExitCode, string Error)> RunProcessAsync(ProcessStartInfo start,
        CancellationToken cancellationToken)
    {
        using var process = new Process { StartInfo = start };
        process.Start();
        process.StandardInput.Close();
        var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
        var error = process.StandardError.ReadToEndAsync(cancellationToken);
        try
        {
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            return (process.ExitCode, await error.ConfigureAwait(false) + await output.ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                await Task.WhenAll(output, error).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
            throw;
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }
}