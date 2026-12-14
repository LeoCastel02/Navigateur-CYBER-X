using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace CyberX;

internal sealed record CyberXRelease(
    Version Version, string Name, string Notes, string DownloadUrl,
    string Sha256, string AssetName, DateTime PublishedAt);

internal static class UpdateManager
{
    private const string ApiUrl = "https://api.github.com/repos/LeoCastel02/Navigateur-CYBER-X/releases/latest";
    private static readonly HttpClient Http = CreateClient();
    private static readonly string DataRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CyberX");
    private static readonly string UpdateRoot = Path.Combine(DataRoot, "Updates");
    private static readonly string BackupRoot = Path.Combine(DataRoot, "Versions");

    public static Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 9, 0);

    private static HttpClient CreateClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CYBER-X-Updater/1.0");
        client.Timeout = TimeSpan.FromSeconds(45);
        return client;
    }

    public static async Task<CyberXRelease?> CheckLatestAsync(CancellationToken cancellationToken = default)
    {
        using var response = await Http.GetAsync(ApiUrl, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var root = json.RootElement;
        if (root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean())
            return null;

        var name = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? "" : "";
        var versionMatch = Regex.Match(name, @"(\d+\.\d+\.\d+)");
        if (!versionMatch.Success) return null;
        if (!Version.TryParse(versionMatch.Groups[1].Value, out var version)) return null;

        var assets = root.GetProperty("assets");
        foreach (var asset in assets.EnumerateArray())
        {
            var assetName = asset.GetProperty("name").GetString() ?? "";
            if (!assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                !assetName.Contains("Setup", StringComparison.OrdinalIgnoreCase)) continue;

            var digest = asset.TryGetProperty("digest", out var digestElement) ? digestElement.GetString() ?? "" : "";
            if (!digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ||
                !Regex.IsMatch(digest["sha256:".Length..], @"\\A[0-9a-fA-F]{64}\\z")) continue;
            var url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host != "github.com") continue;

            var notes = root.TryGetProperty("body", out var bodyElement) ? bodyElement.GetString() ?? "" : "";
            var published = root.TryGetProperty("published_at", out var dateElement) &&
                DateTime.TryParse(dateElement.GetString(), out var parsed) ? parsed.ToLocalTime() : DateTime.MinValue;
            return new CyberXRelease(version, name, notes, url, digest["sha256:".Length..], assetName, published);
        }
        return null;
    }

    public static bool ShouldCheckInBackground()
    {
        try
        {
            var file = Path.Combine(DataRoot, "last-update-check.txt");
            if (!File.Exists(file)) return true;
            return !DateTime.TryParse(File.ReadAllText(file), out var last) ||
                   DateTime.Now - last >= TimeSpan.FromHours(24);
        }
        catch { return true; }
    }

    public static void MarkChecked()
    {
        try
        {
            Directory.CreateDirectory(DataRoot);
            File.WriteAllText(Path.Combine(DataRoot, "last-update-check.txt"), DateTime.Now.ToString("O"));
        }
        catch { }
    }

    public static List<(string Folder, string Version, DateTime Date)> GetBackups()
    {
        Directory.CreateDirectory(BackupRoot);
        var result = new List<(string, string, DateTime)>();
        foreach (var dir in Directory.GetDirectories(BackupRoot))
        {
            try
            {
                var info = Path.Combine(dir, "cyberx-version.txt");
                var version = File.Exists(info) ? File.ReadAllText(info).Trim() : Path.GetFileName(dir);
                result.Add((dir, version, Directory.GetCreationTime(dir)));
            }
            catch { }
        }
        return result.OrderByDescending(x => x.Item3).ToList();
    }

    public static async Task<string> DownloadAndVerifyAsync(CyberXRelease release, IProgress<int>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(UpdateRoot);
        var destination = Path.Combine(UpdateRoot, release.AssetName);
        using var response = await Http.GetAsync(release.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;
        await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
        await using (var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            var buffer = new byte[81920];
            long received = 0;
            int read;
            while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                received += read;
                if (total.HasValue && total.Value > 0)
                    progress?.Report((int)Math.Clamp(received * 100 / total.Value, 0, 100));
            }
        }

        await using var file = File.OpenRead(destination);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(file, cancellationToken)).ToLowerInvariant();
        if (!CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(actual),
            System.Text.Encoding.ASCII.GetBytes(release.Sha256.ToLowerInvariant())))
        {
            File.Delete(destination);
            throw new InvalidDataException("La vérification SHA-256 a échoué. Le fichier téléchargé a été supprimé.");
        }
        return destination;
    }

    public static void StartInstall(string installerPath)
    {
        StartElevatedHelper("Update", installerPath, "");
    }

    public static void StartRestore(string backupFolder)
    {
        StartElevatedHelper("Restore", "", backupFolder);
    }

    private static void StartElevatedHelper(string mode, string installerPath, string backupFolder)
    {
        var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var scriptPath = Path.Combine(UpdateRoot, "cyberx-updater.ps1");
        Directory.CreateDirectory(UpdateRoot);
        File.WriteAllText(scriptPath, PowerShellScript, new System.Text.UTF8Encoding(true));

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = UpdateRoot
        };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-ExecutionPolicy");
        psi.ArgumentList.Add("Bypass");
        psi.ArgumentList.Add("-File");
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add("-Mode");
        psi.ArgumentList.Add(mode);
        psi.ArgumentList.Add("-InstallDir");
        psi.ArgumentList.Add(installDir);
        psi.ArgumentList.Add("-BackupRoot");
        psi.ArgumentList.Add(BackupRoot);
        psi.ArgumentList.Add("-ProcessId");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());
        psi.ArgumentList.Add("-Installer");
        psi.ArgumentList.Add(installerPath);
        psi.ArgumentList.Add("-RestoreFolder");
        psi.ArgumentList.Add(backupFolder);
        Process.Start(psi);
        Application.Exit();
    }

    private const string PowerShellScript = @"
