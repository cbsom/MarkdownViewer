import { basicSetup } from "codemirror";
import { markdown } from "@codemirror/lang-markdown";
import { EditorSelection, EditorState } from "@codemirror/state";
import { EditorView } from "@codemirror/view";
import {
  Bold,
  Braces,
  Code2,
  Columns2,
  Eye,
  FileCode2,
  FileText,
  FolderOpen,
  Heading,
  HelpCircle,
  Image,
  Italic,
  Link2,
  List,
  ListOrdered,
  Pencil,
  Printer,
  Save,
  Search,
  Settings,
  Strikethrough,
  Quote,
  X,
  createIcons
} from "lucide";
import "./styles.css";

type ViewMode = "preview" | "edit";
type AlertType = "info" | "success" | "warning";

interface DocumentState {
  DocumentId: string;
  MarkdownFileName: string;
  MarkdownText: string;
}

interface HostController extends Omit<DocumentState, "MarkdownText"> {
  MarkdownText: string;
  RefreshState(): Promise<void>;
  GetFormatted(markdown: string): Promise<string>;
  SaveMarkdown(): Promise<boolean>;
  SaveHtml(html: string): Promise<void>;
  SaveAsMarkdown(): Promise<boolean>;
  OpenMarkdown(): Promise<void>;
  ShowDevTools(): Promise<void>;
  ShowGuide(): Promise<void>;
  PrintToPdf(): Promise<void>;
  SetBrowserState(state: number): Promise<void>;
  ToggleFind(): Promise<void>;
  ReloadMarkdown(): Promise<void>;
  DoKeyUp(keyCode: number, control: boolean, shift: boolean, alt: boolean, selectedText: string): Promise<void>;
  Version(): Promise<string>;
}

interface BridgeResponse {
  Id: string;
  Ok: boolean;
  Result?: string;
  Error?: string;
}

declare global {
  interface Window {
    markdownViewer: MarkdownViewer;
    chrome: {
      webview: {
        postMessage(message: unknown): void;
        addEventListener(type: "message", listener: (event: MessageEvent<BridgeResponse>) => void): void;
      };
    };
  }
}

const pendingRequests = new Map<string, { resolve: (value: string) => void; reject: (reason: Error) => void }>();
window.chrome.webview.addEventListener("message", event => {
  const response = event.data;
  const request = pendingRequests.get(response.Id);
  if (!request) return;
  pendingRequests.delete(response.Id);
  if (response.Ok) request.resolve(response.Result ?? "");
  else request.reject(new Error(response.Error ?? "The native request failed."));
});

let requestSequence = 0;
const request = (command: string, argument = "") => new Promise<string>((resolve, reject) => {
  const id = `${Date.now()}-${++requestSequence}`;
  pendingRequests.set(id, { resolve, reject });
  window.chrome.webview.postMessage({ Id: id, Command: command, Argument: argument });
});
const execute = async <T>(command: string, argument = ""): Promise<T> =>
  JSON.parse(await request(command, argument)) as T;
let documentState: DocumentState = { DocumentId: "", MarkdownFileName: "", MarkdownText: "" };
const hostController: HostController = {
  get DocumentId() { return documentState.DocumentId; },
  get MarkdownFileName() { return documentState.MarkdownFileName; },
  get MarkdownText() { return documentState.MarkdownText; },
  set MarkdownText(value: string) {
    documentState.MarkdownText = value;
    void execute<boolean>("set-text", value);
  },
  RefreshState: async () => {
    documentState = JSON.parse(await request("get-state")) as DocumentState;
  },
  GetFormatted: markdown => execute<string>("render-markdown", markdown),
  SaveMarkdown: () => execute<boolean>("save-markdown"),
  SaveHtml: async html => { await execute<boolean>("save-html", html); },
  SaveAsMarkdown: () => execute<boolean>("save-as-markdown"),
  OpenMarkdown: async () => { await execute<boolean>("open-markdown"); },
  ShowDevTools: async () => { await execute<boolean>("show-dev-tools"); },
  ShowGuide: async () => { await execute<boolean>("show-guide"); },
  PrintToPdf: async () => { await execute<boolean>("print-to-pdf"); },
  SetBrowserState: async state => { await execute<boolean>("set-state", String(state)); },
  ToggleFind: async () => { await execute<boolean>("toggle-find"); },
  ReloadMarkdown: async () => { await execute<boolean>("reload-markdown"); },
  DoKeyUp: async (keyCode, control, shift, alt, selectedText) => {
    await execute<boolean>("key-up", JSON.stringify({ KeyCode: keyCode, Control: control, Shift: shift, Alt: alt, SelectedText: selectedText }));
  },
  Version: () => execute<string>("version")
};

