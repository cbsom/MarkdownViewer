using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MarkdownViewer
{
    public partial class frmMain : Form
    {
        #region private variables
        private readonly WebView2 _browser;
        private readonly PageController _pageController;
        private readonly WebView2Bridge _webBridge;
        private readonly Keys[] _keysWeHandle = new Keys[] { Keys.Escape, Keys.F3, Keys.F, Keys.S };
        private const string VirtualHostName = "markdownviewer.local";
        private const string DocumentHostName = "markdown-document.local";
        private bool _isLoadingAppShell;
        #endregion

        #region constructors
        internal frmMain()
        {
            InitializeComponent();
            this._pageController = new PageController();
            this._webBridge = new WebView2Bridge(this._pageController);
            this._browser = new WebView2 { Dock = DockStyle.Fill };
            this.DragEnter += this._browser_DragEnter;
            this.DragDrop += this._browser_DragDrop;
            this.Controls.Add(this._browser);
            this.Shown += this.frmMain_Shown;
        }
        #endregion

        #region event handlers
        private async void frmMain_Shown(object sender, EventArgs e)
        {
            this.Shown -= this.frmMain_Shown;
            await this.InitializeBrowserAsync();
        }

        private void frmMain_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!this._pageController.CheckForChanges())
            {
                e.Cancel = true;
            }
        }

        private async void txtFind_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab || e.KeyCode == Keys.Enter && !string.IsNullOrEmpty(this.txtFind.Text))
            {
                this.NextMatch();
                e.SuppressKeyPress = true;
                return;
            }
            if ((!this._keysWeHandle.Contains(e.KeyCode)) || (e.KeyCode == Keys.F && !e.Control))
            {
                return;
            }

            var response = await this.EvaluateScriptAsync("window.getSelection().toString()");
            var searchText = JsonSerializer.Deserialize<string>(response);
            this.DoKeyUp(e.KeyCode, e.Control, e.Shift, e.Alt, searchText);
        }

        private void _browser_NavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            this._isLoadingAppShell = false;
            if (e.IsSuccess)
            {
                this.FocusOnBrowser();
            }
        }

        private void _browser_NavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
            {
                e.Cancel = true;
                return;
            }

            if (string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase) ||
                WebViewSecurity.IsTrustedOrigin(uri, VirtualHostName) ||
                this._isLoadingAppShell && uri.Scheme.Equals("data", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            e.Cancel = true;
            if (WebViewSecurity.IsTrustedOrigin(uri, DocumentHostName))
            {
                this.OpenDocumentUri(uri);
                return;
            }

            this.OpenExternalUri(uri);
        }

        private void _browser_WebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            var isInitialShell = string.Equals(e.Source, "about:blank", StringComparison.OrdinalIgnoreCase);
            if (!isInitialShell &&
                (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source) ||
                 !WebViewSecurity.IsTrustedOrigin(source, VirtualHostName)))
            {
                return;
            }

            var response = this._webBridge.Dispatch(e.WebMessageAsJson);
            this._browser.CoreWebView2.PostWebMessageAsJson(response);
        }

        private void _browser_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri))
            {
                this.OpenExternalUri(uri);
            }
        }

        private void _browser_DragEnter(object sender, DragEventArgs e)
        {
            e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        }

        private void _browser_DragDrop(object sender, DragEventArgs e)
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is not string[] files ||
                files.Length == 0 ||
                !this._pageController.CheckForChanges())
            {
                return;
            }

            var file = files.FirstOrDefault(File.Exists);
            if (file != null)
            {
                Program.ChangeFile(file);
            }
        }

        private void txtFind_TextChanged(object sender, EventArgs e)
        {
            this.StopFinding(false);
            if (!string.IsNullOrEmpty(this.txtFind.Text))
            {
                this.RunJavscript(this.GetFindScript(false));
            }
        }

        private void btnNextSearch_Click(object sender, EventArgs e)
        {
            this.NextMatch();
        }
        #endregion

        #region private functions
        private async Task InitializeBrowserAsync()
        {
            try
            {
                var userDataDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "MarkdownViewer",
                    "WebView2");
                Directory.CreateDirectory(userDataDirectory);
                var environment = await CoreWebView2Environment.CreateAsync(userDataFolder: userDataDirectory);
                await this._browser.EnsureCoreWebView2Async(environment);

                this._browser.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = false;
                this._browser.CoreWebView2.Settings.AreHostObjectsAllowed = false;
                this._browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
                this._browser.CoreWebView2.WebMessageReceived += this._browser_WebMessageReceived;
                this._browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    VirtualHostName,
                    Program.ResourcesDirectory,
                    CoreWebView2HostResourceAccessKind.Allow);
                this.UpdateDocumentHostMapping();
                this._browser.CoreWebView2.NavigationStarting += this._browser_NavigationStarting;
                this._browser.CoreWebView2.NavigationCompleted += this._browser_NavigationCompleted;
                this._browser.CoreWebView2.NewWindowRequested += this._browser_NewWindowRequested;

                var template = Program.GetHtmlTemplate().Replace(
                    "<head>",
                    "<head>\n    <base href=\"https://" + VirtualHostName + "/\" />",
                    StringComparison.OrdinalIgnoreCase);
                this._isLoadingAppShell = true;
                this._browser.NavigateToString(template);
            }
            catch (Exception ex)
            {
                this._isLoadingAppShell = false;
                MessageBox.Show(this, "The embedded browser could not be initialized.\n\n" + ex.Message,
                    "Markdown Viewer", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void FocusOnBrowser()
        {
            this._browser.Focus();
        }

        private void CloseFindingPanel()
        {
            this.StopFinding(true);
            this.pnlFind.Visible = false;
            this.FocusOnBrowser();
        }

        private void StopFinding(bool clearSelection)
        {
            if (clearSelection)
            {
                this.RunJavscript("window.getSelection().removeAllRanges();");
            }
        }

        private void NextMatch()
        {
            if (!this.pnlFind.Visible)
            {
                this.ToggleFind();
            }
            this.RunJavscript(this.GetFindScript(true));
        }

        private string GetFindScript(bool next)
        {
            return "window.find(" + JsonSerializer.Serialize(this.txtFind.Text) +
                ", false, false, true, false, false, false);";
        }

        private void OpenDocumentUri(Uri uri)
        {
            if (string.IsNullOrEmpty(Program.MarkdownPath))
            {
                return;
            }

            if (!DocumentFile.TryResolveRelativePath(Program.MarkdownPath, uri, out var filePath) ||
                !File.Exists(filePath))
            {
                return;
            }

            this.OpenLocalFile(filePath);
        }

        private void OpenLocalFile(string filePath)
        {
            var extension = Path.GetExtension(filePath);
            var isMarkdown = extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".txt", StringComparison.OrdinalIgnoreCase);
            var isSafeViewerFile = new[] { ".pdf", ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp" }
                .Contains(extension, StringComparer.OrdinalIgnoreCase);
            if ((!isMarkdown && !isSafeViewerFile) || !this._pageController.CheckForChanges())
            {
                return;
            }

            if (isMarkdown)
            {
                Program.ChangeFile(filePath);
            }
            else
            {
                Process.Start(new ProcessStartInfo(filePath) { UseShellExecute = true });
            }
        }

        private void OpenExternalUri(Uri uri)
        {
            if (uri.IsFile)
            {
                if (DocumentFile.TryResolveDocumentPath(Program.MarkdownPath, uri.LocalPath, out var filePath) &&
                    File.Exists(filePath))
                {
                    this.OpenLocalFile(filePath);
                }
                return;
            }

            if (uri.Scheme != Uri.UriSchemeHttp &&
                uri.Scheme != Uri.UriSchemeHttps &&
                uri.Scheme != Uri.UriSchemeMailto)
            {
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The link could not be opened.\n\n" + ex.Message,
                    "Markdown Viewer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        #endregion

        #region public/internal functions
        internal void UpdateDocumentHostMapping()
        {
            if (this._browser.CoreWebView2 == null)
            {
                return;
            }

            this._browser.CoreWebView2.ClearVirtualHostNameToFolderMapping(DocumentHostName);
            var directory = string.IsNullOrEmpty(Program.MarkdownPath)
                ? string.Empty
                : Path.GetDirectoryName(Program.MarkdownPath);
            if (!string.IsNullOrEmpty(directory) && Directory.Exists(directory))
            {
                this._browser.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    DocumentHostName,
                    directory,
                    CoreWebView2HostResourceAccessKind.Allow);
            }
        }

        internal void RunJavscript(string script)
        {
            if (this._browser.CoreWebView2 == null)
            {
                return;
            }
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => this.RunJavscript(script)));
                return;
            }

            _ = this._browser.CoreWebView2.ExecuteScriptAsync(script);
        }

        internal async Task<string> EvaluateScriptAsync(string script)
        {
            if (this._browser.CoreWebView2 == null)
            {
                return "null";
            }
            return await this._browser.CoreWebView2.ExecuteScriptAsync(script);
        }

        internal void ToggleFind()
        {
            if (this.pnlFind.Visible)
            {
                this.CloseFindingPanel();
            }
            else
            {
                this.pnlFind.Visible = true;
                this.pnlFind.Focus();
                this.txtFind.Focus();

                if (!string.IsNullOrEmpty(this.txtFind.Text))
                {
                    this.RunJavscript(this.GetFindScript(false));
                    this.txtFind.SelectAll();
                }
            }
        }

        internal void ShowDevTools()
        {
            this._browser.CoreWebView2?.OpenDevToolsWindow();
        }

        internal async void PrintToPdf(string path)
        {
            if (this._browser.CoreWebView2 == null)
            {
                return;
            }

            var directory = Path.GetDirectoryName(path);
            var temporaryPath = Path.Combine(
                string.IsNullOrEmpty(directory) ? Environment.CurrentDirectory : directory,
                "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp.pdf");

            try
            {
                var settings = this._browser.CoreWebView2.Environment.CreatePrintSettings();
                settings.ShouldPrintBackgrounds = true;
                settings.ShouldPrintHeaderAndFooter = true;
                var success = await this._browser.CoreWebView2.PrintToPdfAsync(temporaryPath, settings);
                Exception replaceException = null;
                if (success && DocumentFile.TryReplaceAtomically(temporaryPath, path, out replaceException))
                {
                    this.RunJavscript("window.markdownViewer.showAlert(" +
                        JsonSerializer.Serialize(path + "\nhas been successfully created.") +
                        ",'success',0);");
                }
                else
                {
                    var reason = success ? "\n\n" + replaceException.Message : string.Empty;
                    MessageBox.Show(this, "The PDF could not be created." + reason, "Markdown Viewer",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The PDF could not be created.\n\n" + ex.Message,
                    "Markdown Viewer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                {
                    File.Delete(temporaryPath);
                }
            }
        }

        internal void DoKeyUp(Keys keyCode, bool control, bool shift, bool alt, string selectedText)
        {
            if ((!this._keysWeHandle.Contains(keyCode)))
            {
                return;
            }
            switch (keyCode)
            {
                case Keys.F3:
                    this.btnNextSearch.PerformClick();
                    break;
                case Keys.Escape:
                    this.CloseFindingPanel();
                    break;
                case Keys.F:
                    if (control)
                    {
                        if (!string.IsNullOrEmpty(selectedText))
                        {
                            this.txtFind.Text = selectedText;
                        }

                        if (this.pnlFind.Visible)
                        {
                            this.txtFind.Focus();
                        }
                        else
                        {
                            this.ToggleFind();
                        }
                    }
                    break;
                case Keys.S:
                    if (control && (this._pageController.SaveMarkdown() || this._pageController.SaveAsMarkdown()))
                    {
                        this.RunJavscript("window.markdownViewer.showAlert('Your changes have been successfully saved.','success',2);");
                    }
                    break;
            }
        }
        #endregion
    }
}
