using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;

namespace CyberX;

internal static class WebView2RuntimeManager
{
    private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    private const string UpdateFeedUrl = "https://edgeupdates.microsoft.com/api/products?view=enterprise";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private static readonly HashSet<CoreWebView2Environment> SubscribedEnvironments = new();

    private const string RuntimeClientId = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    public static Version? GetInstalledVersion()
    {
        // MODE DE TEST TEMPORAIRE : définir CYBERX_TEST_WEBVIEW2_VERSION (ex. 1.0.0.0)
        // avant de lancer CYBER X simule une ancienne version sans modifier Windows.
        // Supprimer cette variable d'environnement pour retrouver la détection réelle.
        var simulatedVersion = Environment.GetEnvironmentVariable("CYBERX_TEST_WEBVIEW2_VERSION");
        if (!string.IsNullOrWhiteSpace(simulatedVersion) &&
            Version.TryParse(simulatedVersion, out var simulated) &&
            simulated > new Version(0, 0, 0, 0))
            return simulated;

        // Microsoft documente la valeur pv dans les clés EdgeUpdate dédiées au Runtime.
        // Ne pas utiliser GetAvailableBrowserVersionString() ici : cette API peut aussi
        // retourner une version d'un canal de prévisualisation Edge.
        var locations = Environment.Is64BitOperatingSystem
            ? new[]
            {
                (RegistryHive.LocalMachine, $@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{RuntimeClientId}"),
                (RegistryHive.CurrentUser,  $@"Software\Microsoft\EdgeUpdate\Clients\{RuntimeClientId}")
            }
            : new[]
            {
                (RegistryHive.LocalMachine, $@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{RuntimeClientId}"),
                (RegistryHive.CurrentUser,  $@"Software\Microsoft\EdgeUpdate\Clients\{RuntimeClientId}")
            };

        foreach (var (hive, path) in locations)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32);
                using var key = baseKey.OpenSubKey(path);
                var value = key?.GetValue("pv") as string;
                if (Version.TryParse(value, out var version) && version > new Version(0, 0, 0, 0))
                    return version;
            }
            catch { }
        }

        return null;
    }

    public static async Task<Version> GetLatestStableVersionAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UpdateFeedUrl);
        request.Headers.UserAgent.ParseAdd("CYBER-X-WebView2-Updater/1.0");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // Le flux Enterprise expose les fichiers publiés dans "Artifacts", pas "Files".
        // On filtre le canal Stable et l'architecture Windows avant de comparer les versions.
        Version? latest = null;
        var expectedArchitecture = Environment.Is64BitOperatingSystem ? "x64" : "x86";

        foreach (var channel in json.RootElement.EnumerateArray())
        {
            if (!channel.TryGetProperty("Product", out var channelName) ||
                !string.Equals(channelName.GetString(), "Stable", StringComparison.OrdinalIgnoreCase) ||
                !channel.TryGetProperty("Releases", out var releases) ||
                releases.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var release in releases.EnumerateArray())
            {
                if (!release.TryGetProperty("Platform", out var platform) ||
                    !string.Equals(platform.GetString(), "Windows", StringComparison.OrdinalIgnoreCase) ||
                    !release.TryGetProperty("Architecture", out var architecture) ||
                    !string.Equals(architecture.GetString(), expectedArchitecture, StringComparison.OrdinalIgnoreCase) ||
                    !release.TryGetProperty("ProductVersion", out var versionElement) ||
                    !Version.TryParse(versionElement.GetString(), out var version) ||
                    !release.TryGetProperty("Artifacts", out var artifacts) ||
                    artifacts.ValueKind != JsonValueKind.Array ||
                    artifacts.GetArrayLength() == 0)
                    continue;

                // Le flux Edge Updates peut contenir plusieurs produits dans le même canal.
                // L'entrée WebView2 Runtime est identifiée par ses métadonnées d'artefact.
                bool isWebView2Runtime = artifacts.EnumerateArray().Any(artifact =>
                {
                    foreach (var property in artifact.EnumerateObject())
                    {
                        if (property.Value.ValueKind == JsonValueKind.String &&
                            property.Value.GetString()!.Contains("WebView2", StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                    return false;
                });

                if (!isWebView2Runtime)
                    continue;

                if (latest is null || version > latest)
                    latest = version;
            }
        }

        return latest ?? throw new InvalidOperationException(
            "Le catalogue Microsoft n'a fourni aucune version Stable Windows x64 identifiable comme WebView2 Runtime. Aucune comparaison n'a été effectuée.");
    }

    public static async Task InstallOrUpdateAsync(IWin32Window owner)
    {
        var installer = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebView2Setup.exe");
        try
        {
            using (var response = await Http.GetAsync(BootstrapperUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = new FileStream(installer, FileMode.Create, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output);
            }

            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = installer, Arguments = "/silent /install",
                UseShellExecute = true, Verb = "runas"
            });
            if (process is null) throw new InvalidOperationException("L'installateur Microsoft n'a pas pu démarrer.");
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"L'installation s'est terminée avec le code {process.ExitCode}.");

            MessageBox.Show(owner, "L'installation / mise à jour de WebView2 est terminée. Redémarre CYBER X si le moteur était déjà utilisé.", "WebView2", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "Impossible de mettre à jour WebView2.\n\n" + ex.Message, "WebView2 - Erreur", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { try { if (File.Exists(installer)) File.Delete(installer); } catch { } }
    }

    public static async Task CheckAndOfferUpdateAsync(IWin32Window owner)
    {
        if (GetInstalledVersion() is not null) return;
        var answer = MessageBox.Show(owner,
            "Microsoft Edge WebView2 Runtime n'est pas détecté. CYBER X en a besoin pour afficher les pages.\n\nVeux-tu télécharger et installer le composant officiel Microsoft maintenant ?",
            "Installer le moteur de CYBER X", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer == DialogResult.Yes) await InstallOrUpdateAsync(owner);
    }

    public static void WatchForRuntimeUpdates(CoreWebView2Environment environment, IWin32Window owner)
    {
        if (!SubscribedEnvironments.Add(environment)) return;
        environment.NewBrowserVersionAvailable += (_, _) =>
        {
            if (owner is not Form form || form.IsDisposed || !form.IsHandleCreated) return;
            try
            {
                form.BeginInvoke(new Action(() =>
                {
                    if (form.IsDisposed) return;
                    MessageBox.Show(form,
                        "Une nouvelle version du moteur WebView2 a été téléchargée par Microsoft.\n\nFerme puis relance CYBER X pour utiliser cette version.",
                        "Mise à jour du moteur disponible", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            }
            catch { }
        };
    }
}