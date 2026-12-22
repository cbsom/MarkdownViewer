using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MarkdownViewer
{
    internal sealed class WebView2Bridge
    {
        private readonly PageController controller;

        internal WebView2Bridge(PageController controller)
        {
            this.controller = controller;
        }

        internal string Dispatch(string messageJson)
        {
            BridgeRequest request = null;
            try
            {
                request = JsonSerializer.Deserialize<BridgeRequest>(messageJson)
                    ?? throw new JsonException("The bridge request is invalid.");
                if (string.IsNullOrWhiteSpace(request.Id) || string.IsNullOrWhiteSpace(request.Command))
                {
                    throw new ArgumentException("The bridge request is missing an id or command.");
                }

                var result = this.Execute(request.Command, request.Argument ?? string.Empty);
                return JsonSerializer.Serialize(new BridgeResponse { Id = request.Id, Result = result });
            }
            catch (Exception ex)
            {
                return JsonSerializer.Serialize(new BridgeResponse
                {
                    Id = request?.Id ?? string.Empty,
                    Error = ex.Message
                });
            }
        }

        private string Execute(string command, string argument)
        {
            switch (command)
            {
                case "get-state":
                    return this.GetState();
                case "render-markdown":
                    return JsonSerializer.Serialize(this.controller.GetFormatted(argument));
                case "set-text":
                    this.controller.MarkdownText = argument;
                    return "true";
                case "set-state":
                    if (!int.TryParse(argument, out var browserState) ||
                        !Enum.IsDefined(typeof(BrowserStates), browserState))
                    {
                        throw new ArgumentException("The browser state is invalid.", nameof(argument));
                    }
                    this.controller.SetBrowserState(browserState);
                    return "true";
                case "save-markdown":
                    return JsonSerializer.Serialize(this.controller.SaveMarkdown());
                case "save-html":
                    this.controller.SaveHtml(argument);
                    return "true";
                case "save-as-markdown":
                    return JsonSerializer.Serialize(this.controller.SaveAsMarkdown());
                case "open-markdown":
                    this.controller.OpenMarkdown();
                    return "true";
                case "show-dev-tools":
                    this.controller.ShowDevTools();
                    return "true";
                case "show-guide":
                    this.controller.ShowGuide();
                    return "true";
                case "print-to-pdf":
                    this.controller.PrintToPdf();
                    return "true";
                case "toggle-find":
                    this.controller.ToggleFind();
                    return "true";
                case "reload-markdown":
                    this.controller.ReloadMarkdown();
                    return "true";
                case "key-up":
                    var key = JsonSerializer.Deserialize<KeyUpRequest>(argument)
                        ?? throw new ArgumentException("Invalid key-up request.", nameof(argument));
                    this.controller.DoKeyUp(key.KeyCode, key.Control, key.Shift, key.Alt, key.SelectedText);
                    return "true";
                case "version":
                    return JsonSerializer.Serialize(this.controller.Version());
                default:
                    throw new ArgumentOutOfRangeException(nameof(command), command, "Unknown WebView command.");
            }
        }

        private string GetState()
        {
            var documentId = string.IsNullOrEmpty(this.controller.MarkdownPath)
                ? string.Empty
                : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(this.controller.MarkdownPath)));
            return JsonSerializer.Serialize(new
            {
                DocumentId = documentId,
                this.controller.MarkdownFileName,
                this.controller.MarkdownText
            });
        }

        private sealed class BridgeRequest
        {
            public string Id { get; set; } = string.Empty;
            public string Command { get; set; } = string.Empty;
            public string Argument { get; set; }
        }

        private sealed class BridgeResponse
        {
            public string Id { get; set; } = string.Empty;
            public bool Ok => string.IsNullOrEmpty(this.Error);
            public string Result { get; set; }
            public string Error { get; set; }
        }

        private sealed class KeyUpRequest
        {
            public int KeyCode { get; set; }
            public bool Control { get; set; }
            public bool Shift { get; set; }
            public bool Alt { get; set; }
            public string SelectedText { get; set; } = string.Empty;
        }
    }
}
