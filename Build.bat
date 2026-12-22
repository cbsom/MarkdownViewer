@echo off
setlocal

dotnet restore MarkdownViewer.sln || exit /b 1
call npm --prefix MarkdownViewer\Web ci || exit /b 1
dotnet build MarkdownViewer.sln --configuration Release --no-restore --nologo || exit /b 1
dotnet test --solution MarkdownViewer.sln --configuration Release --no-build --no-restore --nologo || exit /b 1

