using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System.Text.Json;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace CyberX;

public sealed class BrowserForm : Form
{
    private readonly FlowLayoutPanel tabStrip = new();
    private readonly TextBox address = new();
    private readonly Panel browserHost = new();
    private readonly Label status = new();
    private readonly List<BrowserTab> pages = new();
    private readonly string dataRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CyberX");
    private readonly string normalData;
    private readonly string privateData;
    private List<Favorite> favorites = new();
    private List<HistoryEntry> history = new();
    private BrowserPreferences preferences = new();
    private Label privacyIndicator = new();
    private Button sidebarToggleButton = new();
    private BrowserTab? active;
    private CoreWebView2Environment? normalEnvironment;
    private CoreWebView2Environment? privateEnvironment;
    private readonly Color background = Color.FromArgb(15, 15, 20);
    private readonly Color panel = Color.FromArgb(25, 25, 33);
    private readonly Color accent = Color.FromArgb(255, 55, 75);

    public BrowserForm()
    {
        normalData = Path.Combine(dataRoot, "Profile");
        privateData = Path.Combine(dataRoot, "PrivateSession");
        Directory.CreateDirectory(dataRoot);
        LoadData();
        Text = "CYBER X";
        // Fenêtre volontairement redimensionnable, y compris sur les petits écrans.
        MinimumSize = new Size(720, 450);
        var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
        Size = new Size(Math.Min(1420, Math.Max(720, work.Width - 80)),
                        Math.Min(900, Math.Max(450, work.Height - 80)));
        BackColor = background;
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        BuildInterface();
        ApplyPreferences();
        KeyDown += HandleShortcuts;
        FormClosing += (_, _) =>
        {
            foreach (var page in pages) page.View.Dispose();
            if (preferences.ClearHistoryOnExit) { history.Clear(); SaveData(); }
            try { if (Directory.Exists(privateData)) Directory.Delete(privateData, true); } catch { }
        };
        Shown += async (_, _) =>
        {
            // Le contrôle WebView2 est indépendant des mises à jour de CYBER X.
            // Une panne réseau ne doit jamais empêcher l'ouverture du navigateur.
            await WebView2RuntimeManager.CheckAndOfferUpdateAsync(this);
            await AddTab("cyberx://home");
            if (UpdateManager.ShouldCheckInBackground())
                _ = CheckUpdatesAsync(false);
        };
    }

