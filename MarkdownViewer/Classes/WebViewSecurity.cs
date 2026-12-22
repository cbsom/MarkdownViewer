using System;
using System.IO;

namespace MarkdownViewer
{
    internal static class WebViewSecurity
    {
        internal static bool IsTrustedOrigin(Uri uri, string host)
        {
            return uri != null &&
                uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                uri.IsDefaultPort &&
                string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase);
        }

        internal static bool IsWatchedRename(string currentPath, string oldPath, string newPath)
        {
            return PathsEqual(currentPath, oldPath) || PathsEqual(currentPath, newPath);
        }

        private static bool PathsEqual(string first, string second)
        {
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second))
            {
                return false;
            }

            return string.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
        }
    }
}
