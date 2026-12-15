using System.Diagnostics;
using System.Collections.Generic;
using Microsoft.Web.WebView2.Core;

namespace CyberX;

internal static class WebView2RuntimeManager
{
    // Bootstrapper Evergreen officiel Microsoft, utilisé uniquement si le Runtime manque.
    private const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private static readonly HashSet<CoreWebView2Environment> SubscribedEnvironments = new();

    public static async Task CheckAndOfferUpdateAsync(IWin32Window owner)
    {
        string? installedVersion = null;
        try
        {
            installedVersion = CoreWebView2Environment.GetAvailableBrowserVersionString(null);
        }
        catch
        {
            // Le Runtime est absent ou ne peut pas être détecté.
        }

        // Evergreen se met à jour automatiquement. Ne pas interroger un catalogue externe
        // et ne pas télécharger une mise à jour à chaque démarrage.
        if (!string.IsNullOrWhiteSpace(installedVersion))
            return;

        var answer = MessageBox.Show(owner,
            "Microsoft Edge WebView2 Runtime n'est pas détecté. CYBER X en a besoin pour afficher les pages.\n\nVeux-tu télécharger et installer le composant officiel Microsoft maintenant ?",
            "Installer le moteur de CYBER X",
            MessageBoxButtons.YesNo, MessageBoxIcon.Information);

        if (answer != DialogResult.Yes)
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

            using var process = Process.Start(new ProcessStartInfo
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
                "L'installation du moteur WebView2 est terminée. CYBER X va tenter de démarrer.",
                "WebView2", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner,
                "Impossible d'installer WebView2 automatiquement. CYBER X va tout de même tenter de démarrer.\n\n" + ex.Message +
                "\n\nTéléchargement officiel : https://developer.microsoft.com/microsoft-edge/webview2/",
                "WebView2 - Installation non terminée", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            try { if (File.Exists(installer)) File.Delete(installer); } catch { }
        }
    }

    public static void WatchForRuntimeUpdates(CoreWebView2Environment environment, IWin32Window owner)
    {
        // Une seule inscription par environnement (normal et privé peuvent être distincts).
        if (!SubscribedEnvironments.Add(environment))
            return;

        environment.NewBrowserVersionAvailable += (_, _) =>
        {
            if (owner is not Form form || form.IsDisposed || !form.IsHandleCreated)
                return;

            try
            {
                form.BeginInvoke(new Action(() =>
                {
                    if (form.IsDisposed) return;
                    MessageBox.Show(form,
                        "Une nouvelle version du moteur WebView2 a été téléchargée par Microsoft.\n\nFerme puis relance CYBER X pour utiliser cette version. Pense à enregistrer ton travail avant de quitter.",
                        "Mise à jour du moteur disponible",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }));
            }
            catch
            {
                // La fermeture de l'application ne doit jamais être bloquée par cette notification.
            }
        };
    }
}
