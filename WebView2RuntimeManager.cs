using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace CyberX;

internal static class WebView2RuntimeManager
{
    // Bootstrapper Evergreen officiel Microsoft : installe ou met à jour le Runtime.
    private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    private const string ReleasesUrl = "https://edgeupdates.microsoft.com/api/products?view=enterprise";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    public static async Task CheckAndOfferUpdateAsync(IWin32Window owner)
    {
        Version? installed = null;
        try
        {
            var installedText = await CoreWebView2Environment.GetAvailableBrowserVersionStringAsync(null);
            Version.TryParse(installedText?.Split(' ')[0], out installed);
        }
        catch
        {
            // Runtime absent ou non détectable : proposer son installation ci-dessous.
        }

        Version? latest = null;
        try
        {
            latest = await GetLatestStableVersionAsync();
        }
        catch
        {
            // Le contrôle en ligne est facultatif. On conserve le navigateur utilisable.
        }

        bool missing = installed is null;
        bool updateAvailable = !missing && latest is not null && latest > installed;
        if (!missing && !updateAvailable)
            return;

        string message = missing
            ? "Microsoft Edge WebView2 Runtime n'est pas détecté. CYBER X en a besoin pour afficher les pages.\n\nVeux-tu télécharger et installer le composant officiel Microsoft maintenant ?"
            : $"Une mise à jour du moteur WebView2 est disponible.\n\nVersion installée : {installed}\nDernière version stable détectée : {latest}\n\nVeux-tu installer la mise à jour officielle Microsoft maintenant ?";

        if (MessageBox.Show(owner, message, missing ? "Installer le moteur de CYBER X" : "Mettre à jour le moteur de CYBER X",
                MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
            return;

        string installer = Path.Combine(Path.GetTempPath(), "MicrosoftEdgeWebView2Setup.exe");
        try
        {
            using (var response = await Http.GetAsync(BootstrapperUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync();
                await using var output = new FileStream(installer, FileMode.Create, FileAccess.Write, FileShare.None);
                await input.CopyToAsync(output);
            }

            var process = Process.Start(new ProcessStartInfo
            {
                FileName = installer,
                Arguments = "/silent /install",
                UseShellExecute = true,
                Verb = "runas"
            });
            if (process is null)
                throw new InvalidOperationException("L'installateur Microsoft n'a pas pu démarrer.");

            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"L'installation Microsoft s'est terminée avec le code {process.ExitCode}.");

            MessageBox.Show(owner,
                "Le moteur WebView2 a été installé ou mis à jour. CYBER X va maintenant continuer son démarrage.",
                "WebView2", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                "Impossible d'installer ou de mettre à jour WebView2 automatiquement. CYBER X va tout de même tenter de démarrer.\n\n" + ex.Message +
                "\n\nTéléchargement officiel : https://developer.microsoft.com/microsoft-edge/webview2/",
                "WebView2 - Installation non terminée", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            try { if (File.Exists(installer)) File.Delete(installer); } catch { }
        }
    }

    private static async Task<Version?> GetLatestStableVersionAsync()
    {
        using var response = await Http.GetAsync(ReleasesUrl);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        Version? latest = null;

        // Le flux Enterprise Microsoft peut évoluer. On recherche les versions stables
        // x64 Windows du produit WebView2 Runtime sans dépendre de l'ordre des champs.
        void Visit(JsonElement element, bool inWebViewProduct = false, bool stable = false, bool windowsX64 = false)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                foreach (var child in element.EnumerateArray())
                    Visit(child, inWebViewProduct, stable, windowsX64);
                return;
            }
            if (element.ValueKind != JsonValueKind.Object) return;

            bool webView = inWebViewProduct;
            bool isStable = stable;
            bool isWindowsX64 = windowsX64;
            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind != JsonValueKind.String) continue;
                var value = property.Value.GetString() ?? "";
                if (value.Contains("WebView2 Runtime", StringComparison.OrdinalIgnoreCase)) webView = true;
                if (property.Name.Equals("Channel", StringComparison.OrdinalIgnoreCase) ||
                    property.Name.Equals("Product", StringComparison.OrdinalIgnoreCase))
                    if (value.Equals("Stable", StringComparison.OrdinalIgnoreCase)) isStable = true;
                if (property.Name.Equals("Platform", StringComparison.OrdinalIgnoreCase) &&
                    value.Equals("Windows", StringComparison.OrdinalIgnoreCase)) isWindowsX64 = true;
                if (property.Name.Equals("Architecture", StringComparison.OrdinalIgnoreCase) &&
                    value.Equals("x64", StringComparison.OrdinalIgnoreCase)) isWindowsX64 = true;
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.Name.Equals("ProductVersion", StringComparison.OrdinalIgnoreCase) &&
                    property.Value.ValueKind == JsonValueKind.String &&
                    webView && isStable && isWindowsX64 &&
                    Version.TryParse(property.Value.GetString(), out var version) &&
                    (latest is null || version > latest))
                    latest = version;

                Visit(property.Value, webView, isStable, isWindowsX64);
            }
        }

        Visit(document.RootElement);
        return latest;
    }
}
