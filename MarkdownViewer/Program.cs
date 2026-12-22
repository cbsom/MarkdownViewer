using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

namespace MarkdownViewer
{
    enum BrowserStates
    {
        Previewing = 0,
        Editing = 1
    }

    class Program
    {
        internal static string ResourcesDirectory { get; private set; }

        internal static string MarkdownPath { get; private set; }

        internal static string MarkdownText { get; set; }

        internal static frmMain MainForm { get; private set; }

        internal static BrowserStates BrowserState { get; set; }

        private static FileSystemWatcher _fileSystemWatcher;
        private static System.Threading.Timer _fileChangeTimer;

        [STAThread]
        static void Main(string[] args)
        {
            Program.Log(null, "Starting MarkdownViewer.exe " + string.Join(" ", args));
            ResourcesDirectory = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "Resources");

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            MainForm = new frmMain();
            BrowserState = BrowserStates.Previewing;
            var initialPath = args.Length > 0 ? args[0] : null;
            if (!string.IsNullOrEmpty(initialPath) && Initialize(initialPath))
            {
                SetUpFileWatcher(MarkdownPath);
            }

            Application.Run(MainForm);
        }

        internal static string GetHtmlTemplate()
        {
            string templateFilePath = Properties.Settings.Default.HtmlTemplateFilePath.Replace(
                "{{{RESOURCES_DIRECTORY}}}", Program.ResourcesDirectory);
            string template;

            if (File.Exists(templateFilePath))
            {
                template = File.ReadAllText(templateFilePath);
            }
            else
            {
                template = Properties.Resources.HTML_TEMPLATE;
            }

            return template;
        }

        internal static bool SaveMarkdown()
        {
            if (string.IsNullOrEmpty(MarkdownPath))
            {
                return false;
            }

            if (DocumentFile.TryWriteAtomically(MarkdownPath, MarkdownText, out var exception))
            {
                return true;
            }

            Log(MarkdownPath, "Exception saving markdown file:\n\t{0}\n\t\t{1}",
                exception.Message, exception.StackTrace);
            return false;
        }

        internal static void Log(string mdPath, string message, params object[] args)
        {

#if DEBUG
            Console.WriteLine("{0}\t[{1}]\t{2}",
                DateTime.Now.TimeOfDay.ToString(),
                (string.IsNullOrEmpty(mdPath) ? " ? " : Path.GetFileName(mdPath)),
                string.Format(message, args));
#endif
        }

        internal static void ChangeFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return;
            }

            var doIt = new Action(() =>
            {
                if (Initialize(Path.GetFullPath(path)))
                {
                    SetUpFileWatcher(MarkdownPath);
                    MainForm.UpdateDocumentHostMapping();
                    MainForm.RunJavscript("window.markdownViewer.initialize();");
                }
            });
            if (Program.MainForm.InvokeRequired)
            {
                Program.MainForm.Invoke(doIt);
            }
            else
            {
                doIt();
            }
        }

        internal static void ReloadCurrentFile()
        {
            if (!string.IsNullOrEmpty(MarkdownPath))
            {
                ChangeFile(MarkdownPath);
            }
        }

        private static bool Initialize(string path)
        {
            Log(path, "Reading markdown file: {0}", path);
            if (!DocumentFile.TryRead(path, out var fullPath, out var text, out var exception))
            {
                Log(path, "Exception reading markdown file:\n\t{0}\n\t\t{1}",
                    exception.Message, exception.StackTrace);
                return false;
            }

            MarkdownPath = fullPath;
            MarkdownText = text;
            MainForm.Text = fullPath + " - Markdown Viewer";
            if (string.IsNullOrWhiteSpace(text))
            {
                Log(fullPath, "Markdown file is empty");
            }
            return true;
        }

        private static void SetUpFileWatcher(string mdPath)
        {
            if (_fileSystemWatcher == null)
            {
                _fileSystemWatcher = new FileSystemWatcher()
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName |
                        NotifyFilters.DirectoryName | NotifyFilters.Size,
                    IncludeSubdirectories = false
                };
                _fileSystemWatcher.Changed += QueueFileStateCheck;
                _fileSystemWatcher.Created += QueueFileStateCheck;
                _fileSystemWatcher.Deleted += QueueFileStateCheck;
                _fileSystemWatcher.Renamed += QueueFileStateCheck;
            }

            _fileSystemWatcher.EnableRaisingEvents = false;
            _fileSystemWatcher.Path = Path.GetDirectoryName(mdPath);
            _fileSystemWatcher.Filter = "*";

            _fileSystemWatcher.EnableRaisingEvents = true;
        }

        private static void QueueFileStateCheck(object sender, FileSystemEventArgs e)
        {
            var currentPathMatches = string.Equals(
                Path.GetFullPath(e.FullPath), MarkdownPath, StringComparison.OrdinalIgnoreCase);
            var previousPathMatches = e is RenamedEventArgs renamed &&
                WebViewSecurity.IsWatchedRename(MarkdownPath, renamed.OldFullPath, renamed.FullPath);
            if (!currentPathMatches && !previousPathMatches)
            {
                return;
            }

            _fileChangeTimer?.Dispose();
            _fileChangeTimer = new System.Threading.Timer(CheckFileState, null, 250, Timeout.Infinite);
        }

        private static void CheckFileState(object state)
        {
            var path = MarkdownPath;
            if (string.IsNullOrEmpty(path))
            {
                return;
            }

            if (!File.Exists(path))
            {
                MainForm.RunJavscript("if(window.markdownViewer.fileWasDeleted) window.markdownViewer.fileWasDeleted();");
                return;
            }

            try
            {
                if (File.ReadAllText(path) != MarkdownText)
                {
                    MainForm.RunJavscript("if(window.markdownViewer.fileWasChanged) window.markdownViewer.fileWasChanged();");
                }
            }
            catch (IOException)
            {
                _fileChangeTimer.Change(250, Timeout.Infinite);
            }
        }
    }
}
