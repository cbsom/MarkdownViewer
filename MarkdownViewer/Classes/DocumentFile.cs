using System;
using System.IO;

namespace MarkdownViewer
{
    internal static class DocumentFile
    {
        internal static bool TryRead(
            string path,
            out string fullPath,
            out string text,
            out Exception exception)
        {
            fullPath = string.Empty;
            text = string.Empty;
            exception = null;

            try
            {
                var candidatePath = Path.GetFullPath(path);
                var contents = File.ReadAllText(candidatePath);
                fullPath = candidatePath;
                text = contents;
                return true;
            }
            catch (Exception ex)
            {
                exception = ex;
                return false;
            }
        }

        internal static bool TryWriteAtomically(string path, string contents, out Exception exception)
        {
            exception = null;
            string temporaryPath = null;

            try
            {
                var fullPath = Path.GetFullPath(path);
                var directory = Path.GetDirectoryName(fullPath);
                if (string.IsNullOrEmpty(directory))
                {
                    throw new InvalidOperationException("The destination path has no directory.");
                }

                Directory.CreateDirectory(directory);
                temporaryPath = Path.Combine(directory, "." + Path.GetFileName(fullPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
                File.WriteAllText(temporaryPath, contents);
                File.Move(temporaryPath, fullPath, true);
                return true;
            }
            catch (Exception ex)
            {
                exception = ex;
                if (!string.IsNullOrEmpty(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                    }
                }
                return false;
            }
        }

        internal static bool TryReplaceAtomically(string temporaryPath, string destinationPath, out Exception exception)
        {
            exception = null;
            try
            {
                File.Move(temporaryPath, destinationPath, true);
                return true;
            }
            catch (Exception ex)
            {
                exception = ex;
                return false;
            }
        }

        internal static bool TryCopyAtomically(string sourcePath, string destinationPath, out Exception exception)
        {
            exception = null;
            string temporaryPath = null;
            try
            {
                var fullDestinationPath = Path.GetFullPath(destinationPath);
                var directory = Path.GetDirectoryName(fullDestinationPath);
                if (string.IsNullOrEmpty(directory))
                {
                    throw new InvalidOperationException("The destination path has no directory.");
                }

                Directory.CreateDirectory(directory);
                temporaryPath = Path.Combine(directory, "." + Path.GetFileName(fullDestinationPath) + "." + Guid.NewGuid().ToString("N") + ".tmp");
                File.Copy(sourcePath, temporaryPath, true);
                File.Move(temporaryPath, fullDestinationPath, true);
                return true;
            }
            catch (Exception ex)
            {
                exception = ex;
                if (!string.IsNullOrEmpty(temporaryPath))
                {
                    try
                    {
                        File.Delete(temporaryPath);
                    }
                    catch (IOException)
                    {
                    }
                }
                return false;
            }
        }

        internal static bool TryResolveRelativePath(string documentPath, Uri resourceUri, out string resourcePath)
        {
            var relativePath = Uri.UnescapeDataString(resourceUri.AbsolutePath.TrimStart('/'))
                .Replace('/', Path.DirectorySeparatorChar);
            var directory = string.IsNullOrEmpty(documentPath) ? null : Path.GetDirectoryName(documentPath);
            return TryResolveDocumentPath(documentPath,
                string.IsNullOrEmpty(directory) ? string.Empty : Path.Combine(directory, relativePath),
                out resourcePath);
        }

        internal static bool TryResolveDocumentPath(string documentPath, string candidatePath, out string resourcePath)
        {
            resourcePath = string.Empty;
            var documentDirectory = string.IsNullOrEmpty(documentPath)
                ? null
                : Path.GetDirectoryName(documentPath);
            if (string.IsNullOrEmpty(documentDirectory) || string.IsNullOrEmpty(candidatePath))
            {
                return false;
            }

            var candidateFullPath = Path.GetFullPath(candidatePath);
            var rootPath = Path.GetFullPath(documentDirectory).TrimEnd(Path.DirectorySeparatorChar) +
                Path.DirectorySeparatorChar;
            if (!candidateFullPath.StartsWith(rootPath, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (File.Exists(candidateFullPath) || Directory.Exists(candidateFullPath))
            {
                var physicalDocumentDirectory = ResolvePhysicalPath(Path.GetFullPath(documentDirectory));
                var physicalCandidate = ResolvePhysicalPath(candidateFullPath);
                var physicalRoot = physicalDocumentDirectory.TrimEnd(Path.DirectorySeparatorChar) +
                    Path.DirectorySeparatorChar;
                if (!physicalCandidate.StartsWith(physicalRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            resourcePath = candidateFullPath;
            return true;
        }

        private static string ResolvePhysicalPath(string path)
        {
            var fullPath = Path.GetFullPath(path);
            var root = Path.GetPathRoot(fullPath);
            var segments = fullPath.Substring(root.Length).Split(
                new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                StringSplitOptions.RemoveEmptyEntries);
            var current = root;

            foreach (var segment in segments)
            {
                current = Path.Combine(current, segment);
                FileSystemInfo info = Directory.Exists(current)
                    ? new DirectoryInfo(current)
                    : File.Exists(current) ? new FileInfo(current) : null;
                if (info != null && (info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    var target = info.ResolveLinkTarget(true);
                    if (target != null)
                    {
                        current = target.FullName;
                    }
                }
            }

            return current;
        }
    }
}
