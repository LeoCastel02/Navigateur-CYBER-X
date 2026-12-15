using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace CyberX;

internal static class WebView2RuntimeManager
{
    private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    private const string UpdateFeedUrl = "https://edgeupdates.microsoft.com/api/products?view=enterprise";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(45) };
    private static readonly HashSet<CoreWebView2Environment> SubscribedEnvironments = new();

    public static Version? GetInstalledVersion()
    {
        try
        {
            var value = CoreWebView2Environment.GetAvailableBrowserVersionString(null);
            return Version.TryParse(value, out var version) ? version : null;
        }
        catch { return null; }
    }

    public static async Task<Version> GetLatestStableVersionAsync(CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UpdateFeedUrl);
        request.Headers.UserAgent.ParseAdd("CYBER-X-WebView2-Updater/1.0");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        // Dans ce flux, "Product" au niveau supérieur désigne le canal (Stable/Beta/Dev),
        // pas le produit. Il faut donc filtrer les fichiers de chaque release pour ne garder
        // que l'installateur du WebView2 Runtime, et jamais ceux du navigateur Edge.
        var expectedInstaller = Environment.Is64BitOperatingSystem
            ? "MicrosoftEdgeWebView2RuntimeInstallerX64.exe"
            : "MicrosoftEdgeWebView2RuntimeInstallerX86.exe";

        Version? latest = null;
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
                    !string.Equals(architecture.GetString(), Environment.Is64BitOperatingSystem ? "x64" : "x86", StringComparison.OrdinalIgnoreCase) ||
                    !release.TryGetProperty("ProductVersion", out var versionElement) ||
                    !Version.TryParse(versionElement.GetString(), out var version) ||
                    !release.TryGetProperty("Files", out var files) ||
                    files.ValueKind != JsonValueKind.Array)
                    continue;

                var containsWebView2Installer = files.EnumerateArray().Any(file =>
                    file.TryGetProperty("Name", out var name) &&
                    string.Equals(name.GetString(), expectedInstaller, StringComparison.OrdinalIgnoreCase));

                if (!containsWebView2Installer)
                    continue;

                if (latest is null || version > latest)
                    latest = version;
            }
        }

        return latest ?? throw new InvalidOperationException(
            "Microsoft n'a renvoyé aucune entrée Stable Windows correspondant explicitement à l'installateur WebView2 Runtime (" + expectedInstaller + "). Aucune comparaison n'a été effectuée.");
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