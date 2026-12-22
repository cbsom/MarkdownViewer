using Ganss.Xss;
using Markdig;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Forms;

namespace MarkdownViewer
{
    /// <summary>
    /// This class is accessed from the "client-side" javascript code as the "controller" class.
    /// </summary>
    public class PageController
    {
        public string MarkdownPath { get { return Program.MarkdownPath; } }

        public string MarkdownFileName { get { return Path.GetFileName(Program.MarkdownPath); } }

        public string ResourcesDirectory { get { return Program.ResourcesDirectory; } }

        public string MarkdownText
        {
            get { return Program.MarkdownText; }
            set { Program.MarkdownText = value; }
        }

        public string GetFormatted(string markdownText)
        {
            try
            {
                var pipeline = new MarkdownPipelineBuilder()
                    .UseAdvancedExtensions()
                    .Build();
                var html = Markdown.ToHtml(markdownText ?? string.Empty, pipeline);
                var sanitizer = new HtmlSanitizer();
                sanitizer.AllowedAttributes.Add("class");
                return sanitizer.Sanitize(html);
            }
            catch (Exception ex)
            {
                Program.Log(this.MarkdownPath, "Exception converting Markdown to HTML\n\t{0}\n\t\t{1}",
                    ex.Message, ex.StackTrace);
                return "<h2>Unable to render this Markdown file.</h2>";
            }
        }

        public bool SaveMarkdown()
        {
            return Program.SaveMarkdown();
        }

        public void SaveHtml(string exportJson)
        {
            using (SaveFileDialog d = new SaveFileDialog()
            {
                AddExtension = true,
                DefaultExt = "html",
                FileName = this.GetDefaultSaveName(".html"),
                OverwritePrompt = true,
                InitialDirectory = this.GetInitialDirectory(),
                Filter = "HTML files (*.html)|*.html|All files (*.*)|*.*",
                Title = "Save " + this.DocumentDisplayName + " as..."
            })
            {
                //As this will be called from within the browser, it will be on another UI thread
                Program.MainForm.Invoke(new Action(() =>
                {
                    if (d.ShowDialog(Program.MainForm) == DialogResult.OK)
                    {
                        PackagedHtmlExport package = null;
                        try
                        {
                            var export = JsonSerializer.Deserialize<HtmlExport>(exportJson)
                                ?? throw new InvalidOperationException("The export payload is invalid.");
                            package = this.PackageExportResources(d.FileName, export);
                            if (DocumentFile.TryWriteAtomically(d.FileName, package.Html, out var exception))
                            {
                                this.ShowBrowserAlert(d.FileName + "\nhas been successfully created.", "success");
                            }
                            else
                            {
                                this.DeleteExportResources(package);
                                this.ShowBrowserAlert("The HTML file could not be created.\n\n" + exception.Message, "warning");
                            }
                        }
                        catch (Exception ex)
                        {
                            this.DeleteExportResources(package);
                            this.ShowBrowserAlert("The HTML file could not be created.\n\n" + ex.Message, "warning");
                        }
                    }
                }));
            }
        }

        public bool SaveAsMarkdown()
        {
            bool success = false;
            using (SaveFileDialog d = new SaveFileDialog()
            {
                AddExtension = true,
                DefaultExt = "md",
                FileName = this.GetDefaultSaveName(".md"),
                OverwritePrompt = true,
                InitialDirectory = this.GetInitialDirectory(),
                Filter = "Markdown files (*.md)|*.md|All files (*.*)|*.*",
                Title = "Save " + this.DocumentDisplayName + " as..."
            })
            {
                //As this will be called from within the browser, it will be on another UI thread
                Program.MainForm.Invoke(new Action(() =>
                {
                    if (d.ShowDialog(Program.MainForm) == DialogResult.OK)
                    {
                        success = DocumentFile.TryWriteAtomically(d.FileName, this.MarkdownText, out var exception);
                        this.ShowBrowserAlert(success
                            ? d.FileName + "\nhas been successfully created."
                            : "The Markdown file could not be created.\n\n" + exception.Message,
                            success ? "success" : "warning");
                    }
                }));
            }
            return success;
        }