const icons = {
  Bold,
  Braces,
  Code2,
  Columns2,
  Eye,
  FileCode2,
  FileText,
  FolderOpen,
  Heading,
  HelpCircle,
  Image,
  Italic,
  Link2,
  List,
  ListOrdered,
  Pencil,
  Printer,
  Save,
  Search,
  Settings,
  Strikethrough,
  Quote,
  X
};

class MarkdownViewer {
  private mode: ViewMode = "preview";
  private editor?: EditorView;
  private editorState?: EditorState;
  private documentPath = "";
  private showingSideBySide = false;
  private scrollSyncLocked = false;
  private sharedScrollRatio = 0;
  private viewScrollListenerBound = false;

  public constructor() {
    this.bindShellEvents();
    void this.initialize();
  }

  public async initialize(): Promise<void> {
    await hostController.RefreshState();
    const fileName = hostController.MarkdownFileName;
    const path = hostController.DocumentId;
    document.title = fileName ? `${fileName} - Markdown Viewer` : "Markdown Viewer";
    this.setText("h4MdPath", fileName);

    if (path !== this.documentPath) {
      this.documentPath = path;
      this.editorState = undefined;
      this.showingSideBySide = false;
    }

    if (fileName) {
      await this.showFormatted();
    } else {
      this.showWelcome();
    }
  }

  public async editMarkdown(): Promise<void> {
    if (!hostController.MarkdownFileName) {
      return;
    }

    if (this.mode === "edit" && !this.showingSideBySide) {
      return;
    }

    this.captureSharedScrollPosition();
    this.mode = "edit";
    this.showingSideBySide = false;
    await hostController.SetBrowserState(1);
    this.updateModeButtons();
    await this.renderEditor();
  }

  public async showFormatted(): Promise<void> {
    this.captureSharedScrollPosition();
    if (this.editor) {
      hostController.MarkdownText = this.editor.state.doc.toString();
      this.editorState = this.editor.state;
      this.editor.destroy();
      this.editor = undefined;
    }

    this.mode = "preview";
    this.showingSideBySide = false;
    await hostController.SetBrowserState(0);
    this.updateModeButtons();
    const content = this.requireElement("divContent");
    content.className = "preview-surface";
    this.setDocumentHtml(content, await hostController.GetFormatted(hostController.MarkdownText));
    document.body.classList.remove("editing", "side-by-side");
    this.restoreSharedScrollPosition(content);
    this.bindViewScrollSync(content);
  }

  public async showSideBySide(show = !this.showingSideBySide): Promise<void> {
    this.captureSharedScrollPosition();
    this.showingSideBySide = show;
    if (this.mode !== "edit") {
      await this.editMarkdown();
    }
    document.body.classList.toggle("side-by-side", this.showingSideBySide);
    this.updateModeButtons();
    this.updateSideBySideButton();
    await this.renderSidePreview();
    this.restoreSharedScrollPosition(this.editor?.scrollDOM);
  }

  public openFile(): void {
    void hostController.OpenMarkdown();
  }

  public async saveChanges(): Promise<void> {
    if (this.editor) {
      hostController.MarkdownText = this.editor.state.doc.toString();
    }

    if (await hostController.SaveMarkdown()) {
      this.showAlert("The file has been successfully saved.", "success", 2);
    } else {
      this.showAlert("The file could not be saved at this time.", "warning");
    }
  }