param(
 [string]$Mode, [string]$InstallDir, [string]$BackupRoot,
 [int]$ProcessId, [string]$Installer, [string]$RestoreFolder
)
$ErrorActionPreference = 'Stop'
$log = Join-Path (Split-Path $BackupRoot -Parent) 'update.log'
function Log($m) { Add-Content -LiteralPath $log -Value ('['+(Get-Date -Format s)+'] '+$m) }
function Save-Version($source, $version) {
 if (!(Test-Path -LiteralPath $source)) { throw 'Dossier source introuvable.' }
 New-Item -ItemType Directory -Force -Path $BackupRoot | Out-Null
 $safe = ($version -replace '[^0-9A-Za-z._-]','_')
 $dest = Join-Path $BackupRoot ($safe+'_'+(Get-Date -Format 'yyyyMMdd_HHmmss'))
 Copy-Item -LiteralPath $source -Destination $dest -Recurse -Force
 Set-Content -LiteralPath (Join-Path $dest 'cyberx-version.txt') -Value $version
 Get-ChildItem -LiteralPath $BackupRoot -Directory | Sort-Object LastWriteTime -Descending | Select-Object -Skip 3 | Remove-Item -Recurse -Force
 return $dest
}
function Replace-Folder($source) {
 if (!(Test-Path -LiteralPath $source)) { throw 'Sauvegarde introuvable.' }
 if (Test-Path -LiteralPath $InstallDir) {
   Get-ChildItem -LiteralPath $InstallDir -Force | Remove-Item -Recurse -Force
 } else { New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null }
 Get-ChildItem -LiteralPath $source -Force | Where-Object { $_.Name -ne 'cyberx-version.txt' } |
   Copy-Item -Destination $InstallDir -Recurse -Force
}
try {
 Log ('Début '+$Mode)
 try { Wait-Process -Id $ProcessId -Timeout 120 -ErrorAction SilentlyContinue } catch {}
 Start-Sleep -Seconds 2
 if ($Mode -eq 'Update') {
   $version = 'version-'+(Get-Date -Format 'yyyyMMdd_HHmmss')
   Save-Version $InstallDir $version | Out-Null
   $args = '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /DIR=""'+$InstallDir+'""'
   $p = Start-Process -FilePath $Installer -ArgumentList $args -Wait -PassThru
   if ($p.ExitCode -ne 0) { throw ('Installateur terminé avec le code '+$p.ExitCode) }
   Log 'Mise à jour installée.'
 } elseif ($Mode -eq 'Restore') {
   Save-Version $InstallDir ('avant-restauration-'+(Get-Date -Format 'yyyyMMdd_HHmmss')) | Out-Null
   Replace-Folder $RestoreFolder
   Log 'Restauration effectuée.'
 } else { throw 'Mode inconnu.' }
 Start-Process -FilePath (Join-Path $InstallDir 'CYBER_X.exe')
} catch {
 Log ('ERREUR: '+$_.Exception.Message)
 if ($Mode -eq 'Update') {
   $last = Get-ChildItem -LiteralPath $BackupRoot -Directory | Sort-Object LastWriteTime -Descending | Select-Object -First 1
   if ($last) { try { Replace-Folder $last.FullName; Start-Process -FilePath (Join-Path $InstallDir 'CYBER_X.exe') } catch { Log ('Restauration automatique impossible: '+$_.Exception.Message) } }
 }
 Add-Type -AssemblyName System.Windows.Forms
 [System.Windows.Forms.MessageBox]::Show($_.Exception.Message, 'CYBER X - Mise à jour', 'OK', 'Error') | Out-Null
}
";
}