        public void OpenMarkdown()
        {
            if (!this.CheckForChanges())
            {
                return;
            }
            using (OpenFileDialog d = new OpenFileDialog()
            {
                DefaultExt = "md",
                FileName = string.IsNullOrEmpty(Program.MarkdownPath)
                    ? string.Empty
                    : Path.GetFileName(Program.MarkdownPath),
                InitialDirectory = this.GetInitialDirectory(),
                Filter = "Markdown files (*.md)|*.md|All files (*.*)|*.*",
                Title = "Open Markdown File"
            })
            {
                //As this will be called from within the browser, it will be on another UI thread
                Program.MainForm.Invoke(new Action(() =>
                {
                    if (d.ShowDialog() == DialogResult.OK)
                    {
                        Program.ChangeFile(d.FileName);
                    }
                }));
            }
        }

        public void ShowDevTools()
        {
            Program.MainForm.ShowDevTools();
        }

        public void ShowGuide()
        {
            var mdPath = Properties.Settings.Default.MarkdownGuideFile.Replace(
                "{{{RESOURCES_DIRECTORY}}}", Program.ResourcesDirectory);
            if (!File.Exists(mdPath))
            {
                mdPath = Properties.Settings.Default.MarkDownGuideURL;
            }
            Process.Start(new ProcessStartInfo(mdPath) { UseShellExecute = true });
        }

        public void PrintToPdf()
        {
            using (SaveFileDialog d = new SaveFileDialog()
            {
                AddExtension = true,
                DefaultExt = "pdf",
                FileName = this.GetDefaultSaveName(".pdf"),
                OverwritePrompt = true,
                InitialDirectory = this.GetInitialDirectory(),
                Filter = "PDF files (*.pdf)|*.pdf|All files (*.*)|*.*",
                Title = "Print to PDF - " + this.DocumentDisplayName
            })
            {
                //As this will be called from within the browser, it will be on another UI thread
                Program.MainForm.Invoke(new Action(() =>
                {
                    if (d.ShowDialog(Program.MainForm) == DialogResult.OK)
                    {
                        Program.MainForm.PrintToPdf(d.FileName);
                    }
                }));
            }
        }

        public void SetBrowserState(int state)
        {
            Program.BrowserState = (BrowserStates)state;
        }

        public void ReloadMarkdown()
        {
            Program.ReloadCurrentFile();
        }

        public void ToggleFind()
        {
            //As this will be called from within the browser, it will be on another UI thread
            Program.MainForm.Invoke(new Action(() =>
            {
                Program.MainForm.ToggleFind();
            }));
        }

        public string Version()
        {
            return System.Reflection.Assembly.GetEntryAssembly().GetName().Version.ToString();
        }

        public void DoKeyUp(int keyCode, bool control, bool shift, bool alt, string selectedText)
        {
            //As this will be called from within the browser, it will be on another UI thread
            Program.MainForm.Invoke(new Action(() =>
            {
                Program.MainForm.DoKeyUp((Keys)keyCode, control, shift, alt, selectedText);
            }));
        }