    private void BuildInterface()
    {
        var root = new TableLayoutPanel { Name = "cyberx-root", Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = background };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var sidebar = new Panel { Name = "cyberx-sidebar", Dock = DockStyle.Fill, BackColor = Color.FromArgb(19, 19, 26) };
        root.Controls.Add(sidebar, 0, 0);
        sidebar.Controls.Add(new Label { Name = "cyberx-logo", Text = "X", ForeColor = accent, Font = new Font("Segoe UI", 22, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, Dock = DockStyle.Top, Height = 62 });
        AddSideButton(sidebar, "⌂", "Accueil", 82, () => Navigate("cyberx://home"));
        AddSideButton(sidebar, "★", "Favoris", 136, ShowFavorites);
        AddSideButton(sidebar, "◷", "Historique", 190, ShowHistory);
        AddSideButton(sidebar, "↓", "Téléchargements", 244, ShowDownloadsFolder);
        AddSideButton(sidebar, "⚙", "Paramètres", 298, ShowSettings);
        AddSideButton(sidebar, "🧩", "Extensions", 352, ShowExtensions);

        var main = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, BackColor = background };
        // Donner assez de hauteur à la rangée des onglets pour que la barre
        // de défilement horizontale ne rogne jamais le haut ou le bas des onglets.
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        main.RowStyles.Add(new RowStyle(SizeType.Absolute, 62));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(main, 1, 0);

        tabStrip.Dock = DockStyle.Fill;
        tabStrip.WrapContents = false;
        tabStrip.AutoScroll = true;
        tabStrip.FlowDirection = FlowDirection.LeftToRight;
        tabStrip.BackColor = panel;
        tabStrip.Padding = new Padding(8, 4, 0, 0);
        tabStrip.AutoScrollMargin = new Size(0, 0);
        main.Controls.Add(tabStrip, 0, 0);

        // Le contrôle de la barre latérale reste accessible même lorsqu'elle est masquée.
        var sidebarToggleBar = new Panel { Dock = DockStyle.Fill, BackColor = panel, Padding = new Padding(8, 1, 0, 1) };
        sidebarToggleButton = new Button
        {
            Name = "cyberx-sidebar-toggle", Text = "◀ Masquer la barre latérale",
            Size = new Size(205, 28), Location = new Point(8, 1),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(39, 39, 49),
            ForeColor = Color.White, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Cursor = Cursors.Hand
        };
        sidebarToggleButton.FlatAppearance.BorderSize = 0;
        sidebarToggleButton.Click += (_, _) => ToggleSidebar();
        sidebarToggleBar.Controls.Add(sidebarToggleButton);
        main.Controls.Add(sidebarToggleBar, 0, 1);

        var plus = MakeButton("+", 38);
        plus.Font = new Font("Segoe UI", 16, FontStyle.Bold);
        plus.Location = new Point(8, 7);
        plus.Click += async (_, _) => await AddTab("cyberx://home");
        tabStrip.Controls.Add(plus);
        tabStrip.Resize += (_, _) => LayoutTabStrip();

        var nav = new Panel { Name = "cyberx-navigation", Dock = DockStyle.Fill, BackColor = panel, Padding = new Padding(8, 6, 8, 6) };
        main.Controls.Add(nav, 0, 2);

        var back = MakeButton("‹", 38); back.Name = "nav-back"; back.Click += (_, _) => active?.View.CoreWebView2?.GoBack();
        var forward = MakeButton("›", 38); forward.Name = "nav-forward"; forward.Click += (_, _) => active?.View.CoreWebView2?.GoForward();
        var refresh = MakeButton("⟳", 38); refresh.Name = "nav-refresh"; refresh.Click += (_, _) => active?.View.CoreWebView2?.Reload();
        var home = MakeButton("⌂", 38); home.Name = "nav-home"; home.Click += (_, _) => Navigate("cyberx://home");
        var bookmark = MakeButton("☆", 38); bookmark.Name = "nav-bookmark"; bookmark.Click += (_, _) => AddFavorite();
        var privateButton = MakeButton("🕶", 42); privateButton.Name = "nav-private"; privateButton.Click += async (_, _) => await AddTab("cyberx://home", true);
        var historyButton = MakeButton("◷", 38); historyButton.Name = "nav-history"; historyButton.Click += (_, _) => ShowHistory();
        privacyIndicator = new Label
        {
            Text = "● PRIVÉ",
            ForeColor = Color.FromArgb(220, 170, 255),
            BackColor = Color.FromArgb(65, 35, 83),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
            Size = new Size(72, 30),
            Visible = false
        };

        address.Name = "nav-address";
        address.BackColor = Color.FromArgb(39, 39, 49);
        address.ForeColor = Color.White;
        address.BorderStyle = BorderStyle.FixedSingle;
        address.Font = new Font("Segoe UI", 10F);
        address.PlaceholderText = "Rechercher ou saisir une adresse…";
        address.Bounds = new Rectangle(8, 8, 600, 36);
        address.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        address.Enter += (_, _) => address.SelectAll();
        address.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                var input = address.Text.Trim();
                if (!string.IsNullOrWhiteSpace(input)) Navigate(input);
                e.SuppressKeyPress = true;
            }
        };
        nav.Resize += (_, _) => LayoutNavigationControls();
        nav.Controls.AddRange(new Control[] { back, forward, refresh, home, address, bookmark, privateButton, historyButton, privacyIndicator });

        browserHost.Dock = DockStyle.Fill;
        browserHost.BackColor = background;
        main.Controls.Add(browserHost, 0, 3);
        status.Dock = DockStyle.Bottom;
        status.Height = 22;
        status.ForeColor = Color.Gray;
        status.Text = $"CYBER X {UpdateManager.CurrentVersion.ToString(3)} • Prêt";
        browserHost.Controls.Add(status);
    }

    private void LayoutNavigationControls()
    {
        var nav = ControlsRecursive(this).FirstOrDefault(c => c.Name == "cyberx-navigation");
        if (nav is null || nav.IsDisposed) return;
        Control? Find(string name) => nav.Controls.Cast<Control>().FirstOrDefault(c => c.Name == name);
        var back = Find("nav-back"); var forward = Find("nav-forward");
        var refresh = Find("nav-refresh"); var home = Find("nav-home");
        var addressBox = Find("nav-address"); var bookmark = Find("nav-bookmark");
        var privateButton = Find("nav-private"); var historyButton = Find("nav-history");
        if (back is null || forward is null || refresh is null || home is null ||
            addressBox is null || bookmark is null || privateButton is null || historyButton is null) return;

        int x = 8;
        foreach (var button in new[] { back, forward, refresh, home })
        {
            // Centrage dans la zone utile avec une marge basse réelle pour conserver
            // la bordure inférieure des boutons, même avec le padding du panneau.
            int buttonTop = Math.Max(nav.Padding.Top, (nav.ClientSize.Height - button.Height) / 2);
            button.Location = new Point(x, buttonTop);
            x += button.Width + 2;
        }
        bool showPrivate = active?.IsPrivate == true;
        privacyIndicator.Visible = showPrivate;
        if (showPrivate)
        {
            privacyIndicator.Location = new Point(x + 3, Math.Max(nav.Padding.Top, (nav.ClientSize.Height - privacyIndicator.Height) / 2));
            x += privacyIndicator.Width + 7;
        }

        historyButton.Visible = true;
        bookmark.Visible = true;
        int rightWidth = bookmark.Width + privateButton.Width + historyButton.Width + 16;
        const int minimumAddress = 110;
        if (nav.ClientSize.Width - x - rightWidth - 8 < minimumAddress)
        {
            historyButton.Visible = false;
            rightWidth -= historyButton.Width + 4;
        }
        if (nav.ClientSize.Width - x - rightWidth - 8 < minimumAddress)
        {
            bookmark.Visible = false;
            rightWidth -= bookmark.Width + 4;
        }

        int addressWidth = Math.Max(48, nav.ClientSize.Width - x - rightWidth - 8);
        addressBox.Location = new Point(x + 4, Math.Max(nav.Padding.Top, (nav.ClientSize.Height - addressBox.Height) / 2));
        addressBox.Width = addressWidth;
        int rightX = addressBox.Right + 5;
        if (bookmark.Visible)
        {
            bookmark.Location = new Point(rightX, Math.Max(nav.Padding.Top, (nav.ClientSize.Height - bookmark.Height) / 2));
            rightX = bookmark.Right + 3;
        }
        privateButton.Location = new Point(rightX, Math.Max(nav.Padding.Top, (nav.ClientSize.Height - privateButton.Height) / 2));
        historyButton.Location = new Point(privateButton.Right + 3, Math.Max(nav.Padding.Top, (nav.ClientSize.Height - historyButton.Height) / 2));
        privacyIndicator.BringToFront();
    }

    private void LayoutTabStrip()
    {
        if (tabStrip.IsDisposed) return;
        var tabs = pages.Where(p => !p.IsClosed).ToList();
        if (tabs.Count == 0) return;
        int available = Math.Max(120, tabStrip.ClientSize.Width - 58);
        int width = Math.Clamp(available / tabs.Count, 112, preferences.TabWidth);
        foreach (var tab in tabs)
        {
            tab.Chip.Width = width;
            tab.TitleLabel.Location = new Point(8, 5);
            tab.TitleLabel.Width = Math.Max(35, width - 43);
            tab.TitleLabel.Height = 22;
            var close = tab.Chip.Controls.OfType<Label>().FirstOrDefault(c => c.Text == "×");
            if (close is not null) close.Location = new Point(width - 31, 2);
        }
    }

    private void ToggleSidebar()
    {
        preferences.ShowSidebar = !preferences.ShowSidebar;
        var root = ControlsRecursive(this).OfType<TableLayoutPanel>().FirstOrDefault(c => c.Name == "cyberx-root");
        var sidebar = ControlsRecursive(this).FirstOrDefault(c => c.Name == "cyberx-sidebar");
        if (root is not null) root.ColumnStyles[0].Width = preferences.ShowSidebar ? 62 : 0;
        if (sidebar is not null) sidebar.Visible = preferences.ShowSidebar;
        UpdateSidebarToggleButton();
        SaveData();
    }

    private void UpdateSidebarToggleButton()
    {
        if (sidebarToggleButton is null || sidebarToggleButton.IsDisposed) return;
        sidebarToggleButton.Text = preferences.ShowSidebar ? "◀ Masquer la barre latérale" : "▶ Afficher la barre latérale";
        sidebarToggleButton.AccessibleName = preferences.ShowSidebar ? "Masquer la barre latérale" : "Afficher la barre latérale";
    }

    private void AddSideButton(Control parent, string glyph, string tip, int top, Action action)
    {
        var button = new Button
        {
            Text = glyph, Tag = tip, Bounds = new Rectangle(8, top, 46, 46),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(29, 29, 39),
            ForeColor = Color.White, Font = new Font("Segoe UI Symbol", 17),
            Cursor = Cursors.Hand
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => action();
        new ToolTip().SetToolTip(button, tip);
        parent.Controls.Add(button);
    }

    private Button MakeButton(string text, int width) => new()
    {
        Text = text, Width = width, Height = 36, FlatStyle = FlatStyle.Flat,
        BackColor = Color.FromArgb(39, 39, 49), ForeColor = Color.White,
        Font = new Font("Segoe UI", 14), Cursor = Cursors.Hand
    };

    private async Task AddTab(string target, bool isPrivate = false)
    {
        var view = new WebView2 { Dock = DockStyle.Fill, Visible = false };
        browserHost.Controls.Add(view);
        var tab = new BrowserTab(view, isPrivate);
        pages.Add(tab);

        var chip = new Panel
        {
            Width = preferences.TabWidth, Height = 32,
            BackColor = isPrivate ? Color.FromArgb(66, 38, 86) : Color.FromArgb(35, 35, 44),
            Margin = new Padding(0, 0, 6, 0)
        };
        var title = new Label
        {
            Text = isPrivate ? "◉ PRIVÉ • Nouvel onglet" : "Nouvel onglet",
            ForeColor = isPrivate ? Color.FromArgb(232, 198, 255) : Color.White,
            AutoEllipsis = true, Location = new Point(8, 5), Size = new Size(140, 22), Cursor = Cursors.Hand
        };
        var close = new Label { Text = "×", ForeColor = Color.Silver, Font = new Font("Segoe UI", 13), TextAlign = ContentAlignment.MiddleCenter, Location = new Point(151, 2), Size = new Size(27, 27), Cursor = Cursors.Hand };
        title.Click += (_, _) => ActivateTab(tab);
        chip.Click += (_, _) => ActivateTab(tab);
        close.Click += (_, _) => CloseTab(tab);
        chip.Controls.Add(title);
        chip.Controls.Add(close);
        tab.Chip = chip;
        tab.TitleLabel = title;
        tabStrip.Controls.Add(chip);
        LayoutTabStrip();
        ActivateTab(tab);

        try
        {
            var environment = isPrivate
                ? (privateEnvironment ??= await CoreWebView2Environment.CreateAsync(null, privateData))
                : (normalEnvironment ??= await CreateNormalEnvironmentAsync());
            WebView2RuntimeManager.WatchForRuntimeUpdates(environment, this);
            await view.EnsureCoreWebView2Async(environment);
            var core = view.CoreWebView2;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.AreDevToolsEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.DocumentTitleChanged += (_, _) => UpdateTabTitle(tab);
            core.NavigationStarting += (_, e) =>
            {
                // NavigateToString utilise une URI data: interne : ne jamais l'afficher dans la barre d'adresse.
                if (active == tab && !tab.IsHome) address.Text = e.Uri;
                status.Text = isPrivate ? "CYBER X • Navigation privée" : "CYBER X • Chargement…";
            };
            core.NavigationCompleted += (_, _) =>
            {
                UpdateTabTitle(tab);
                if (!isPrivate && view.Source is not null && view.Source.Scheme is "http" or "https")
                    AddHistory(view.Source.ToString(), core.DocumentTitle);
                if (active == tab) status.Text = isPrivate ? "CYBER X • Session privée (non conservée)" : "CYBER X • Prêt";
            };
            // La barre de recherche de la page d'accueil transmet la saisie via WebMessage.
            core.WebMessageReceived += (_, e) =>
            {
                if (tab.IsClosed) return;
                var searchText = e.TryGetWebMessageAsString();
                if (searchText == "cyberx:extensions:manage")
                {
                    _ = ShowExtensionManagerAsync(tab);
                    return;
                }
                if (searchText.StartsWith("cyberx:extensions:", StringComparison.Ordinal))
                {
                    _ = HandleExtensionLibraryMessageAsync(tab, searchText);
                    return;
                }
                if (!string.IsNullOrWhiteSpace(searchText))
                    NavigateTab(tab, searchText);
            };
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                _ = AddTab(string.IsNullOrWhiteSpace(e.Uri) ? "cyberx://home" : e.Uri, isPrivate);
            };
            core.DownloadStarting += (_, e) => HandleDownload(e);
            NavigateTab(tab, target);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Le moteur WebView2 n'a pas pu démarrer.\nVérifie que Microsoft Edge WebView2 Runtime est installé.\n\n" + ex.Message,
                "CYBER X - Erreur moteur", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async Task<CoreWebView2Environment> CreateNormalEnvironmentAsync()
    {
        var options = new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = true
        };
        return await CoreWebView2Environment.CreateAsync(null, normalData, options);
    }

    private void ShowExtensions()
    {
        _ = AddTab("cyberx://extensions");
    }

    private async Task ShowExtensionManagerAsync(BrowserTab tab)
    {
        var normalTab = pages.FirstOrDefault(p => !p.IsPrivate && !p.IsClosed && p.View.CoreWebView2 is not null);
        if (normalTab?.View.CoreWebView2 is null)
        {
            MessageBox.Show(this, "Ouvre d'abord un onglet normal pour gérer les extensions.", "Extensions",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var profile = normalTab.View.CoreWebView2.Profile;
        using var dialog = new ExtensionManagerDialog(profile, Path.Combine(dataRoot, "Extensions"));
        dialog.ShowDialog(this);
        if (!tab.IsClosed) ActivateTab(tab);
    }

    private string ExtensionLibraryHtml()
    {
        return """
<!doctype html><html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Bibliothèque d'extensions • CYBER X</title>
<style>
:root{color-scheme:dark;--bg:#0f0f14;--panel:#191921;--card:#22222d;--accent:#ff374b;--muted:#aaaab7}
*{box-sizing:border-box}body{margin:0;background:radial-gradient(circle at 85% 0,#321722 0,transparent 34%),var(--bg);color:#f5f5f7;font:15px Segoe UI,Arial}
main{max-width:1180px;margin:auto;padding:36px 26px 60px}.eyebrow{color:#ff7180;font-weight:700;letter-spacing:2px;font-size:12px}
h1{font-size:34px;margin:9px 0}.intro{color:var(--muted);max-width:800px;line-height:1.6}
.categories{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:10px;margin:25px 0}
.category{background:#24242f;border:1px solid #41414e;text-align:left;min-height:62px;border-radius:10px;padding:12px 14px}
.category.active{background:#51232e;border-color:var(--accent)}.category span{display:block;font-size:12px;color:#c2bfca;font-weight:400;margin-top:4px}
button{border:0;border-radius:9px;padding:12px 16px;background:var(--accent);color:white;font-weight:700;cursor:pointer}.secondary{background:#343441}
.section{display:flex;align-items:center;justify-content:space-between;margin:28px 0 14px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(250px,1fr));gap:15px}
.card{background:linear-gradient(145deg,#24242f,#191921);border:1px solid #373743;border-radius:14px;padding:18px;min-height:180px}
.card h3{margin:0 0 8px}.card p{color:var(--muted);line-height:1.5;min-height:42px;margin:0 0 12px}.status{font-size:12px;color:#e8c3a2;margin:0 0 12px}
.small{font-size:12px;color:var(--muted)}.note{margin-top:22px;padding:15px;border:1px solid #59414a;background:#291c23;border-radius:12px;color:#e5cbd0;line-height:1.55}
#error{color:#ff9da8;white-space:pre-wrap;margin:12px 0}@media(max-width:600px){main{padding:24px 15px}h1{font-size:27px}}
</style></head><body><main>
<div class="eyebrow">CYBER X • EXTENSIONS</div><h1>Bibliothèque d'extensions</h1>
<p class="intro">Parcours les catégories du Chrome Web Store, comme dans la boutique officielle. Sélectionne une catégorie pour afficher ses extensions, puis installe celles que CYBER X peut charger. La compatibilité WebView2 n'est pas garantie pour toutes.</p>
<div class="categories" id="categories">
<button class="category active" data-id="productivity">Productivité<span>Organisation et travail</span></button>
<button class="category" data-id="accessibility">Accessibilité<span>Confort de lecture</span></button>
<button class="category" data-id="developer-tools">Outils de développement<span>Création et test</span></button>
<button class="category" data-id="education">Éducation<span>Apprentissage</span></button>
<button class="category" data-id="entertainment">Divertissement<span>Audio et vidéo</span></button>
<button class="category" data-id="lifestyle">Mode de vie<span>Services du quotidien</span></button>
<button class="category" data-id="news">Actualités<span>Informations</span></button>
<button class="category" data-id="photos">Photos<span>Images et capture</span></button>
<button class="category" data-id="search-tools">Outils de recherche<span>Recherche sur le Web</span></button>
<button class="category" data-id="shopping">Shopping<span>Achats et comparateurs</span></button>
<button class="category" data-id="social">Réseaux sociaux<span>Communautés</span></button>
<button class="category" data-id="communication">Communication<span>Messagerie</span></button>
</div>
<div class="section"><h2 id="heading">Productivité</h2><button class="secondary" onclick="window.chrome.webview.postMessage('cyberx:extensions:manage')">Mes extensions installées</button></div>
<div id="error"></div><span class="small" id="count">Chargement des extensions…</span>
<div class="grid" id="catalog"></div>
<p class="small">Les extensions affichées proviennent de la page publique de la catégorie sélectionnée. La boutique peut limiter l'accès automatisé ou modifier sa structure.</p>
<div class="note"><b>Installation automatique</b><br>Le bouton Installer télécharge le paquet depuis le service de distribution Google, le décompresse dans le dossier CYBER X et demande à WebView2 de le charger. Certaines extensions peuvent être refusées ou incompatibles.</div>
</main><script>
const grid=document.getElementById('catalog'),count=document.getElementById('count'),error=document.getElementById('error'),heading=document.getElementById('heading');
function send(obj){window.chrome.webview.postMessage('cyberx:extensions:'+JSON.stringify(obj))}
document.querySelectorAll('.category').forEach(btn=>btn.onclick=()=>{document.querySelectorAll('.category').forEach(x=>x.classList.remove('active'));btn.classList.add('active');heading.textContent=btn.childNodes[0].textContent.trim();error.textContent='';grid.innerHTML='';count.textContent='Chargement de la catégorie…';send({action:'category',category:btn.dataset.id})});
window.cyberxShowResults=items=>{grid.innerHTML='';count.textContent=items.length+' extension(s) trouvée(s)';if(!items.length){error.textContent='Aucune extension récupérée pour cette catégorie. La boutique peut limiter l’accès automatisé ou sa page a changé.';return}
items.forEach(item=>{const card=document.createElement('article');card.className='card';const h=document.createElement('h3');h.textContent=item.name;const p=document.createElement('p');p.textContent='Extension référencée sur le Chrome Web Store.';const st=document.createElement('div');st.className='status';st.textContent=item.status;const b=document.createElement('button');b.textContent='Installer';b.onclick=()=>{b.disabled=true;b.textContent='Installation…';send({action:'install',id:item.id,name:item.name})};const link=document.createElement('a');link.href='#';link.textContent='Voir la fiche officielle';link.style='display:inline-block;margin-left:10px;color:#ff9aa5';link.onclick=e=>{e.preventDefault();send({action:'open',id:item.id})};card.append(h,p,st,b,link);grid.append(card)})};
window.cyberxInstallStarted=name=>{error.textContent='Installation de '+name+' : téléchargement du paquet Google, extraction et chargement dans WebView2…';document.querySelectorAll('.card button').forEach(b=>{if(b.disabled)b.textContent='Installation…'})};
window.cyberxInstallResult=result=>{error.textContent=result.message;document.querySelectorAll('.card button').forEach(b=>{b.disabled=false;b.textContent='Installer'})};
window.cyberxShowError=message=>{error.textContent=message;count.textContent='Chargement impossible'};
send({action:'category',category:'productivity'});
</script></body></html>
""";
    }

    private async Task HandleExtensionLibraryMessageAsync(BrowserTab tab, string message)
    {
        try
        {
            using var request = JsonDocument.Parse(message["cyberx:extensions:".Length..]);
            var root = request.RootElement;
            var action = root.TryGetProperty("action", out var a) ? a.GetString() : "";
            if (action == "category")
            {
                var category = root.TryGetProperty("category", out var c) ? c.GetString() ?? "" : "";
                var results = await BrowseChromeWebStoreCategoryAsync(category);
                if (!tab.IsClosed && tab.View.CoreWebView2 is not null)
                    await tab.View.CoreWebView2.ExecuteScriptAsync("window.cyberxShowResults(" + JsonSerializer.Serialize(results) + ")");
            }
            else if (action == "search")
            {
                var query = root.TryGetProperty("query", out var q) ? q.GetString()?.Trim() ?? "" : "";
                var results = await SearchChromeWebStoreAsync(query);
                if (!tab.IsClosed && tab.View.CoreWebView2 is not null)
                    await tab.View.CoreWebView2.ExecuteScriptAsync("window.cyberxShowResults(" + JsonSerializer.Serialize(results) + ")");
            }
            else if (action == "open")
            {
                var id = root.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                if (!Regex.IsMatch(id, "^[a-p]{32}$")) throw new InvalidDataException("Identifiant d'extension invalide.");
                _ = AddTab("https://chromewebstore.google.com/detail/" + id);
            }
            else if (action == "install")
            {
                var id = root.TryGetProperty("id", out var i) ? i.GetString() ?? "" : "";
                var name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "Extension" : "Extension";
                if (tab.View.CoreWebView2 is not null)
                    await tab.View.CoreWebView2.ExecuteScriptAsync("window.cyberxInstallStarted(" + JsonSerializer.Serialize(name) + ")");
                var result = await InstallChromeWebStoreExtensionAsync(id, name);
                if (!tab.IsClosed && tab.View.CoreWebView2 is not null)
                    await tab.View.CoreWebView2.ExecuteScriptAsync("window.cyberxInstallResult(" + JsonSerializer.Serialize(result) + ")");
            }
        }
        catch (Exception ex)
        {
            if (!tab.IsClosed && tab.View.CoreWebView2 is not null)
                await tab.View.CoreWebView2.ExecuteScriptAsync("window.cyberxShowError(" + JsonSerializer.Serialize(ex.Message) + ")");
        }
    }

    private static readonly HttpClient ExtensionHttp = new()
    {
        Timeout = TimeSpan.FromSeconds(25)
    };

    private sealed record StoreExtension(string Id, string Name, string Url, string Status);
    private sealed record ExtensionInstallResult(bool Success, string Message);

    private async Task<List<StoreExtension>> BrowseChromeWebStoreCategoryAsync(string category)
    {
        // Les catégories du Chrome Web Store sont organisées en groupes/sous-catégories.
        // Les anciens slugs plats (ex. /productivity ou /shopping) renvoient 404.
        var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["productivity"] = "productivity/tools",
            ["accessibility"] = "make-chrome-yours/accessibility",
            ["developer-tools"] = "productivity/developer",
            ["education"] = "productivity/education",
            ["entertainment"] = "lifestyle/entertainment",
            ["lifestyle"] = "lifestyle/household",
            ["news"] = "lifestyle/news",
            ["photos"] = "lifestyle/art",
            ["search-tools"] = "productivity/tools",
            ["shopping"] = "lifestyle/shopping",
            ["social"] = "lifestyle/social",
            ["communication"] = "productivity/communication"
        };
        if (!categories.TryGetValue(category, out var slug))
            throw new InvalidDataException("Catégorie Chrome Web Store inconnue.");
        return await FetchChromeWebStorePageAsync("https://chromewebstore.google.com/category/extensions/" + slug + "?hl=fr");
    }

    private async Task<List<StoreExtension>> FetchChromeWebStorePageAsync(string url)
    {
        // Utilise un vrai moteur WebView2 pour laisser le Chrome Web Store exécuter
        // son JavaScript et charger ses cartes, au lieu de parser une réponse HTTP brute.
        using var probe = new WebView2
        {
            Visible = false,
            Size = new Size(1, 1)
        };
        browserHost.Controls.Add(probe);
        try
        {
            var environment = normalEnvironment ??= await CreateNormalEnvironmentAsync();
            await probe.EnsureCoreWebView2Async(environment);
            probe.CoreWebView2.Settings.AreDevToolsEnabled = false;
            probe.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;

            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                probe.CoreWebView2.NavigationCompleted -= OnNavigationCompleted;
                if (e.IsSuccess) completed.TrySetResult(true);
                else completed.TrySetException(new HttpRequestException(
                    "Le Chrome Web Store n'a pas pu charger la page (WebErrorStatus : " + e.WebErrorStatus + ")."));
            }

            probe.CoreWebView2.NavigationCompleted += OnNavigationCompleted;
            probe.CoreWebView2.Navigate(url);
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(35));

            // Laisse le temps aux composants de catalogue de s'hydrater après le chargement.
            await Task.Delay(2500);
            const string script = """
                (() => {
                  const rows = [];
                  const seen = new Set();
                  for (const a of document.querySelectorAll('a[href*="/detail/"]')) {
                    const href = a.href || '';
                    const m = href.match(/\/detail\/[^/]+\/([a-p]{32})(?:[/?#]|$)/i)
                           || href.match(/\/detail\/([a-p]{32})(?:[/?#]|$)/i);
                    if (!m) continue;
                    const id = m[1];
                    if (seen.has(id)) continue;
                    seen.add(id);
                    const card = a.closest('c-wiz, [role="listitem"], .a-d-na, section, article') || a;
                    const nameNode = card.querySelector('[title], h3, h2, .e-f-y, .a-f-e');
                    const name = (nameNode?.getAttribute('title') || nameNode?.innerText || a.innerText || '').trim();
                    rows.push({ id, name: name || ('Extension Chrome ' + id.slice(0,6)), url: href });
                  }
                  return JSON.stringify({ title: document.title, count: rows.length, rows });
                })()
                """;
            var raw = await probe.CoreWebView2.ExecuteScriptAsync(script);
            var json = JsonSerializer.Deserialize<string>(raw) ?? "{}";
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("rows", out var rows))
                throw new InvalidDataException("La page du Chrome Web Store n'a pas retourné de catalogue lisible.");
            var results = new List<StoreExtension>();
            foreach (var row in rows.EnumerateArray())
            {
                var id = row.GetProperty("id").GetString() ?? "";
                if (!Regex.IsMatch(id, "^[a-p]{32}$")) continue;
                var name = row.TryGetProperty("name", out var n) ? n.GetString() ?? "Extension Chrome" : "Extension Chrome";
                var link = row.TryGetProperty("url", out var u) ? u.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(link)) link = "https://chromewebstore.google.com/detail/" + id;
                results.Add(new StoreExtension(id, name, link, "Compatibilité WebView2 à vérifier"));
            }

            if (results.Count == 0)
            {
                var title = root.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : "";
                throw new InvalidDataException(
                    "WebView2 a chargé la page, mais aucune fiche d'extension n'a été détectée. Page reçue : " +
                    (string.IsNullOrWhiteSpace(title) ? "(titre absent)" : title) +
                    ". Le Chrome Web Store a peut-être changé sa structure ou demandé une validation.");
            }
            return results.Take(60).ToList();
        }
        finally
        {
            browserHost.Controls.Remove(probe);
        }
    }

    private static string GetExtensionNameFromSlug(string value, string id)
    {
        var match = Regex.Match(value, @"/detail/(?<slug>[a-z0-9-]{2,100})/", RegexOptions.IgnoreCase);
        var slug = match.Success ? match.Groups["slug"].Value : value;
        slug = Regex.Replace(slug, @"[^a-zA-Z0-9-]", "");
        var name = string.Join(" ", slug.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        return string.IsNullOrWhiteSpace(name) ? "Extension Chrome (" + id[..6] + ")" : name;
    }

    private async Task<List<StoreExtension>> SearchChromeWebStoreAsync(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
            throw new InvalidDataException("Choisis une catégorie pour parcourir les extensions.");
        var url = "https://chromewebstore.google.com/search/" + Uri.EscapeDataString(query) + "?hl=fr";
        return await FetchChromeWebStorePageAsync(url);
    }

    private async Task<ExtensionInstallResult> InstallChromeWebStoreExtensionAsync(string id, string name)
    {
        if (!Regex.IsMatch(id, "^[a-p]{32}$")) return new(false, "Identifiant d'extension invalide.");
        var root = Path.Combine(dataRoot, "Extensions");
        Directory.CreateDirectory(root);
        var temporary = Path.Combine(root, id + ".download");
        try
        {
            if (Directory.Exists(temporary)) Directory.Delete(temporary, true);
            Directory.CreateDirectory(temporary);
            var downloadUrl = "https://clients2.google.com/service/update2/crx?response=redirect&prodversion=131.0.0.0&acceptformat=crx2,crx3&x=id%3D" + id + "%26installsource%3Dondemand%26uc";
            using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
            request.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/131.0.0.0 Safari/537.36");
            using var response = await ExtensionHttp.SendAsync(request);
            response.EnsureSuccessStatusCode();
            var package = await response.Content.ReadAsByteArrayAsync();
            var zipOffset = GetCrxZipOffset(package);
            var unpack = Path.Combine(temporary, "unpacked");
            using (var stream = new MemoryStream(package, zipOffset, package.Length - zipOffset))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (var entry in archive.Entries)
                {
                    var target = Path.GetFullPath(Path.Combine(unpack, entry.FullName));
                    if (!target.StartsWith(Path.GetFullPath(unpack) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Le paquet contient un chemin de fichier non autorisé.");
                }
            }
            ZipFile.ExtractToDirectory(new MemoryStream(package, zipOffset, package.Length - zipOffset), unpack);
            var manifestPath = Path.Combine(unpack, "manifest.json");
            if (!File.Exists(manifestPath)) throw new InvalidDataException("Le paquet ne contient pas manifest.json.");
            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
            if (!manifest.RootElement.TryGetProperty("name", out _)) throw new InvalidDataException("Le manifeste est invalide.");
            var destination = Path.Combine(root, id);
            if (Directory.Exists(destination)) Directory.Delete(destination, true);
            Directory.Move(unpack, destination);
            var normalTab = pages.FirstOrDefault(p => !p.IsPrivate && !p.IsClosed && p.View.CoreWebView2 is not null);
            if (normalTab?.View.CoreWebView2 is null) throw new InvalidOperationException("Aucun profil normal WebView2 n'est disponible.");
            var installed = await normalTab.View.CoreWebView2.Profile.AddBrowserExtensionAsync(destination);
            Directory.Delete(temporary, true);
            return new(true, "Extension installée : " + installed.Name + ". Si elle n'apparaît pas immédiatement, redémarre CYBER X.");
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); } catch { }
            return new(false, "Installation impossible : " + ex.Message + " Google peut refuser le téléchargement ou l'extension peut être incompatible avec WebView2.");
        }
    }

    private static int GetCrxZipOffset(byte[] data)
    {
        if (data.Length < 16 || System.Text.Encoding.ASCII.GetString(data, 0, 4) != "Cr24")
            throw new InvalidDataException("Le serveur n'a pas renvoyé un paquet CRX valide.");
        var version = BitConverter.ToUInt32(data, 4);
        if (version == 3)
        {
            var offset = checked(12 + (int)BitConverter.ToUInt32(data, 8));
            if (offset >= data.Length) throw new InvalidDataException("En-tête CRX3 invalide.");
            return offset;
        }
        if (version == 2)
        {
            var offset = checked(16 + (int)BitConverter.ToUInt32(data, 8) + (int)BitConverter.ToUInt32(data, 12));
            if (offset >= data.Length) throw new InvalidDataException("En-tête CRX2 invalide.");
            return offset;
        }
        throw new InvalidDataException("Version CRX non prise en charge.");
    }

    private void ActivateTab(BrowserTab tab)
    {
        if (tab.IsClosed) return;
        active = tab;
        foreach (var page in pages)
        {
            page.View.Visible = page == tab;
            page.Chip.BackColor = page == tab
                ? (page.IsPrivate ? Color.FromArgb(93, 48, 120) : Color.FromArgb(68, 28, 39))
                : (page.IsPrivate ? Color.FromArgb(53, 34, 67) : Color.FromArgb(35, 35, 44));
        }
        tab.View.BringToFront();
        status.BringToFront();
        address.Text = tab.IsHome ? "" : (tab.View.Source?.ToString() ?? "");
        status.Text = tab.IsPrivate ? "CYBER X • NAVIGATION PRIVÉE • Historique et cookies de cette session non conservés" : "CYBER X • Prêt";
        address.BackColor = tab.IsPrivate ? Color.FromArgb(45, 35, 55) : Color.FromArgb(39, 39, 49);
        privacyIndicator.Visible = tab.IsPrivate;
        privacyIndicator.BringToFront();
        LayoutNavigationControls();
        LayoutTabStrip();
        if (tab.IsPrivate) address.ForeColor = Color.FromArgb(235, 210, 255);
        else address.ForeColor = Color.White;
    }

    private async void CloseTab(BrowserTab tab)
    {
        if (tab.IsClosed) return;
        tab.IsClosed = true;
        int index = pages.IndexOf(tab);
        pages.Remove(tab);
        tabStrip.Controls.Remove(tab.Chip);
        browserHost.Controls.Remove(tab.View);
        tab.View.Dispose();
        if (pages.Count == 0) await AddTab("cyberx://home");
        else ActivateTab(pages[Math.Clamp(index - 1, 0, pages.Count - 1)]);
    }

    private void UpdateTabTitle(BrowserTab tab)
    {
        var title = tab.View.CoreWebView2?.DocumentTitle;
        if (!string.IsNullOrWhiteSpace(title))
            tab.TitleLabel.Text = title.Length > 20 ? title[..20] + "…" : title;
    }

    private void Navigate(string input)
    {
        if (active is null) return;
        var target = ResolveAddress(input);
        if (target == "cyberx://home") { active.IsHome = true; address.Clear(); active.View.NavigateToString(HomeHtml()); }
        else { active.IsHome = false; active.View.CoreWebView2?.Navigate(target); }
    }

    private void NavigateTab(BrowserTab tab, string input)
    {
        if (input == "cyberx://home") { tab.IsHome = true; if (active == tab) address.Clear(); tab.View.NavigateToString(HomeHtml()); }
        else if (input == "cyberx://extensions")
        {
            tab.IsHome = true;
            if (active == tab) address.Clear();
            tab.View.NavigateToString(ExtensionLibraryHtml());
        }
        else { tab.IsHome = false; tab.View.CoreWebView2?.Navigate(ResolveAddress(input)); }
    }

    private string ResolveAddress(string input)
    {
        var value = input.Trim();
        if (value.Equals("cyberx://home", StringComparison.OrdinalIgnoreCase)) return "cyberx://home";
        if (value.Length == 0) return "cyberx://home";
        if (value.Contains(' ') || (!value.Contains('.') && !value.StartsWith("localhost", StringComparison.OrdinalIgnoreCase)))
        {
            var query = Uri.EscapeDataString(value);
            return preferences.SearchEngine switch
            {
                "Bing" => "https://www.bing.com/search?q=" + query,
                "DuckDuckGo" => "https://duckduckgo.com/?q=" + query,
                "Brave Search" => "https://search.brave.com/search?q=" + query,
                "Qwant" => "https://www.qwant.com/?q=" + query,
                _ => "https://www.google.com/search?q=" + query
            };
        }
        if (!value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            value = "https://" + value;
        return value;
    }

    private void HandleShortcuts(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.T) { _ = AddTab("cyberx://home"); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.W) { if (active is not null) CloseTab(active); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.L) { address.Focus(); address.SelectAll(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.R) { active?.View.CoreWebView2?.Reload(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.D) { AddFavorite(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.H) { ShowHistory(); e.SuppressKeyPress = true; }
        else if (e.Control && e.KeyCode == Keys.J) { ShowDownloadsFolder(); e.SuppressKeyPress = true; }
        else if (e.Control && e.Shift && e.KeyCode == Keys.N) { _ = AddTab("cyberx://home", true); e.SuppressKeyPress = true; }
        else if (e.Alt && e.KeyCode == Keys.Left) { active?.View.CoreWebView2?.GoBack(); e.SuppressKeyPress = true; }
        else if (e.Alt && e.KeyCode == Keys.Right) { active?.View.CoreWebView2?.GoForward(); e.SuppressKeyPress = true; }
    }

    private void AddFavorite()
    {
        if (active is null || active.IsPrivate) { ShowMessage("Les favoris ne sont pas enregistrés depuis une fenêtre privée."); return; }
        var url = active.View.Source?.ToString();
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("http")) { ShowMessage("Ouvre d'abord une page web à ajouter aux favoris."); return; }
        var name = active.View.CoreWebView2?.DocumentTitle;
        using var dialog = new FavoriteDialog(name ?? url, url);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            favorites.RemoveAll(f => f.Url == url);
            favorites.Add(new Favorite(dialog.FavoriteName, url));
            SaveData();
            status.Text = "Favori enregistré";
        }
    }

    private void ShowFavorites()
    {
        using var dialog = new FavoritesDialog(favorites);
        var result = dialog.ShowDialog(this);
        if (dialog.DeleteIndex >= 0 && dialog.DeleteIndex < favorites.Count)
        {
            favorites.RemoveAt(dialog.DeleteIndex);
            SaveData();
            status.Text = "Favori supprimé";
        }
        else if (result == DialogResult.OK && dialog.SelectedIndex >= 0 && dialog.SelectedIndex < favorites.Count)
            Navigate(favorites[dialog.SelectedIndex].Url);
    }

    private void ShowHistory()
    {
        using var dialog = new ListDialog("Historique", history.AsEnumerable().Reverse().Select(h => $"{h.Date:g}  —  {h.Title}  —  {h.Url}").ToList(), true, true);
        var result = dialog.ShowDialog(this);
        if (dialog.ClearRequested)
        {
            history.Clear();
            SaveData();
        }
        else if (result == DialogResult.OK && dialog.SelectedIndex >= 0)
        {
            var ordered = history.AsEnumerable().Reverse().ToList();
            if (dialog.SelectedIndex < ordered.Count) Navigate(ordered[dialog.SelectedIndex].Url);
        }
    }

    private void AddHistory(string url, string? title)
    {
        if (string.IsNullOrWhiteSpace(url) || url.StartsWith("about:")) return;
        history.Add(new HistoryEntry(DateTime.Now, title ?? url, url));
        if (history.Count > 1500) history.RemoveRange(0, history.Count - 1500);
        SaveData();
    }

    private void HandleDownload(CoreWebView2DownloadStartingEventArgs e)
    {
        var suggested = Path.GetFileName(e.ResultFilePath);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        var destination = Path.Combine(downloads, string.IsNullOrWhiteSpace(suggested) ? "telechargement" : suggested);
        if (preferences.AskBeforeDownloads)
        {
            using var dialog = new SaveFileDialog
            {
                FileName = Path.GetFileName(destination),
                InitialDirectory = downloads,
                Title = "Télécharger avec CYBER X"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) { e.Cancel = true; return; }
            destination = dialog.FileName;
        }
        e.ResultFilePath = destination;
        e.Handled = true;
        status.Text = "Téléchargement : " + Path.GetFileName(destination);
        e.DownloadOperation.StateChanged += (_, _) =>
        {
            if (e.DownloadOperation.State == CoreWebView2DownloadState.Completed)
                BeginInvoke(new Action(() => status.Text = "Téléchargement terminé : " + Path.GetFileName(destination)));
            else if (e.DownloadOperation.State == CoreWebView2DownloadState.Interrupted)
                BeginInvoke(new Action(() => status.Text = "Téléchargement interrompu"));
        };
    }

    private void ShowDownloadsFolder()
    {
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", folder) { UseShellExecute = true });
    }

    private void ShowSettings()
    {
        using var dialog = new SettingsDialog(preferences);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            preferences = dialog.Result;
            // L'image importée est copiée dans le profil CYBER X pour rester disponible
            // même si le fichier original est déplacé ou supprimé.
            if (!string.IsNullOrWhiteSpace(preferences.HomeBackgroundPath) && File.Exists(preferences.HomeBackgroundPath))
            {
                var ext = Path.GetExtension(preferences.HomeBackgroundPath).ToLowerInvariant();
                if (new[] { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" }.Contains(ext) && new FileInfo(preferences.HomeBackgroundPath).Length <= 15 * 1024 * 1024)
                {
                    var destination = Path.Combine(dataRoot, "home-background" + ext);
                    if (!string.Equals(Path.GetFullPath(preferences.HomeBackgroundPath), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                        File.Copy(preferences.HomeBackgroundPath, destination, true);
                    preferences.HomeBackgroundPath = destination;
                }
                else
                {
                    ShowMessage("Image non prise en charge ou trop volumineuse (maximum 15 Mo). Le fond prédéfini sera conservé.");
                    preferences.HomeBackgroundPath = "";
                }
            }
            SaveData();
            status.Text = "Paramètres enregistrés";
            ApplyPreferences();
            if (Equals(dialog.Tag, "GOOGLE_LOGIN")) _ = AddTab("https://accounts.google.com/");
        }
        else if (Equals(dialog.Tag, "CHECK_UPDATES"))
        {
            _ = CheckUpdatesAsync(true);
        }
        else if (Equals(dialog.Tag, "ROLLBACK"))
        {
            ShowRollbackDialog();
        }
        else if (Equals(dialog.Tag, "UPDATE_WEBVIEW2"))
        {
            _ = WebView2RuntimeManager.InstallOrUpdateAsync(this);
        }
    }

    private async Task CheckUpdatesAsync(bool showUpToDate)
    {
        try
        {
            status.Text = "CYBER X • Recherche de mises à jour…";
            var release = await UpdateManager.CheckLatestAsync();
            UpdateManager.MarkChecked();
            if (release is null)
            {
                if (showUpToDate) ShowMessage("Aucune version stable avec installateur vérifiable n'a été trouvée sur GitHub.");
                return;
            }

            if (release.Version <= UpdateManager.CurrentVersion)
            {
                if (showUpToDate)
                    ShowMessage($"CYBER X est à jour.\nVersion installée : {UpdateManager.CurrentVersion.ToString(3)}\nDernière version publiée : {release.Version.ToString(3)}");
                return;
            }

            var notes = string.IsNullOrWhiteSpace(release.Notes) ? "Aucune note de version n'a été ajoutée." : release.Notes;
            var prompt = $"Une nouvelle version de CYBER X est disponible !\n\nVersion actuelle : {UpdateManager.CurrentVersion.ToString(3)}\nNouvelle version : {release.Version.ToString(3)}\nPubliée le : {(release.PublishedAt == DateTime.MinValue ? "Date non précisée" : release.PublishedAt.ToString("dd/MM/yyyy"))}\n\nNotes de version :\n{notes}\n\nVeux-tu télécharger et installer cette mise à jour maintenant ?";
            if (MessageBox.Show(this, prompt, "Mise à jour CYBER X", MessageBoxButtons.YesNo, MessageBoxIcon.Information) != DialogResult.Yes)
            {
                status.Text = "CYBER X • Mise à jour reportée";
                return;
            }

            using var progress = new UpdateProgressDialog();
            progress.Show(this);
            var reporter = new Progress<int>(value => progress.SetProgress(value));
            string installer;
            try { installer = await UpdateManager.DownloadAndVerifyAsync(release, reporter); }
            finally { progress.Close(); }
            if (MessageBox.Show(this, $"Téléchargement terminé et intégrité SHA-256 vérifiée.\n\nLe programme va se fermer pour sauvegarder la version actuelle et lancer l'installation de CYBER X {release.Version.ToString(3)}.\n\nContinuer ?", "Installer CYBER X", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                UpdateManager.StartInstall(installer);
                return;
            }
            status.Text = "CYBER X • Installation reportée";
        }
        catch (Exception ex)
        {
            status.Text = "CYBER X • Erreur de mise à jour";
            ShowMessage("Impossible de rechercher ou télécharger la mise à jour.\n\n" + ex.Message);
        }
    }

    private void ShowRollbackDialog()
    {
        var backups = UpdateManager.GetBackups();
        if (backups.Count == 0)
        {
            ShowMessage("Aucune sauvegarde de version n'est disponible sur cet ordinateur.\n\nUne sauvegarde sera créée automatiquement avant la prochaine mise à jour.");
            return;
        }
        using var dialog = new RollbackDialog(backups);
        if (dialog.ShowDialog(this) == DialogResult.OK && dialog.SelectedFolder is not null)
        {
            if (MessageBox.Show(this, "CYBER X va se fermer et restaurer cette sauvegarde. La version actuelle sera elle aussi sauvegardée avant le remplacement.\n\nContinuer ?", "Restaurer une version", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
                UpdateManager.StartRestore(dialog.SelectedFolder);
        }
    }

    private Color GetStyleAccent() => preferences.HomeBackground switch
    {
        "Bleu cyber" => Color.FromArgb(59, 130, 246),
        "Violet" => Color.FromArgb(168, 85, 247),
        "Océan" => Color.FromArgb(6, 182, 212),
        "Forêt" => Color.FromArgb(34, 197, 94),
        "Noir minimal" => Color.FromArgb(190, 190, 205),
        _ => Color.FromArgb(255, 55, 75)
    };

    private void ApplyPreferences()
    {
        Color accentColor = GetStyleAccent();
        bool light = preferences.InterfaceTheme == "Clair";
        Color page = light ? Color.FromArgb(239, 241, 246) : preferences.InterfaceTheme == "Noir profond" ? Color.FromArgb(8, 8, 12) : Color.FromArgb(15, 15, 20);
        Color surfaces = light ? Color.FromArgb(222, 226, 234) : preferences.InterfaceTheme == "Noir profond" ? Color.FromArgb(17, 17, 23) : Color.FromArgb(25, 25, 33);
        Color foreground = preferences.TextColor switch
        {
            "Blanc" => Color.White, "Gris clair" => Color.Gainsboro, "Cyan" => Color.FromArgb(103, 232, 249),
            "Vert" => Color.FromArgb(134, 239, 172), _ => light ? Color.FromArgb(25, 27, 35) : Color.FromArgb(240, 240, 245)
        };
        FontStyle textStyle = preferences.BoldText ? FontStyle.Bold : FontStyle.Regular;
        FontFamily family;
        try { family = new FontFamily(preferences.TextFont); } catch { family = new FontFamily("Segoe UI"); }
        var root = ControlsRecursive(this).OfType<TableLayoutPanel>().FirstOrDefault(c => c.Name == "cyberx-root");
        if (root is not null) root.ColumnStyles[0].Width = preferences.ShowSidebar ? 62 : 0;
        var sidebar = ControlsRecursive(this).FirstOrDefault(c => c.Name == "cyberx-sidebar");
        if (sidebar is not null) sidebar.Visible = preferences.ShowSidebar;
        UpdateSidebarToggleButton();
        foreach (Control control in ControlsRecursive(this))
        {
            if (control.Name == "cyberx-logo") control.ForeColor = accentColor;
            if (control is Panel or TableLayoutPanel or FlowLayoutPanel) control.BackColor = surfaces;
            if (control is Button button)
            {
                button.BackColor = surfaces; button.ForeColor = foreground;
                button.Font = new Font(family, preferences.TextSize + 4, textStyle);
            }
            else if (control is Label label && label.Name != "cyberx-logo")
            {
                label.ForeColor = foreground;
                label.Font = new Font(family, preferences.TextSize, textStyle);
            }
            else if (control is TextBox box)
            {
                box.Font = new Font(family, preferences.TextSize + 1);
                box.BackColor = light ? Color.White : Color.FromArgb(39, 39, 49);
                box.ForeColor = foreground;
            }
        }
        BackColor = page; ForeColor = foreground;
        foreach (var tab in pages)
        {
            tab.Chip.Width = preferences.TabWidth;
            tab.TitleLabel.Width = Math.Max(70, preferences.TabWidth - 44);
            tab.TitleLabel.Font = new Font(family, preferences.TextSize, FontStyle.Regular);
        }
        address.BackColor = light ? Color.White : Color.FromArgb(39, 39, 49);
        address.ForeColor = foreground;
        browserHost.BackColor = page;
        foreach (var tab in pages.Where(p => p.IsHome && !p.IsClosed))
            tab.View.NavigateToString(HomeHtml());
        Invalidate(true);
    }

    private static IEnumerable<Control> ControlsRecursive(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            yield return child;
            foreach (var nested in ControlsRecursive(child)) yield return nested;
        }
    }

    private void LoadData()
    {
        try
        {
            var f = Path.Combine(dataRoot, "favorites.json");
            var h = Path.Combine(dataRoot, "history.json");
            var settings = Path.Combine(dataRoot, "settings.json");
            if (File.Exists(f)) favorites = JsonSerializer.Deserialize<List<Favorite>>(File.ReadAllText(f)) ?? new();
            if (File.Exists(h)) history = JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(h)) ?? new();
            if (File.Exists(settings)) preferences = JsonSerializer.Deserialize<BrowserPreferences>(File.ReadAllText(settings)) ?? new();
        }
        catch { favorites = new(); history = new(); }
    }

    private void SaveData()
    {
        try
        {
            Directory.CreateDirectory(dataRoot);
            File.WriteAllText(Path.Combine(dataRoot, "favorites.json"), JsonSerializer.Serialize(favorites));
            File.WriteAllText(Path.Combine(dataRoot, "history.json"), JsonSerializer.Serialize(history));
            File.WriteAllText(Path.Combine(dataRoot, "settings.json"), JsonSerializer.Serialize(preferences));
        }
        catch { status.Text = "Impossible d'enregistrer les données du profil"; }
    }

    private string HomeHtml()
    {
        var html = """
<!doctype html><html lang="fr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width">
<style>
*{box-sizing:border-box}body{margin:0;background:radial-gradient(ellipse at 50% 20%,#3a101e 0,#17131b 45%,#0d0e14 100%);color:#fff;font-family:Segoe UI,Arial;min-height:100vh;display:flex;align-items:center;justify-content:center}
main{text-align:center;width:min(760px,90%);padding:40px}.logo{font-size:64px;font-weight:900;letter-spacing:9px;color:#ff3655;text-shadow:0 0 24px #ff1744}
.sub{color:#aaa;letter-spacing:4px;font-size:12px;margin:4px 0 42px}.search{display:flex;background:#24232e;border:1px solid #55303b;border-radius:12px;padding:8px;box-shadow:0 12px 40px #0008}
input{flex:1;background:transparent;border:0;outline:0;color:white;font-size:17px;padding:12px}button{background:#ff3655;border:0;color:#fff;border-radius:8px;padding:0 24px;font-weight:700;cursor:pointer}
.links{display:flex;gap:14px;justify-content:center;margin-top:32px;flex-wrap:wrap}.links a{color:#ddd;text-decoration:none;background:#24232e;padding:12px 18px;border-radius:9px;border:1px solid #39313a}.links a:hover{border-color:#ff3655}
.note{color:#777;font-size:12px;margin-top:55px}
</style></head><body><main><div class="logo">CYBER X</div><div class="sub">YOUR WEB. YOUR RULES.</div>
<form class="search" onsubmit="event.preventDefault();window.chrome.webview.postMessage(document.getElementById('q').value)"><input id="q" placeholder="Rechercher ou saisir une adresse…"><button>GO</button></form>
<div class="links"><a href="https://www.youtube.com">YouTube</a><a href="https://www.twitch.tv">Twitch</a><a href="https://www.google.com">Google</a><a href="https://www.wikipedia.org">Wikipedia</a></div>
<div class="note">CYBER X 0.8 • YOUR WEB. YOUR RULES.</div></main></body></html>
""";
        var palette = preferences.HomeBackground switch
        {
            "Bleu cyber" => ("#10263a", "#111a27", "#080e18"),
            "Violet" => ("#27103a", "#17131f", "#0d0b14"),
            "Océan" => ("#0d3440", "#10232c", "#081318"),
            "Forêt" => ("#123322", "#17231b", "#0c130e"),
            "Noir minimal" => ("#17171b", "#111114", "#08080a"),
            _ => ("#3a101e", "#17131b", "#0d0e14")
        };
        var accentColor = GetStyleAccent();
        var accentHex = $"#{accentColor.R:X2}{accentColor.G:X2}{accentColor.B:X2}";
        var homeText = preferences.TextColor switch { "Cyan" => "#67e8f9", "Vert" => "#86efac", "Gris clair" => "#d1d5db", _ => "#ffffff" };
        html = html.Replace("#3a101e", palette.Item1).Replace("#17131b", palette.Item2)
            .Replace("#0d0e14", palette.Item3).Replace("#ff3655", accentHex)
            .Replace("#ff1744", accentHex).Replace("#55303b", accentHex)
            .Replace("color:#fff", "color:" + homeText)
            .Replace("font-family:Segoe UI,Arial", "font-family:'" + preferences.TextFont.Replace("'", "") + "',Arial")
            .Replace("font-size:17px", "font-size:" + (preferences.TextSize + 8) + "px");

        if (!string.IsNullOrWhiteSpace(preferences.HomeBackgroundPath) && File.Exists(preferences.HomeBackgroundPath))
        {
            try
            {
                var ext = Path.GetExtension(preferences.HomeBackgroundPath).ToLowerInvariant();
                var mime = ext switch { ".png" => "image/png", ".webp" => "image/webp", ".gif" => "image/gif", ".bmp" => "image/bmp", _ => "image/jpeg" };
                var data = Convert.ToBase64String(File.ReadAllBytes(preferences.HomeBackgroundPath));
                var customCss = $"background:linear-gradient(rgba(8,8,14,.62),rgba(8,8,14,.72)),url('data:{mime};base64,{data}') center center / cover fixed no-repeat;";
                html = html.Replace("background:radial-gradient(ellipse at 50% 20%," + palette.Item1 + " 0," + palette.Item2 + " 45%," + palette.Item3 + " 100%);", customCss);
            }
            catch { /* En cas d'image illisible, conserver le fond de couleur sélectionné. */ }
        }
        return html;
    }

    private void ShowMessage(string message) => MessageBox.Show(message, "CYBER X", MessageBoxButtons.OK, MessageBoxIcon.Information);


    private sealed class BrowserPreferences
    {
        public string SearchEngine { get; set; } = "Google";
        public string InterfaceTheme { get; set; } = "Sombre";
        public string HomeBackground { get; set; } = "Rouge néon";
        public string HomeBackgroundPath { get; set; } = "";
        public string TextFont { get; set; } = "Segoe UI";
        public int TextSize { get; set; } = 9;
        public string TextColor { get; set; } = "Automatique";
        public bool BoldText { get; set; }
        public int TabWidth { get; set; } = 184;
        public bool ShowSidebar { get; set; } = true;
        public bool ClearHistoryOnExit { get; set; }
        public bool AskBeforeDownloads { get; set; } = true;
        public bool RestoreLastSession { get; set; }
    }

    private sealed class SettingsDialog : Form
    {
        public BrowserPreferences Result { get; private set; }
        private readonly BrowserPreferences current;
        private readonly ComboBox search = Combo("Google", "Bing", "DuckDuckGo", "Brave Search", "Qwant");
        private readonly ComboBox theme = Combo("Sombre", "Noir profond", "Clair");
        private readonly ComboBox background = Combo("Rouge néon", "Bleu cyber", "Violet", "Océan", "Forêt", "Noir minimal");
        private readonly TextBox backgroundImagePath = new() { Width = 430, ReadOnly = true };
        private readonly ComboBox font = Combo("Segoe UI", "Arial", "Calibri", "Consolas", "Trebuchet MS", "Verdana");
        private readonly ComboBox size = Combo("8", "9", "10", "11", "12", "13", "14");
        private readonly ComboBox textColor = Combo("Automatique", "Blanc", "Gris clair", "Cyan", "Vert");
        private readonly CheckBox boldText = new() { Text = "Utiliser du texte en gras", AutoSize = true };
        private readonly ComboBox tabWidth = Combo("140", "160", "184", "200", "220", "240");
        private readonly CheckBox clearHistory = new() { Text = "Effacer l'historique à la fermeture", AutoSize = true };
        private readonly CheckBox askDownloads = new() { Text = "Demander où enregistrer chaque téléchargement", AutoSize = true };

        public SettingsDialog(BrowserPreferences preferences)
        {
            current = preferences;
            Result = Copy(preferences);
            Text = "CYBER X • Personnalisation";
            var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
            Size = new Size(Math.Min(900, Math.Max(560, work.Width - 70)), Math.Min(700, Math.Max(450, work.Height - 70)));
            MinimumSize = new Size(540, 430); StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(17, 17, 24); ForeColor = Color.White; Font = new Font("Segoe UI", 9F);
            Build();
        }

        private void Build()
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 3, ColumnCount = 1, BackColor = Color.FromArgb(17, 17, 24) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
            Controls.Add(layout);
            var header = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(29, 20, 29) };
            header.Controls.Add(new Label { Text = "PERSONNALISATION CYBER X", Font = new Font("Segoe UI", 18, FontStyle.Bold), ForeColor = Color.FromArgb(255, 55, 75), Location = new Point(22, 10), AutoSize = true });
            header.Controls.Add(new Label { Text = "Chaque réglage est classé par catégorie et sauvegardé sur cet ordinateur.", ForeColor = Color.Silver, Location = new Point(25, 47), AutoSize = true });
            layout.Controls.Add(header, 0, 0);

            var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 6) };
            layout.Controls.Add(tabs, 0, 1);
            var bgPage = Page(tabs, "Arrière-plan");
            AddHeading(bgPage, "FOND DE LA PAGE D'ACCUEIL", 24, 24);
            AddField(bgPage, "Style du fond (définit aussi la couleur des logos)", background, 24, 62);
            AddHeading(bgPage, "IMAGE PERSONNELLE", 24, 132);
            backgroundImagePath.Location = new Point(24, 168);
            bgPage.Controls.Add(backgroundImagePath);
            var browseImage = new Button { Text = "Importer une image…", Location = new Point(465, 166), Size = new Size(145, 30), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            browseImage.Click += (_, _) =>
            {
                using var picker = new OpenFileDialog { Title = "Choisir l'image d'arrière-plan", Filter = "Images|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif", CheckFileExists = true };
                if (picker.ShowDialog(this) == DialogResult.OK) backgroundImagePath.Text = picker.FileName;
            };
            bgPage.Controls.Add(browseImage);
            var removeImage = new Button { Text = "Retirer", Location = new Point(620, 166), Size = new Size(80, 30), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            removeImage.Click += (_, _) => backgroundImagePath.Clear();
            bgPage.Controls.Add(removeImage);
            AddHint(bgPage, "L'image importée est copiée dans le profil CYBER X et remplace le fond prédéfini de la page d'accueil. Une couche sombre conserve la lisibilité.", 24, 214);

            var textPage = Page(tabs, "Texte");
            AddHeading(textPage, "POLICE ET LISIBILITÉ", 24, 24);
            AddField(textPage, "Police d'écriture", font, 24, 62);
            AddField(textPage, "Taille du texte", size, 24, 132);
            AddField(textPage, "Couleur du texte", textColor, 24, 202);
            boldText.Location = new Point(24, 278); textPage.Controls.Add(boldText);
            AddHint(textPage, "La police, la taille, la couleur et le gras s'appliquent aux éléments de l'interface CYBER X.", 24, 310);

            var uiPage = Page(tabs, "Interface");
            AddHeading(uiPage, "APPARENCE GÉNÉRALE", 24, 24);
            AddField(uiPage, "Thème des menus", theme, 24, 62);
            AddField(uiPage, "Largeur des onglets (pixels)", tabWidth, 24, 132);
            AddHint(uiPage, "Utilise le bouton situé juste sous les onglets pour masquer ou réafficher la barre latérale.", 24, 208);
            AddHint(uiPage, "La couleur des deux logos CYBER X est automatiquement liée au style du fond choisi dans Arrière-plan.", 24, 254);

            var navPage = Page(tabs, "Navigation");
            AddHeading(navPage, "RECHERCHE ET NAVIGATION", 24, 24);
            AddField(navPage, "Moteur de recherche", search, 24, 62);
            AddHint(navPage, "Utilisé lorsque tu saisis une recherche au lieu d'une adresse web.", 24, 112);

            var privacyPage = Page(tabs, "Confidentialité");
            AddHeading(privacyPage, "HISTORIQUE ET TÉLÉCHARGEMENTS", 24, 24);
            clearHistory.Location = new Point(24, 66); privacyPage.Controls.Add(clearHistory);
            askDownloads.Location = new Point(24, 102); privacyPage.Controls.Add(askDownloads);
            AddHint(privacyPage, "Le mode privé reste séparé du profil normal. Les téléchargements sont enregistrés dans le dossier choisi.", 24, 150);

            var updatePage = Page(tabs, "Mises à jour");
            AddHeading(updatePage, "MISES À JOUR DE CYBER X", 24, 24);
            updatePage.Controls.Add(new Label { Text = $"Version installée : {UpdateManager.CurrentVersion.ToString(3)}", ForeColor = Color.Gainsboro, Location = new Point(24, 66), AutoSize = true });
            var checkUpdates = new Button { Text = "Rechercher une mise à jour", Location = new Point(24, 104), Size = new Size(230, 38), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            checkUpdates.Click += (_, _) => { Tag = "CHECK_UPDATES"; DialogResult = DialogResult.Ignore; Close(); };
            updatePage.Controls.Add(checkUpdates);

            AddHeading(updatePage, "VERSIONS PRÉCÉDENTES", 24, 190);
            AddHint(updatePage, "CYBER X conservera les trois dernières versions installées. Tu pourras revenir à la version précédente ou à celle d'avant.", 24, 226);
            var rollback = new Button { Text = "Gérer les versions et restaurer", Location = new Point(24, 276), Size = new Size(260, 38), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            rollback.Click += (_, _) => { Tag = "ROLLBACK"; DialogResult = DialogResult.Ignore; Close(); };
            updatePage.Controls.Add(rollback);


            var installedRuntime = WebView2RuntimeManager.GetInstalledVersion();
            updatePage.Controls.Add(new Label { Text = $"Version installée : {(installedRuntime?.ToString() ?? "Non détectée")}", ForeColor = Color.Gainsboro, Location = new Point(24, 380), AutoSize = true });
            var runtimeLatestLabel = new Label { Text = "Dernière version : vérification à la demande", ForeColor = Color.Gainsboro, Location = new Point(24, 406), AutoSize = true, Name = "runtimeLatestLabel" };
            updatePage.Controls.Add(runtimeLatestLabel);
            var runtimeStatus = new Label { Text = "", ForeColor = Color.Silver, Location = new Point(24, 432), Size = new Size(650, 38), Name = "runtimeStatus" };
            updatePage.Controls.Add(runtimeStatus);
            var checkRuntime = new Button { Text = "Rechercher une mise à jour du moteur", Location = new Point(24, 474), Size = new Size(300, 38), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            checkRuntime.Click += async (_, _) =>
            {
                checkRuntime.Enabled = false;
                runtimeStatus.Text = "Recherche de la dernière version stable de Microsoft WebView2…";
                try
                {
                    var latest = await WebView2RuntimeManager.GetLatestStableVersionAsync();
                    var installed = WebView2RuntimeManager.GetInstalledVersion();
                    runtimeLatestLabel.Text = $"Dernière version : {latest}";
                    if (installed is null || installed < latest)
                    {
                        runtimeStatus.Text = installed is null
                            ? "Le moteur n'est pas installé. L'installation officielle est nécessaire."
                            : "Une mise à jour est disponible.";
                        if (MessageBox.Show(this, "Une installation ou mise à jour officielle de Microsoft WebView2 va démarrer. Cela ne modifiera pas la version de CYBER X. Continuer ?", "Mise à jour WebView2", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                        {
                            Tag = "UPDATE_WEBVIEW2";
                            DialogResult = DialogResult.Ignore;
                            Close();
                        }
                    }
                    else
                    {
                        runtimeStatus.Text = "Le moteur WebView2 est à jour.";
                        checkRuntime.Text = "Vérifier à nouveau";
                    }
                }
                catch (Exception ex)
                {
                    runtimeStatus.Text = "Impossible de vérifier la dernière version : " + ex.Message;
                }
                finally { checkRuntime.Enabled = true; }
            };
            updatePage.Controls.Add(checkRuntime);
            AddHeading(updatePage, "MISES À JOUR DU MOTEUR WEBVIEW2", 24, 342);

            var accountPage = Page(tabs, "Compte");
            AddHeading(accountPage, "SERVICES ET COMPTE GOOGLE", 24, 24);
            AddHint(accountPage, "La connexion Google ouvre le site officiel dans un onglet. La synchronisation des favoris, mots de passe et paramètres n'est pas encore intégrée.", 24, 62);
            var google = new Button { Text = "Ouvrir la connexion Google", Location = new Point(24, 118), Size = new Size(230, 38), BackColor = Color.FromArgb(54, 54, 68), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            google.Click += (_, _) => { Tag = "GOOGLE_LOGIN"; DialogResult = DialogResult.OK; Close(); };
            accountPage.Controls.Add(google);

            search.SelectedItem = current.SearchEngine;
            theme.SelectedItem = current.InterfaceTheme; background.SelectedItem = current.HomeBackground; backgroundImagePath.Text = current.HomeBackgroundPath;
            font.SelectedItem = current.TextFont; size.SelectedItem = current.TextSize.ToString();
            textColor.SelectedItem = current.TextColor; boldText.Checked = current.BoldText;
            tabWidth.SelectedItem = current.TabWidth.ToString();
            clearHistory.Checked = current.ClearHistoryOnExit; askDownloads.Checked = current.AskBeforeDownloads;

            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(10), BackColor = Color.FromArgb(23, 23, 31) };
            var save = new Button { Text = "Enregistrer les personnalisations", Width = 220, Height = 36, BackColor = Color.FromArgb(255, 55, 75), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            var cancel = new Button { Text = "Annuler", Width = 100, Height = 36, DialogResult = DialogResult.Cancel };
            save.Click += (_, _) =>
            {
                Result = new BrowserPreferences { SearchEngine = Pick(search, "Google"), InterfaceTheme = Pick(theme, "Sombre"), HomeBackground = Pick(background, "Rouge néon"), HomeBackgroundPath = backgroundImagePath.Text.Trim(), TextFont = Pick(font, "Segoe UI"), TextSize = int.TryParse(Pick(size, "9"), out var fs) ? fs : 9, TextColor = Pick(textColor, "Automatique"), BoldText = boldText.Checked, TabWidth = int.TryParse(Pick(tabWidth, "184"), out var tw) ? tw : 184, ShowSidebar = current.ShowSidebar, ClearHistoryOnExit = clearHistory.Checked, AskBeforeDownloads = askDownloads.Checked, RestoreLastSession = current.RestoreLastSession };
                DialogResult = DialogResult.OK; Close();
            };
            footer.Controls.Add(save); footer.Controls.Add(cancel); layout.Controls.Add(footer, 0, 2);
            AcceptButton = save; CancelButton = cancel;
        }

        private static BrowserPreferences Copy(BrowserPreferences p) => new() { SearchEngine = p.SearchEngine, InterfaceTheme = p.InterfaceTheme, HomeBackground = p.HomeBackground, HomeBackgroundPath = p.HomeBackgroundPath, TextFont = p.TextFont, TextSize = p.TextSize, TextColor = p.TextColor, BoldText = p.BoldText, TabWidth = p.TabWidth, ShowSidebar = p.ShowSidebar, ClearHistoryOnExit = p.ClearHistoryOnExit, AskBeforeDownloads = p.AskBeforeDownloads, RestoreLastSession = p.RestoreLastSession };
        private static ComboBox Combo(params string[] values) { var c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 }; c.Items.AddRange(values.Cast<object>().ToArray()); return c; }
        private static TabPage Page(TabControl tabs, string name) { var p = new TabPage(name) { BackColor = Color.FromArgb(24, 24, 33), ForeColor = Color.White, AutoScroll = true, AutoScrollMargin = new Size(18, 18) }; tabs.TabPages.Add(p); return p; }
        private static string Pick(ComboBox c, string fallback) => c.SelectedItem?.ToString() ?? fallback;
        private static void AddHeading(Control p, string text, int x, int y) => p.Controls.Add(new Label { Text = text, ForeColor = Color.FromArgb(255, 95, 115), Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(x, y), AutoSize = true });
        private static void AddField(Control p, string label, Control input, int x, int y) { p.Controls.Add(new Label { Text = label, ForeColor = Color.Gainsboro, Location = new Point(x, y), AutoSize = true }); input.Location = new Point(x, y + 24); p.Controls.Add(input); }
        private static void AddHint(Control p, string text, int x, int y) => p.Controls.Add(new Label { Text = text, ForeColor = Color.Silver, Location = new Point(x, y), Size = new Size(650, 46) });
    }


    private sealed class UpdateProgressDialog : Form
    {
        private readonly ProgressBar bar = new() { Dock = DockStyle.Top, Minimum = 0, Maximum = 100, Height = 24 };
        private readonly Label label = new() { Dock = DockStyle.Top, Height = 34, Text = "Téléchargement de la mise à jour…", TextAlign = ContentAlignment.MiddleLeft };
        public UpdateProgressDialog()
        {
            Text = "CYBER X • Mise à jour"; Size = new Size(440, 130);
            FormBorderStyle = FormBorderStyle.FixedDialog; StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false; MinimizeBox = false; BackColor = Color.FromArgb(25, 25, 33); ForeColor = Color.White;
            Padding = new Padding(18); Controls.Add(bar); Controls.Add(label);
        }
        public void SetProgress(int value)
        {
            if (IsDisposed) return;
            bar.Value = Math.Clamp(value, 0, 100);
            label.Text = $"Téléchargement : {bar.Value}%";
            Application.DoEvents();
        }
    }

    private sealed class RollbackDialog : Form
    {
        private readonly ListBox list = new() { Dock = DockStyle.Fill, BackColor = Color.FromArgb(35, 35, 44), ForeColor = Color.White };
        private readonly List<(string Folder, string Version, DateTime Date)> backups;
        public string? SelectedFolder => list.SelectedIndex >= 0 ? backups[list.SelectedIndex].Folder : null;
        public RollbackDialog(List<(string Folder, string Version, DateTime Date)> items)
        {
            backups = items;
            Text = "CYBER X • Restaurer une version"; Size = new Size(620, 360);
            MinimumSize = new Size(500, 280); StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(25, 25, 33); ForeColor = Color.White;
            foreach (var item in backups) list.Items.Add($"{item.Version}   —   sauvegarde du {item.Date:g}");
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            Controls.Add(list);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var restore = new Button { Text = "Restaurer", Width = 110, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Annuler", Width = 100, DialogResult = DialogResult.Cancel };
            footer.Controls.Add(cancel); footer.Controls.Add(restore); Controls.Add(footer);
            AcceptButton = restore; CancelButton = cancel;
        }
    }

    private sealed class FavoritesDialog : Form
    {
        private readonly ListBox list = new();
        public int SelectedIndex => list.SelectedIndex;
        public int DeleteIndex { get; private set; } = -1;
        public FavoritesDialog(List<Favorite> favorites)
        {
            Text = "CYBER X • Favoris";
            var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
            Size = new Size(Math.Min(760, Math.Max(460, work.Width - 60)), Math.Min(500, Math.Max(340, work.Height - 60)));
            MinimumSize = new Size(440, 320);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(25,25,33);
            ForeColor = Color.White;
            list.Dock = DockStyle.Fill;
            list.BackColor = Color.FromArgb(35,35,44);
            list.ForeColor = Color.White;
            foreach (var f in favorites) list.Items.Add($"{f.Name}   —   {f.Url}");
            Controls.Add(list);
            var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 54, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = "Fermer", Width = 90, DialogResult = DialogResult.Cancel };
            var open = new Button { Text = "Ouvrir", Width = 90, DialogResult = DialogResult.OK };
            var remove = new Button { Text = "Supprimer le favori sélectionné", Width = 220 };
            remove.Click += (_, _) =>
            {
                if (list.SelectedIndex < 0) { MessageBox.Show(this, "Sélectionne d'abord un favori."); return; }
                DeleteIndex = list.SelectedIndex;
                DialogResult = DialogResult.Abort;
                Close();
            };
            footer.Controls.Add(close); footer.Controls.Add(open); footer.Controls.Add(remove);
            Controls.Add(footer);
            list.DoubleClick += (_, _) => { if (list.SelectedIndex >= 0) { DialogResult = DialogResult.OK; Close(); } };
            AcceptButton = open; CancelButton = close;
        }
    }

    private sealed class ExtensionManagerDialog : Form
    {
        private readonly CoreWebView2Profile profile;
        private readonly string extensionRoot;
        private readonly ListBox list = new()
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(35, 35, 44),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        private IReadOnlyList<CoreWebView2BrowserExtension> extensions = Array.Empty<CoreWebView2BrowserExtension>();

        public ExtensionManagerDialog(CoreWebView2Profile profile, string extensionRoot)
        {
            this.profile = profile;
            this.extensionRoot = extensionRoot;
            Directory.CreateDirectory(extensionRoot);
            Text = "CYBER X • Extensions";
            Size = new Size(680, 430);
            MinimumSize = new Size(540, 340);
            StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(25, 25, 33);
            ForeColor = Color.White;

            var heading = new Label
            {
                Text = "EXTENSIONS DU NAVIGATEUR",
                Dock = DockStyle.Top,
                Height = 42,
                Padding = new Padding(14, 12, 0, 0),
                ForeColor = Color.FromArgb(255, 95, 115),
                Font = new Font("Segoe UI", 10, FontStyle.Bold)
            };
            var note = new Label
            {
                Text = "WebView2 accepte les extensions Chromium décompressées contenant manifest.json. Les extensions du Chrome Web Store ne s'installent pas directement depuis la boutique.",
                Dock = DockStyle.Top,
                Height = 58,
                Padding = new Padding(14, 5, 14, 5),
                ForeColor = Color.Silver
            };
            Controls.Add(list);
            Controls.Add(note);
            Controls.Add(heading);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 54,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(8),
                BackColor = Color.FromArgb(23, 23, 31)
            };
            var install = new Button { Text = "Installer depuis un dossier…", Width = 190, Height = 34 };
            var webStore = new Button { Text = "Chrome Web Store", Width = 145, Height = 34 };
            var toggle = new Button { Text = "Activer / désactiver", Width = 145, Height = 34 };
            var remove = new Button { Text = "Désinstaller", Width = 100, Height = 34 };
            install.Click += async (_, _) => await InstallExtensionAsync();
            webStore.Click += (_, _) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://chromewebstore.google.com/",
                UseShellExecute = true
            });
            toggle.Click += async (_, _) => await ToggleSelectedAsync();
            remove.Click += async (_, _) => await RemoveSelectedAsync();
            footer.Controls.AddRange(new Control[] { install, webStore, toggle, remove });
            Controls.Add(footer);
            Shown += async (_, _) => await RefreshExtensionsAsync();
        }

        private async Task RefreshExtensionsAsync()
        {
            try
            {
                extensions = await profile.GetBrowserExtensionsAsync();
                list.Items.Clear();
                foreach (var extension in extensions)
                    list.Items.Add($"{(extension.IsEnabled ? "● Activée" : "○ Désactivée")}   {extension.Name}   ({extension.Id})");
                if (list.Items.Count == 0) list.Items.Add("Aucune extension installée.");
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Extensions", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private async Task InstallExtensionAsync()
        {
            using var picker = new FolderBrowserDialog { Description = "Choisis le dossier décompressé de l'extension (il doit contenir manifest.json)." };
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            var manifestPath = Path.Combine(picker.SelectedPath, "manifest.json");
            if (!File.Exists(manifestPath))
            {
                MessageBox.Show(this, "Le dossier choisi ne contient pas manifest.json.", "Extension invalide",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath));
                var name = manifest.RootElement.TryGetProperty("name", out var n) ? n.GetString() : null;
                if (string.IsNullOrWhiteSpace(name))
                    throw new InvalidDataException("Le manifeste ne contient pas de nom d'extension.");

                var installed = await profile.AddBrowserExtensionAsync(picker.SelectedPath);
                MessageBox.Show(this, $"Extension installée : {installed.Name}", "CYBER X",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                await RefreshExtensionsAsync();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Impossible d'installer cette extension. Vérifie sa compatibilité WebView2.\n\n" + ex.Message,
                    "Installation échouée", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task ToggleSelectedAsync()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= extensions.Count) return;
            try
            {
                var extension = extensions[list.SelectedIndex];
                await extension.EnableAsync(!extension.IsEnabled);
                await RefreshExtensionsAsync();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Extensions", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }

        private async Task RemoveSelectedAsync()
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= extensions.Count) return;
            var extension = extensions[list.SelectedIndex];
            if (MessageBox.Show(this, $"Désinstaller « {extension.Name} » ?", "Confirmer",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            try
            {
                await extension.RemoveAsync();
                await RefreshExtensionsAsync();
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, "Extensions", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        }
    }

    private sealed class BrowserTab(WebView2 view, bool isPrivate)
    {
        public WebView2 View { get; } = view;
        public bool IsPrivate { get; } = isPrivate;
        public bool IsClosed { get; set; }
        public bool IsHome { get; set; }
        public Panel Chip { get; set; } = null!;
        public Label TitleLabel { get; set; } = null!;
    }

    private sealed record Favorite(string Name, string Url);
    private sealed record HistoryEntry(DateTime Date, string Title, string Url);

    private sealed class FavoriteDialog : Form
    {
        private readonly TextBox nameBox = new();
        public string FavoriteName => nameBox.Text.Trim();
        public FavoriteDialog(string name, string url)
        {
            Text = "Ajouter un favori"; Size = new Size(480, 190); StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(25,25,33); ForeColor = Color.White; FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false;
            Controls.Add(new Label { Text = "Nom du favori", Left = 18, Top = 18, Width = 420 });
            nameBox.SetBounds(18, 45, 425, 30); nameBox.Text = name; Controls.Add(nameBox);
            Controls.Add(new Label { Text = url, Left = 18, Top = 80, Width = 425, Height = 22, AutoEllipsis = true, ForeColor = Color.Silver });
            var ok = new Button { Text = "Enregistrer", Left = 270, Top = 112, Width = 90, DialogResult = DialogResult.OK };
            var cancel = new Button { Text = "Annuler", Left = 365, Top = 112, Width = 78, DialogResult = DialogResult.Cancel };
            Controls.Add(ok); Controls.Add(cancel); AcceptButton = ok; CancelButton = cancel;
        }
    }

    private sealed class ListDialog : Form
    {
        private readonly ListBox list = new();
        public int SelectedIndex => list.SelectedIndex;
        public bool ClearRequested { get; private set; }
        public ListDialog(string title, List<string> items, bool openSelected, bool canClear = false)
        {
            Text = title;
            var work = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1366, 768);
            Size = new Size(Math.Min(850, Math.Max(460, work.Width - 60)), Math.Min(560, Math.Max(340, work.Height - 60)));
            MinimumSize = new Size(440, 320); StartPosition = FormStartPosition.CenterParent;
            BackColor = Color.FromArgb(25,25,33); ForeColor = Color.White;
            list.Dock = DockStyle.Fill; list.BackColor = Color.FromArgb(35,35,44); list.ForeColor = Color.White;
            list.Items.AddRange(items.Cast<object>().ToArray()); Controls.Add(list);
            var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(8) };
            var close = new Button { Text = "Fermer", Width = 90, DialogResult = DialogResult.Cancel };
            bottom.Controls.Add(close);
            if (canClear)
            {
                var clear = new Button { Text = "Effacer l'historique", Width = 145 };
                clear.Click += (_, _) => { ClearRequested = true; DialogResult = DialogResult.OK; Close(); };
                bottom.Controls.Add(clear);
            }
            var open = new Button { Text = "Ouvrir", Width = 90, DialogResult = DialogResult.OK };
            bottom.Controls.Add(open);
            Controls.Add(bottom);
            list.DoubleClick += (_, _) => { if (openSelected) { DialogResult = DialogResult.OK; Close(); } };
            AcceptButton = open; CancelButton = close;
        }
    }
}
