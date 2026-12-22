# Markdown Viewer

A focused Windows desktop application for clearly previewing and editing local Markdown files.

![Markdown Viewer icon](MarkdownViewer/Resources/images/Icon.png)

## Architecture

- .NET 11 WinForms desktop host.
- Microsoft Edge WebView2 for the embedded web surface.
- TypeScript, Vite, and CodeMirror 6 for editing and side-by-side preview.
- Markdig for CommonMark-compatible Markdown features.
- HtmlSanitizer for safe rendered output before it reaches WebView2.

The native host owns file access, dialogs, printing, external navigation, and file watching. The web surface has only the explicitly exposed PageController operations it needs.

## Requirements

For development:

- .NET 11 SDK pinned by `global.json`.
- Node.js 24.
- Windows 10 version 1809 or later.
- A current Microsoft Edge WebView2 Runtime.

Published builds are self-contained for .NET and still use the installed WebView2 Runtime.

## Build And Test

Run the complete local workflow:

```bat
Build.bat
```

Or run the stages directly:

```powershell
npm --prefix MarkdownViewer/Web ci
npm --prefix MarkdownViewer/Web run build
dotnet build MarkdownViewer.sln --configuration Release
dotnet test --solution MarkdownViewer.sln --configuration Release
```

The solution uses Microsoft.Testing.Platform with xUnit v3 tests. The focused tests cover Markdown output and sanitization of executable HTML and unsafe links.

## Publish

Create self-contained Windows packages:

```powershell
dotnet publish MarkdownViewer/MarkdownViewer.csproj --configuration Release --runtime win-x64 --self-contained true --output artifacts/win-x64
dotnet publish MarkdownViewer/MarkdownViewer.csproj --configuration Release --runtime win-arm64 --self-contained true --output artifacts/win-arm64
```

GitHub Actions runs the same build, test, and publish sequence on Windows.

## Customize

The embedded shell is in `MarkdownViewer/Resources/HTML_TEMPLATE.html`.

Frontend source lives in `MarkdownViewer/Web/src`. Vite builds that TypeScript and CSS into `MarkdownViewer/Resources/dist`, which the .NET project regenerates and copies automatically.

The bundled Markdown guide is in `MarkdownViewer/Resources/MarkdownGuide.html`. Application settings can override the HTML template and guide locations through the generated user settings.