        /// <summary>
        /// Checks for changes to the markdown text. Returns false if the user chose "Cancel" otherwise returns true.
        /// </summary>
        /// <returns></returns>
        internal bool CheckForChanges()
        {
            bool situationDealtWith = true;
            if (this.HasUnsavedChanges())
            {
                var result = MessageBox.Show("There are unsaved changes. Do you wish to save your changes?", "MarkdownViewer", 
                    MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
                switch (result)
                {
                    case DialogResult.Cancel:
                        situationDealtWith = false;
                        break;
                    case DialogResult.Yes:                        
                        if(this.SaveMarkdown() || this.SaveAsMarkdown())
                        {
                            this.ShowBrowserAlert("Your changes have been successfully saved.", "success", 2);
                        }
                        else
                        {
                            situationDealtWith = false;
                        }
                        break;
                }
            }

            return situationDealtWith;
        }

        private PackagedHtmlExport PackageExportResources(string destinationPath, HtmlExport export)
        {
            if (export.Resources == null || export.Resources.Count == 0)
            {
                return new PackagedHtmlExport { Html = export.Html };
            }

            var directory = Path.GetDirectoryName(destinationPath);
            if (string.IsNullOrEmpty(directory))
            {
                throw new InvalidOperationException("The export destination has no directory.");
            }

            var baseName = Path.GetFileNameWithoutExtension(destinationPath) + "_files";
            var exportDirectory = Path.Combine(directory, baseName);
            var suffix = 1;
            while (Directory.Exists(exportDirectory))
            {
                exportDirectory = Path.Combine(directory, baseName + "_" + suffix++);
            }
            Directory.CreateDirectory(exportDirectory);

            try
            {
                var html = export.Html;
                for (var index = 0; index < export.Resources.Count; index++)
                {
                    var resource = export.Resources[index];
                    var virtualUri = new Uri(
                        new Uri("https://markdown-document.local/"),
                        resource.Source.Replace('\\', '/'));
                    if (!DocumentFile.TryResolveRelativePath(Program.MarkdownPath, virtualUri, out var sourcePath) ||
                        !File.Exists(sourcePath))
                    {
                        throw new FileNotFoundException("A linked file is missing or outside the Markdown document directory.", resource.Source);
                    }

                    var fileName = index.ToString("D4") + "_" + Path.GetFileName(sourcePath);
                    var destinationResource = Path.Combine(exportDirectory, fileName);
                    if (!DocumentFile.TryCopyAtomically(sourcePath, destinationResource, out var exception))
                    {
                        throw exception;
                    }

                    var relativeReference = Path.GetFileName(exportDirectory) + "/" + Uri.EscapeDataString(fileName);
                    html = html.Replace(resource.Token, relativeReference, StringComparison.Ordinal);
                }

                return new PackagedHtmlExport
                {
                    Html = html,
                    ResourceDirectory = exportDirectory
                };
            }
            catch
            {
                Directory.Delete(exportDirectory, true);
                throw;
            }
        }

        private void DeleteExportResources(PackagedHtmlExport package)
        {
            if (!string.IsNullOrEmpty(package?.ResourceDirectory) && Directory.Exists(package.ResourceDirectory))
            {
                Directory.Delete(package.ResourceDirectory, true);
            }
        }

        private string DocumentDisplayName => string.IsNullOrEmpty(Program.MarkdownPath)
            ? "Markdown document"
            : Path.GetFileName(Program.MarkdownPath);

        private bool HasUnsavedChanges()
        {
            if (string.IsNullOrEmpty(this.MarkdownPath) || !File.Exists(this.MarkdownPath))
            {
                return false;
            }

            return File.ReadAllText(this.MarkdownPath) != this.MarkdownText;
        }

        private string GetInitialDirectory()
        {
            var directory = string.IsNullOrEmpty(Program.MarkdownPath)
                ? string.Empty
                : Path.GetDirectoryName(Program.MarkdownPath);
            return string.IsNullOrEmpty(directory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
                : directory;
        }

        private string GetDefaultSaveName(string extension)
        {
            return string.IsNullOrEmpty(Program.MarkdownPath)
                ? "document" + extension
                : Path.GetFileNameWithoutExtension(Program.MarkdownPath) + extension;
        }

        private void ShowBrowserAlert(string message, string type = "info", int selfCloseSeconds = 0)
        {
            Program.MainForm.RunJavscript("window.markdownViewer.showAlert(" +
                JsonSerializer.Serialize(message) + "," +
                JsonSerializer.Serialize(type) + "," +
                selfCloseSeconds + ");");
        }

        private sealed class PackagedHtmlExport
        {
            public string Html { get; set; } = string.Empty;
            public string ResourceDirectory { get; set; }
        }

        private sealed class HtmlExport
        {
            public string Html { get; set; } = string.Empty;
            public List<ExportResource> Resources { get; set; } = new List<ExportResource>();
        }

        private sealed class ExportResource
        {
            public string Token { get; set; } = string.Empty;
            public string Source { get; set; } = string.Empty;
        }
    }
}
