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
        // GetAvailableBrowserVersionString(null) peut retourner une version d'Edge Preview.
        // Pour identifier le Runtime Evergreen installé, Microsoft recommande la valeur pv
        // enregistrée sous le GUID propre à WebView2 Runtime.
        const string runtimeGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
        var registryPaths = new List<string>();

        if (Environment.Is64BitOperatingSystem)
            registryPaths.Add($@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{runtimeGuid}");
        else
            registryPaths.Add($@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{runtimeGuid}");

        registryPaths.Add($@"Software\Microsoft\EdgeUpdate\Clients\{runtimeGuid}");

        foreach (var path in registryPaths)
        {
            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            {
                try
                {
                    using var key = hive.OpenSubKey(path);
                    var value = key?.GetValue("pv") as string;
                    if (Version.TryParse(value, out var version) && version > new Version(0, 0, 0, 0))
                        return version;
                }
                catch { }
            }
        }

        return null;
    }

    public static async Task<Version> GetLatestStableVersionAsync(CancellationToken cancellationToken = default)
    {
        // La page Microsoft Learn liste les versions WebView2 Runtime elles-mêmes.
        // Le flux Edge Updates mélange plusieurs produits et ne doit pas servir à
        // déduire la version du Runtime à partir de la version du navigateur Edge.
        const string releaseNotesUrl = "https://learn.microsoft.com/en-us/microsoft-edge/webview2/release-notes/runtime";
        using var request = new HttpRequestMessage(HttpMethod.Get, releaseNotesUrl);
        request.Headers.UserAgent.ParseAdd("CYBER-X-WebView2-Updater/1.0");
        using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var html = await response.Content.ReadAsStringAsync(cancellationToken);

        // Le premier Runtime standard de la page est le dernier Runtime stable.
        // "Preview Runtime" est explicitement exclu.
        var matches = System.Text.RegularExpressions.Regex.Matches(
            html,
            @"(?<!Preview )Runtime\s+(\d+\.\d+\.\d+\.\d+)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (System.Text.RegularExpressions.Match match in matches)
        {
            if (Version.TryParse(match.Groups[1].Value, out var version))
                return version;
        }

        throw new InvalidOperationException("Microsoft n'a pas publié de numéro de version stable WebView2 Runtime identifiable sur sa page officielle.");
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