  public async saveAsHtml(): Promise<void> {
    const exportDocument = new DOMParser().parseFromString(
      await hostController.GetFormatted(hostController.MarkdownText),
      "text/html");
    const resources: Array<{ Token: string; Source: string }> = [];
    exportDocument.querySelectorAll<HTMLElement>("a[href], img[src]").forEach(element => {
      const attribute = element instanceof HTMLImageElement ? "src" : "href";
      const source = element.getAttribute(attribute);
      if (source && !/^(?:[a-z][a-z\d+.-]*:|#|\/\/)/i.test(source)) {
        const token = `__MARKDOWN_VIEWER_RESOURCE_${Date.now()}_${resources.length}__`;
        resources.push({ Token: token, Source: source });
        element.setAttribute(attribute, token);
      }
    });
    const styles = `:root{color-scheme:light;font-family:Aptos,Segoe UI,sans-serif;color:#1b211e;background:#fff}body{margin:0}main{max-width:900px;margin:0 auto;padding:36px}img{max-width:100%;height:auto}pre{overflow:auto;padding:16px;background:#f0f1f5;border-left:3px solid #afbdff}code{font-family:Cascadia Mono,Consolas,monospace}table{border-collapse:collapse;width:100%}th,td{padding:8px 10px;border:1px solid #d8ded9;text-align:left}th{background:#eef0fb}blockquote{margin-left:0;padding:8px 18px;border-left:4px solid #596aa8;background:#f4f5fc}`;
    const html = `<!DOCTYPE html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>${this.escapeHtml(hostController.MarkdownFileName)}</title><style>${styles}</style></head><body><main>${exportDocument.body.innerHTML}</main></body></html>`;
    await hostController.SaveHtml(JSON.stringify({ Html: html, Resources: resources }));
  }

  public saveAsMarkdown(): void {
    void hostController.SaveAsMarkdown();
  }

  public printToPdf(): void {
    void hostController.PrintToPdf();
  }

  public showDevTools(): void {
    void hostController.ShowDevTools();
  }

  public showGuide(): void {
    void hostController.ShowGuide();
  }

  public find(): void {
    void hostController.ToggleFind();
  }

  public doKeyUp(event: KeyboardEvent): void {
    window.setTimeout(() => {
      void hostController.DoKeyUp(event.keyCode, event.ctrlKey, event.shiftKey, event.altKey,
        window.getSelection()?.toString() ?? "");
    }, 5);
  }

  public version(): Promise<string> {
    return hostController.Version();
  }

  public fileWasChanged(): void {
    const dialog = this.requireElement<HTMLDialogElement>("fileChangedDialog");
    if (!dialog.open) {
      dialog.showModal();
    }
  }

  public fileWasDeleted(): void {
    this.showAlert("The Markdown file has been deleted.", "warning");
  }

  public showAlert(message: string, type: AlertType = "info", selfCloseSeconds = 0): void {
    const dialog = this.requireElement<HTMLDialogElement>("divAlert");
    const messageElement = this.requireElement("divAlertMessage");
    messageElement.textContent = message;
    dialog.dataset.type = type;
    if (!dialog.open) {
      dialog.showModal();
    }
    dialog.onkeydown = event => {
      if (event.key === "Enter") {
        event.preventDefault();
        dialog.close();
      }
    };
    dialog.onclick = () => {
      dialog.close();
    };
    if (selfCloseSeconds > 0) {
      window.setTimeout(() => dialog.close(), selfCloseSeconds * 1000);
    }
  }

  private bindShellEvents(): void {
    this.onClick("btnShowFormatted", () => { void this.showFormatted(); });
    this.onClick("btnEditMarkdown", () => { void this.editMarkdown(); });
    this.onClick("btnSideBySide", () => { void this.showSideBySide(); });
    this.onClick("btnOpenMarkdown", () => { void this.openFile(); });
    this.onClick("btnWelcomeOpen", () => { void this.openFile(); });
    this.onClick("btnSaveAsHtml", () => { void this.saveAsHtml(); });
    this.onClick("btnSaveAsMarkdown", () => { void this.saveAsMarkdown(); });
    this.onClick("btnSaveAsPDF", () => { void this.printToPdf(); });
    this.onClick("btnShowDevTools", () => { void this.showDevTools(); });
    this.onClick("btnAbout", () => { void this.showAbout(); });
    this.onClick("btnFind", () => { void this.find(); });
    this.onClick("btnReloadFile", () => { void hostController.ReloadMarkdown(); });
    document.body.addEventListener("keydown", event => {
      if (event.ctrlKey && event.key.toLowerCase() === "s") {
        event.preventDefault();
        event.stopPropagation();
        this.doKeyUp(event);
      }
    }, { capture: true });
    document.body.addEventListener("keyup", event => {
      if (!(event.ctrlKey && event.key.toLowerCase() === "s")) {
        this.doKeyUp(event);
      }
    });
    document.body.addEventListener("click", event => {
      const target = (event.target as Element).closest<HTMLElement>("[data-editor-action]");
      if (target) {
        this.applyEditorAction(target.dataset.editorAction ?? "");
      }
    });
    this.renderIcons();
  }

  private async renderEditor(): Promise<void> {
    const content = this.requireElement("divContent");
    content.className = "editor-surface";
    content.innerHTML = this.editorMarkup();
    document.body.classList.add("editing");
    document.body.classList.toggle("side-by-side", this.showingSideBySide);

    const editorParent = this.requireElement("editorPane");
    const state = this.editorState && this.documentPath === hostController.DocumentId
      ? this.editorState
      : EditorState.create({
          doc: hostController.MarkdownText,
          extensions: [
            basicSetup,
            markdown(),
            EditorView.lineWrapping,
            EditorView.updateListener.of(update => {
              if (update.docChanged) {
                hostController.MarkdownText = update.state.doc.toString();
                void this.renderSidePreview();
              }
              if (update.docChanged || update.selectionSet) {
                this.updateFormattingButtons();
              }
            })
          ]
        });

    this.editor = new EditorView({ state, parent: editorParent });
    this.editor.scrollDOM.tabIndex = 0;
    this.editor.scrollDOM.setAttribute("role", "region");
    this.editor.scrollDOM.setAttribute("aria-label", "Markdown source scroll area");
    this.editor.focus();
    await this.renderSidePreview();
    this.restoreSharedScrollPosition(this.editor.scrollDOM);
    this.bindScrollSync();
    this.updateSideBySideButton();
    this.updateFormattingButtons();
    this.renderIcons();
  }

  private updateSideBySideButton(): void {
    const button = document.querySelector<HTMLButtonElement>('[data-editor-action="side-by-side"]');
    button?.classList.toggle("active", this.showingSideBySide);
    button?.setAttribute("aria-pressed", String(this.showingSideBySide));
  }

  private async renderSidePreview(): Promise<void> {
    const preview = document.querySelector<HTMLElement>("#sidePreview");
    if (preview) {
      preview.tabIndex = 0;
      preview.setAttribute("role", "region");
      preview.setAttribute("aria-label", "Formatted preview scroll area");
      this.setDocumentHtml(preview, await hostController.GetFormatted(hostController.MarkdownText));
      this.restoreSharedScrollPosition(preview);
    }
  }

  private captureSharedScrollPosition(): void {
    const preview = document.querySelector<HTMLElement>("#divContent.preview-surface");
    if (preview) {
      const range = preview.scrollHeight - preview.clientHeight;
      if (range > 0) this.sharedScrollRatio = preview.scrollTop / range;
      return;
    }

    if (this.editor) {
      const scroller = this.editor.scrollDOM;
      const range = scroller.scrollHeight - scroller.clientHeight;
      if (range > 0) this.sharedScrollRatio = scroller.scrollTop / range;
      return;
    }

    const sidePreview = document.querySelector<HTMLElement>("#sidePreview");
    if (sidePreview) {
      const range = sidePreview.scrollHeight - sidePreview.clientHeight;
      if (range > 0) this.sharedScrollRatio = sidePreview.scrollTop / range;
    }
  }

  private restoreSharedScrollPosition(element?: HTMLElement): void {
    if (!element) return;
    requestAnimationFrame(() => {
      const range = element.scrollHeight - element.clientHeight;
      if (range > 0) {
        element.scrollTop = this.sharedScrollRatio * range;
      }
    });
  }

  private bindViewScrollSync(element: HTMLElement): void {
    if (this.viewScrollListenerBound) return;
    this.viewScrollListenerBound = true;
    element.addEventListener("scroll", () => {
      if (this.scrollSyncLocked) return;
      const range = element.scrollHeight - element.clientHeight;
      if (range > 0) {
        this.sharedScrollRatio = element.scrollTop / range;
      }
    }, { passive: true });
  }

  private bindScrollSync(): void {
    if (!this.editor) return;
    const editorScroller = this.editor.scrollDOM;
    const preview = document.querySelector<HTMLElement>("#sidePreview");
    if (!preview) return;

    const syncFrom = (source: HTMLElement, target: HTMLElement) => {
      if (this.scrollSyncLocked) return;
      const sourceRange = source.scrollHeight - source.clientHeight;
      const targetRange = target.scrollHeight - target.clientHeight;
      if (sourceRange <= 0 || targetRange <= 0) return;
      this.scrollSyncLocked = true;
      target.scrollTo({ top: (source.scrollTop / sourceRange) * targetRange, behavior: "auto" });
      this.sharedScrollRatio = source.scrollTop / sourceRange;
      requestAnimationFrame(() => { this.scrollSyncLocked = false; });
    };

    editorScroller.addEventListener("scroll", () => {
      const editorRange = editorScroller.scrollHeight - editorScroller.clientHeight;
      if (editorRange > 0) this.sharedScrollRatio = editorScroller.scrollTop / editorRange;
      syncFrom(editorScroller, preview);
    }, { passive: true });
    preview.addEventListener("scroll", () => {
      const previewRange = preview.scrollHeight - preview.clientHeight;
      if (previewRange > 0) this.sharedScrollRatio = preview.scrollTop / previewRange;
      syncFrom(preview, editorScroller);
    }, { passive: true });
  }

  private applyEditorAction(action: string): void {
    if (!this.editor) {
      return;
    }

    if (action === "bold") {
      this.toggleInlineMarkVariants(["**", "__"]);
      return;
    }
    if (action === "italic") {
      this.toggleInlineMarkVariants(["*", "_"]);
      return;
    }

    const inlineActions: Record<string, [string, string]> = {
      strike: ["~~", "~~"],
      code: ["`", "`"],
      link: ["[", "](https://example.com)"],
      image: ["![", "](image.png)"]
    };
    const inline = inlineActions[action];
    if (inline) {
      if (action === "link") {
        this.toggleLink();
      } else if (action === "image") {
        this.wrapSelection(inline[0], inline[1]);
      } else {
        this.toggleInlineMark(inline[0], inline[1]);
      }
      return;
    }

    if (action === "heading" || action === "quote" || action === "list" || action === "orderedList") {
      this.toggleLinePrefix(action);
      return;
    }

    if (action === "table") {
      this.insertText("| Column 1 | Column 2 |\n| --- | --- |\n| Value | Value |\n");
    } else if (action === "side-by-side") {
      void this.showSideBySide();
    } else if (action === "save") {
      void this.saveChanges();
    } else if (action === "guide") {
      this.showGuide();
    }
  }

  private getFormattingRange(): { from: number; to: number } {
    const editor = this.editor;
    if (!editor) return { from: 0, to: 0 };
    const range = editor.state.selection.main;
    if (range.from !== range.to) {
      return { from: range.from, to: range.to };
    }

    const position = range.head;
    const text = editor.state.doc.toString();
    let start = position;
    let end = position;
    while (start > 0 && /[^\s]/.test(text[start - 1])) start--;
    while (end < text.length && /[^\s]/.test(text[end])) end++;
    if (end === start) {
      return { from: position, to: position };
    }
    return { from: start, to: end };
  }

  private toggleInlineMarkVariants(markers: string[]): void {
    for (const marker of markers) {
      if (this.toggleInlineMark(marker, marker, false)) return;
    }
    this.toggleInlineMark(markers[0], markers[0], true);
  }

  private toggleInlineMark(before: string, after: string, forceWrap = true): boolean {
    const editor = this.editor;
    if (!editor) return false;
    const range = this.getFormattingRange();
    const doc = editor.state.doc;
    const text = doc.sliceString(range.from, range.to);

    if (text.startsWith(before) && text.endsWith(after) && text.length >= before.length + after.length) {
      const inner = text.slice(before.length, text.length - after.length);
      editor.dispatch({
        changes: { from: range.from, to: range.to, insert: inner },
        selection: EditorSelection.range(range.from, range.from + inner.length)
      });
      editor.focus();
      this.updateFormattingButtons();
      return true;
    }

    if (doc.sliceString(Math.max(0, range.from - before.length), range.from) === before &&
        doc.sliceString(range.to, range.to + after.length) === after) {
      const outerFrom = range.from - before.length;
      const outerTo = range.to + after.length;
      editor.dispatch({
        changes: [
          { from: outerFrom, to: range.from, insert: "" },
          { from: range.to, to: outerTo, insert: "" }
        ],
        selection: EditorSelection.range(range.from - before.length, range.to - before.length)
      });
      editor.focus();
      this.updateFormattingButtons();
      return true;
    }

    if (!forceWrap) return false;

    editor.dispatch({
      changes: { from: range.from, to: range.to, insert: before + text + after },
      selection: EditorSelection.range(range.from + before.length, range.to + before.length)
    });
    editor.focus();
    this.updateFormattingButtons();
    return true;
  }

  private toggleLink(): void {
    const editor = this.editor;
    if (!editor) return;
    const range = this.getFormattingRange();
    const text = editor.state.doc.sliceString(range.from, range.to);
    const match = text.match(/^\[([^\]]*)\]\([^\)]*\)$/);
    if (match) {
      editor.dispatch({
        changes: { from: range.from, to: range.to, insert: match[1] },
        selection: EditorSelection.range(range.from, range.from + match[1].length)
      });
    } else {
      const expanded = Math.min(editor.state.doc.length, range.to);
      const link = `[${text}](https://example.com)`;
      editor.dispatch({
        changes: { from: range.from, to: expanded, insert: link },
        selection: EditorSelection.range(range.from + 1, range.from + 1 + text.length)
      });
    }
    editor.focus();
    this.updateFormattingButtons();
  }

  private toggleLinePrefix(action: string): void {
    const editor = this.editor;
    if (!editor) return;
    const range = editor.state.selection.main;
    const lineStart = editor.state.doc.lineAt(range.from).number;
    const lineEnd = editor.state.doc.lineAt(range.to).number;
    const changes: Array<{ from: number; to: number; insert: string }> = [];

    for (let number = lineStart; number <= lineEnd; number++) {
      const line = editor.state.doc.line(number);
      const content = line.text;
      let next = content;
      if (action === "heading") {
        next = /^#{1,6}\s/.test(content) ? content.replace(/^#{1,6}\s/, "") : `## ${content}`;
      } else if (action === "quote") {
        next = /^>\s?/.test(content) ? content.replace(/^>\s?/, "") : `> ${content}`;
      } else if (action === "list") {
        next = /^[-*+]\s/.test(content) ? content.replace(/^[-*+]\s/, "") : `- ${content}`;
      } else if (action === "orderedList") {
        next = /^\d+[.)]\s/.test(content) ? content.replace(/^\d+[.)]\s/, "") : `1. ${content}`;
      }
      if (next !== content) changes.push({ from: line.from, to: line.to, insert: next });
    }

    if (changes.length > 0) {
      editor.dispatch({ changes });
    }
    editor.focus();
    this.updateFormattingButtons();
  }

  private updateFormattingButtons(): void {
    const editor = this.editor;
    if (!editor) return;
    const range = this.getFormattingRange();
    const from = range.from;
    const to = range.to;
    const doc = editor.state.doc;
    const text = doc.sliceString(from, to);
    const before = doc.sliceString(Math.max(0, from - 2), from);
    const after = doc.sliceString(to, Math.min(doc.length, to + 2));

    const setPressed = (action: string, active: boolean) => {
      const button = document.querySelector<HTMLButtonElement>(`[data-editor-action="${action}"]`);
      button?.setAttribute("aria-pressed", String(active));
      button?.classList.toggle("active", active);
    };

    setPressed("bold", (
      text.startsWith("**") && text.endsWith("**") ||
      text.startsWith("__") && text.endsWith("__") ||
      before.endsWith("**") && after.startsWith("**") ||
      before.endsWith("__") && after.startsWith("__")));
    setPressed("italic", (
      text.startsWith("*") && text.endsWith("*") && !text.startsWith("**") && !text.endsWith("**") ||
      text.startsWith("_") && text.endsWith("_") && !text.startsWith("__") && !text.endsWith("__") ||
      before.endsWith("*") && after.startsWith("*") && before !== "**" && after !== "**" ||
      before.endsWith("_") && after.startsWith("_") && before !== "__" && after !== "__"));
    setPressed("strike", text.startsWith("~~") && text.endsWith("~~") || before.endsWith("~~") && after.startsWith("~~"));
    setPressed("code", text.startsWith("`") && text.endsWith("`") || before.endsWith("`") && after.startsWith("`"));

    const line = doc.lineAt(from);
    const lineText = line.text;
    setPressed("heading", /^#{1,6}\s/.test(lineText));
    setPressed("quote", /^>\s?/.test(lineText));
    setPressed("list", /^[-*+]\s/.test(lineText));
    setPressed("orderedList", /^\d+[.)]\s/.test(lineText));

    const linkMatch = text.match(/^\[[^\]]*\]\([^\)]*\)$/);
    setPressed("link", !!linkMatch);
  }

  private isBoldItalicAmbiguous(text: string, from: number, to: number, marker: string): boolean {
    return text.startsWith(marker + marker) || text.endsWith(marker + marker);
  }

  private wrapSelection(before: string, after: string): void {
    const editor = this.editor;
    if (!editor) return;
    const { from, to } = editor.state.selection.main;
    editor.dispatch({
      changes: { from, to, insert: before + editor.state.sliceDoc(from, to) + after },
      selection: EditorSelection.range(from + before.length, to + before.length)
    });
    editor.focus();
  }

  private prefixLines(prefix: string): void {
    const editor = this.editor;
    if (!editor) return;
    const { from, to } = editor.state.selection.main;
    const lineStart = editor.state.doc.lineAt(from).from;
    const lineEnd = editor.state.doc.lineAt(to).to;
    const text = editor.state.sliceDoc(lineStart, lineEnd)
      .split("\n")
      .map(line => prefix + line)
      .join("\n");
    editor.dispatch({ changes: { from: lineStart, to: lineEnd, insert: text } });
    editor.focus();
  }

  private insertText(text: string): void {
    const editor = this.editor;
    if (!editor) return;
    const { from, to } = editor.state.selection.main;
    editor.dispatch({ changes: { from, to, insert: text }, selection: { anchor: from + text.length } });
    editor.focus();
  }

  private setDocumentHtml(container: HTMLElement, html: string): void {
    container.innerHTML = html;
    const documentOrigin = "https://markdown-document.local/";
    container.querySelectorAll<HTMLElement>("a[href], img[src]").forEach(element => {
      const attribute = element instanceof HTMLImageElement ? "src" : "href";
      const value = element.getAttribute(attribute);
      if (value && !/^(?:[a-z][a-z\d+.-]*:|#|\/\/)/i.test(value)) {
        element.setAttribute(attribute, new URL(value, documentOrigin).href);
      }
    });
  }

  private showWelcome(): void {
    this.mode = "preview";
    this.updateModeButtons();
    const content = this.requireElement("divContent");
    content.className = "welcome-surface";
    content.innerHTML = `
      <section class="welcome">
        <img class="welcome-logo" src="images/Icon.png" alt="" />
        <p class="eyebrow">Local Markdown workspace</p>
        <h1>Markdown Viewer</h1>
        <p class="welcome-copy">Open a Markdown file to preview it, edit the source, and export a clean document.</p>
        <button id="welcomeOpenButton" class="primary-command" type="button" data-open-file>
          <i data-lucide="folder-open" aria-hidden="true"></i>
          Open Markdown File
        </button>
      </section>`;
    content.querySelector("[data-open-file]")?.addEventListener("click", () => this.openFile());
    this.renderIcons();
  }

  private async showAbout(): Promise<void> {
    this.showAlert(`Markdown Viewer ${await hostController.Version()}\nPreview and edit local Markdown files.`, "info");
  }

  private updateModeButtons(): void {
    const preview = this.requireElement<HTMLButtonElement>("btnShowFormatted");
    const edit = this.requireElement<HTMLButtonElement>("btnEditMarkdown");
    const sideBySide = this.requireElement<HTMLButtonElement>("btnSideBySide");
    preview.classList.toggle("active", this.mode === "preview");
    preview.setAttribute("aria-pressed", String(this.mode === "preview"));
    edit.classList.toggle("active", this.mode === "edit" && !this.showingSideBySide);
    edit.setAttribute("aria-pressed", String(this.mode === "edit" && !this.showingSideBySide));
    edit.disabled = !hostController.MarkdownFileName;
    sideBySide.classList.toggle("active", this.mode === "edit" && this.showingSideBySide);
    sideBySide.setAttribute("aria-pressed", String(this.mode === "edit" && this.showingSideBySide));
    sideBySide.disabled = !hostController.MarkdownFileName;
  }

  private editorMarkup(): string {
    return `
      <section class="editor-workspace" aria-label="Markdown editor">
        <div class="editor-toolbar" role="toolbar" aria-label="Markdown formatting" aria-controls="divContent">
          ${this.editorButton("save", "save", "Save changes")}
          <span class="toolbar-divider" aria-hidden="true"></span>
          ${this.editorButton("bold", "bold", "Bold")}
          ${this.editorButton("italic", "italic", "Italic")}
          ${this.editorButton("strike", "strikethrough", "Strikethrough")}
          ${this.editorButton("heading", "heading", "Heading")}
          <span class="toolbar-divider" aria-hidden="true"></span>
          ${this.editorButton("quote", "quote", "Quote")}
          ${this.editorButton("list", "list", "Bulleted list")}
          ${this.editorButton("orderedList", "list-ordered", "Numbered list")}
          ${this.editorButton("code", "code-2", "Inline code")}
          ${this.editorButton("link", "link-2", "Link")}
          ${this.editorButton("image", "image", "Image")}
          ${this.editorButton("table", "braces", "Table")}
          <span class="toolbar-spacer"></span>
          ${this.editorButton("side-by-side", "columns-2", "Toggle side-by-side preview")}
          ${this.editorButton("guide", "help-circle", "Markdown guide")}
        </div>
        <div class="editor-layout">
          <div id="editorPane" class="editor-pane"></div>
          <article id="sidePreview" class="side-preview" aria-label="Formatted preview"></article>
        </div>
      </section>`;
  }

  private editorButton(action: string, icon: string, label: string): string {
    const toggleActions = new Set(["bold", "italic", "strike", "heading", "quote", "list", "orderedList", "code", "link", "side-by-side"]);
    const state = toggleActions.has(action) ? ` aria-pressed="false"` : "";
    return `<button class="icon-button" type="button" data-editor-action="${action}" title="${label}" aria-label="${label}"${state}><i data-lucide="${icon}" aria-hidden="true"></i></button>`;
  }

  private renderIcons(): void {
    createIcons({ icons });
  }

  private onClick(id: string, callback: () => void): void {
    document.getElementById(id)?.addEventListener("click", callback);
  }

  private requireElement<T extends HTMLElement = HTMLElement>(id: string): T {
    const element = document.getElementById(id);
    if (!element) throw new Error(`Missing required element #${id}`);
    return element as T;
  }

  private setText(id: string, text: string): void {
    this.requireElement(id).textContent = text;
  }

  private escapeHtml(value: string): string {
    return value.replace(/[&<>\"']/g, character => ({
      "&": "&amp;",
      "<": "&lt;",
      ">": "&gt;",
      "\"": "&quot;",
      "'": "&#39;"
    })[character] ?? character);
  }
}

window.markdownViewer = new MarkdownViewer();

const showDialogAlert = (message: string, type: AlertType = "info", selfCloseSeconds = 0) => {
  window.markdownViewer.showAlert(message, type, selfCloseSeconds);
};
(window as unknown as { alert: typeof showDialogAlert }).alert = showDialogAlert;
