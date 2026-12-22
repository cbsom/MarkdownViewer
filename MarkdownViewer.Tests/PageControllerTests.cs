using Xunit;

namespace MarkdownViewer.Tests;

public class PageControllerTests
{
    private readonly PageController controller = new();

    [Fact]
    public void GetFormatted_RendersAdvancedMarkdown()
    {
        var html = controller.GetFormatted("# Heading\n\n- one\n- two\n\n```csharp\nConsole.WriteLine(\"hello\");\n```");

        Assert.Contains("<h1", html);
        Assert.Contains("<ul>", html);
        Assert.Contains("language-csharp", html);
    }

    [Fact]
    public void GetFormatted_EncodesRawHtml()
    {
        var html = controller.GetFormatted("<script>alert('x')</script>\n\n<img src=x onerror=alert('x')>");

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("&lt;img", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GetFormatted_RemovesUnsafeLinks()
    {
        var html = controller.GetFormatted("[unsafe](javascript:alert('x'))");

        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GetFormatted_PreservesSafeLinksAndRelativeImages()
    {
        var html = controller.GetFormatted("[site](https://example.com)\n\n![diagram](images/diagram.png)");

        Assert.Contains("https://example.com", html);
        Assert.Contains("images/diagram.png", html);
    }
}

public class DocumentFileTests
{
    [Fact]
    public void TryRead_MissingFileDoesNotReturnPartialSnapshot()
    {
        var success = DocumentFile.TryRead(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.md"),
            out var fullPath,
            out var text,
            out var exception);

        Assert.False(success);
        Assert.Empty(fullPath);
        Assert.Empty(text);
        Assert.NotNull(exception);
    }

    [Fact]
    public void TryResolveRelativePath_RebasesFilesWithinDocumentDirectory()
    {
        var root = Path.Combine(Path.GetTempPath(), "MarkdownViewerTests");
        var documentPath = Path.Combine(root, "notes.md");
        var resourceUri = new Uri("https://markdown-document.local/images/diagram.png");

        var success = DocumentFile.TryResolveRelativePath(documentPath, resourceUri, out var resourcePath);

        Assert.True(success);
        Assert.Equal(Path.Combine(root, "images", "diagram.png"), resourcePath);
    }

    [Fact]
    public void TryResolveRelativePath_RejectsNullDocumentPath()
    {
        var success = DocumentFile.TryResolveRelativePath(
            string.Empty,
            new Uri("https://markdown-document.local/image.png"),
            out var resourcePath);

        Assert.False(success);
        Assert.Empty(resourcePath);
    }

    [Fact]
    public void TryWriteAtomically_ReplacesExistingFileWithoutLeavingTemporaryFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "MarkdownViewerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "notes.md");
        File.WriteAllText(path, "old");

        try
        {
            var success = DocumentFile.TryWriteAtomically(path, "new", out var exception);

            Assert.True(success, exception?.ToString());
            Assert.Equal("new", File.ReadAllText(path));
            Assert.Empty(Directory.GetFiles(directory, ".*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void TryCopyAtomically_CopiesBinaryResourcesWithoutLeavingTemporaryFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "MarkdownViewerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var source = Path.Combine(directory, "source.png");
        var destination = Path.Combine(directory, "export", "source.png");
        File.WriteAllBytes(source, [0, 1, 2, 255]);

        try
        {
            var success = DocumentFile.TryCopyAtomically(source, destination, out var exception);

            Assert.True(success, exception?.ToString());
            Assert.Equal(new byte[] { 0, 1, 2, 255 }, File.ReadAllBytes(destination));
            Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(destination)!, ".*.tmp"));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public void TryReplaceAtomically_ReplacesCompletedPdfDestination()
    {
        var directory = Path.Combine(Path.GetTempPath(), "MarkdownViewerTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, ".document.pdf.tmp");
        var destination = Path.Combine(directory, "document.pdf");
        File.WriteAllText(temporary, "new pdf");
        File.WriteAllText(destination, "old pdf");

        try
        {
            var success = DocumentFile.TryReplaceAtomically(temporary, destination, out var exception);

            Assert.True(success, exception?.ToString());
            Assert.Equal("new pdf", File.ReadAllText(destination));
            Assert.False(File.Exists(temporary));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }
}

public class WebViewSecurityTests
{
    [Theory]
    [InlineData("https://markdownviewer.local/", true)]
    [InlineData("http://markdownviewer.local/", false)]
    [InlineData("https://markdownviewer.local:444/", false)]
    [InlineData("https://other.local/", false)]
    public void IsTrustedOrigin_RequiresExactHttpsDefaultOrigin(string value, bool expected)
    {
        Assert.Equal(expected, WebViewSecurity.IsTrustedOrigin(new Uri(value), "markdownviewer.local"));
    }

    [Fact]
    public void IsWatchedRename_MatchesOldAndNewPaths()
    {
        var watched = Path.Combine(Path.GetTempPath(), "watched.md");
        var other = Path.Combine(Path.GetTempPath(), "other.md");

        Assert.True(WebViewSecurity.IsWatchedRename(watched, watched, other));
        Assert.True(WebViewSecurity.IsWatchedRename(watched, other, watched));
        Assert.False(WebViewSecurity.IsWatchedRename(watched, other, Path.Combine(Path.GetTempPath(), "third.md")));
    }

    [Fact]
    public void BridgeDispatch_RejectsUnknownCommand()
    {
        var bridge = new WebView2Bridge(new PageController());
        var response = bridge.Dispatch("{\"Id\":\"1\",\"Command\":\"execute-process\",\"Argument\":\"\"}");

        Assert.Contains("Unknown WebView command", response);
        Assert.Contains("\"Ok\":false", response);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("2")]
    [InlineData("not-a-state")]
    public void BridgeDispatch_RejectsInvalidBrowserState(string value)
    {
        var bridge = new WebView2Bridge(new PageController());
        var response = bridge.Dispatch("{\"Id\":\"state\",\"Command\":\"set-state\",\"Argument\":" +
            System.Text.Json.JsonSerializer.Serialize(value) + "}");

        Assert.Contains("The browser state is invalid", response);
        Assert.Contains("\"Ok\":false", response);
    }
}
