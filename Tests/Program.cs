using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Xml;
using System.Xml.Linq;
using EQUILayoutStudio;
using EQUILayoutStudio.Models;
using EQUILayoutStudio.Services;

namespace EQUIEditor.RegressionTests;

// Package-free Windows/STA regression runner. Hidden WPF windows exercise the
// real handlers against copied fixtures; no game folder or visible UI is used.
internal static class Program
{
    private static readonly List<(string Name, Action Run)> Tests = new();
    private static string _fixtureFolder = string.Empty;

    [STAThread]
    private static int Main(string[] args)
    {
        _fixtureFolder = Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_fixtureFolder);
        _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

        if (args.Length == 2 && args[0] == "--traversal-case")
            return TraversalRegressionCases.Run(args[1], _fixtureFolder);

        Add("Startup and loaded window show the assembly version", () =>
        {
            var window = new MainWindow();
            Check(window.Title.StartsWith("EQUI Editor " + AppPaths.ProductVersion), "Startup version is stale.");
            Call(window, "LoadFile", WriteFixture());
            Check(window.Title.StartsWith("EQUI Editor " + AppPaths.ProductVersion), "Loaded file version is stale.");
        });
        Add("Existing six self-tests", () =>
        {
            var run = QaSelfTestService.RunAll();
            Check(run.AllPassed && run.Results.Count == 6, string.Join("; ", run.Results.Where(r => !r.Passed).Select(r => r.Details)));
        });
        Add("Buffer ignores newline representation but detects actual edits", () =>
        {
            var buffer = new XmlEditBuffer();
            buffer.Reset("<XML>\r\n</XML>");
            buffer.Update("<XML>\n</XML>");
            Check(!buffer.HasPendingChanges, "Newline representation is not an edit.");
            buffer.Update("<XML>changed</XML>");
            Check(buffer.HasPendingChanges, "Edit was not detected.");
            buffer.Update("<XML>\r\n</XML>");
            Check(!buffer.HasPendingChanges, "Reverting text should clear pending state.");
        });
        Add("Candidate keeps original declaration, comments and unknown XML", () =>
        {
            var current = XDocument.Parse("<?xml version='1.0' encoding='us-ascii'?><XML/>");
            var candidate = XmlEditBuffer.ParseCandidate("<XML><!--keep--><Unknown custom='yes'/></XML>", current);
            Check(candidate.Declaration?.Encoding == "us-ascii", "Encoding declaration lost.");
            Check(candidate.DescendantNodes().OfType<XComment>().Any(), "Comment lost.");
            Check(candidate.Root!.Element("Unknown")?.Attribute("custom")?.Value == "yes", "Unknown XML lost.");
            Check(!current.Root!.Elements().Any(), "Candidate parsing modified current XML.");
            Check(XmlEditBuffer.ParseCandidate("<?xml version='1.0' encoding='utf-8'?><XML/>", current).Declaration?.Encoding == "utf-8", "Explicit declaration ignored.");
        });
        Add("Candidate does not resolve external DTDs", () =>
        {
            var candidate = XmlEditBuffer.ParseCandidate("<!DOCTYPE XML SYSTEM 'file:///Z:/does-not-exist.dtd'><XML/>", new XDocument(new XElement("XML")));
            Check(candidate.DocumentType is not null, "DOCTYPE metadata lost.");
        });
        Add("Typing marks pending/title without modifying model", () =>
        {
            var window = Window();
            var original = Document(window).ToString();
            Edit(window, "Changed");
            Check(Buffer(window).HasPendingChanges && window.Title.EndsWith(" *"), "Missing pending indication.");
            Check(Document(window).ToString() == original, "Typing changed applied XML.");
        });
        Add("Save applies pending text and writes it to disk", () =>
        {
            var window = Window();
            Edit(window, "Saved text");
            Check((bool)Call(window, "SaveCurrentFile")!, "Save failed.");
            var saved = EqXmlInspector.LoadDocument(Field<string>(window, "_currentFilePath"));
            Check(LabelText(saved) == "Saved text", "Pending text missing from disk.");
            Check(!Buffer(window).HasPendingChanges && !Field<bool>(window, "_hasUnsavedChanges"), "Successful save left dirty state.");
            Check(saved.Declaration?.Encoding == "us-ascii", "Save changed declaration encoding.");
        });
        Add("Export applies pending text without marking document saved", () =>
        {
            var window = Window();
            Edit(window, "Exported text");
            Call(window, "SaveCopyToExports");
            var name = Path.GetFileNameWithoutExtension(Field<string>(window, "_currentFilePath"));
            var exported = Directory.GetFiles(AppPaths.ExportsFolder, name + "_export_*.xml").Single();
            Check(LabelText(EqXmlInspector.LoadDocument(exported)) == "Exported text", "Export omitted pending text.");
            Check(LabelText(EqXmlInspector.LoadDocument(Field<string>(window, "_currentFilePath"))) == "QA Label", "Export overwrote source.");
            Check(Field<bool>(window, "_hasUnsavedChanges"), "Export incorrectly marked source as saved.");
        });
        Add("Invalid text blocks Save, Save As and export without losing buffer/history", () =>
        {
            var window = Window();
            var path = Field<string>(window, "_currentFilePath");
            var bytes = File.ReadAllBytes(path);
            var previous = Document(window);
            Field<Stack<string>>(window, "_redoStack").Push("existing redo");
            SetText(window, "<XML><broken>");
            var text = Text(window);
            Check(!(bool)Call(window, "SaveCurrentFile")!, "Invalid save succeeded.");
            Call(window, "SaveCurrentFileAs"); // Must return before opening a file dialog.
            var exportsBefore = Directory.GetFiles(AppPaths.ExportsFolder).Length;
            Call(window, "SaveCopyToExports");
            Check(Directory.GetFiles(AppPaths.ExportsFolder).Length == exportsBefore, "Invalid export wrote a file.");
            Check(bytes.SequenceEqual(File.ReadAllBytes(path)), "Invalid XML overwrote disk.");
            Check(ReferenceEquals(previous, Document(window)) && Text(window) == text && Buffer(window).HasPendingChanges, "Invalid apply lost document/text.");
            Check(Field<Stack<string>>(window, "_undoStack").Count == 0 && Field<Stack<string>>(window, "_redoStack").Peek() == "existing redo", "Failed parse changed history.");
        });
        Add("Empty XML is retained and blocks Save", () =>
        {
            var window = Window();
            SetText(window, string.Empty);
            Check(!(bool)Call(window, "SaveCurrentFile")!, "Empty editor allowed stale save.");
            Check(Buffer(window).HasPendingChanges && Text(window) == string.Empty, "Empty pending buffer lost.");
        });
        Add("Selection and automatic refresh keep pending XML", () =>
        {
            var window = Window();
            Edit(window, "Keep text");
            var text = Text(window);
            Call(window, "SelectSingleElement", Document(window).Descendants("Label").First(), true, true);
            Call(window, "RefreshXmlEditor", false, false);
            Call(window, "MarkDirty", "test applied-model notification");
            Check(Text(window) == text && Buffer(window).HasPendingChanges, "Selection/refresh overwrote pending text.");
        });
        Add("Visual mutation entry points pause while text is pending", () =>
        {
            var window = Window();
            Call(window, "SelectSingleElement", Document(window).Descendants("Label").First(), true, true);
            Edit(window, "Keep text");
            var original = Document(window).ToString();
            Call(window, "NudgeSelected", 5, 5);
            Call(window, "BulkMove", 5, 5);
            Call(window, "DuplicateSelected");
            Call(window, "ApplyEditedXmlProperty", new PropertyRow { Property = "Text", Value = "unwanted" });
            Call(window, "ApplyLayout_Click", window, new RoutedEventArgs());
            Call(window, "DeleteSelected"); // Must not open a deletion dialog.
            Call(window, "CommentOutSelected");
            Check(Document(window).ToString() == original && Buffer(window).HasPendingChanges, "Visual command changed applied XML.");
            Check(Field<Stack<string>>(window, "_undoStack").Count == 0, "Blocked command changed history.");
        });
        Add("Theme changes preserve pending text and the editor FlowDocument", () =>
        {
            var window = Window();
            Edit(window, "Theme text");
            var editor = Field<RichTextBox>(window, "XmlCodeEditor");
            var flow = editor.Document;
            var text = Text(window);
            Call(window, "ApplyUiTheme", true);
            Call(window, "ApplyUiTheme", false);
            Check(ReferenceEquals(flow, editor.Document) && Text(window) == text && Buffer(window).HasPendingChanges, "Theme rebuilt pending editor content.");
        });
        Add("Failed preview rebuild retains previous document, pending text and history", () =>
        {
            var window = Window();
            Edit(window, "Uncommitted candidate");
            var previous = Document(window);
            var text = Text(window);
            var grid = Field<DataGrid>(window, "PropertyGrid");
            // Inject a UI rebuild failure after parsing, before committing history.
            window.GetType().GetField("PropertyGrid", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, null);
            try
            {
                Check(!(bool)Call(window, "TryApplyPendingXmlEdits")!, "UI failure was treated as successful Apply.");
                Check(ReferenceEquals(previous, Document(window)) && Text(window) == text && Buffer(window).HasPendingChanges, "Failed rebuild lost the valid document or buffer.");
                Check(Field<Stack<string>>(window, "_undoStack").Count == 0, "Failed rebuild created history.");
            }
            finally { window.GetType().GetField("PropertyGrid", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(window, grid); }
        });
        Add("Explicit discard restores applied text without clearing model dirty state", () =>
        {
            var window = Window();
            Call(window, "NudgeSelected", 1, 0);
            Edit(window, "Discard me");
            Call(window, "RefreshXmlEditor", false, true);
            Check(!Buffer(window).HasPendingChanges && !Text(window).Contains("Discard me"), "Discard failed.");
            Check(Field<bool>(window, "_hasUnsavedChanges"), "Discard cleared applied edits.");
        });
        Add("Document Undo/Redo pauses pending text, then restores applied versions", () =>
        {
            var window = Window();
            Edit(window, "Version two");
            Check((bool)Call(window, "TryApplyPendingXmlEdits")!, "Apply failed.");
            Edit(window, "Pending third");
            Call(window, "Undo");
            Call(window, "Redo");
            Check(LabelText(Document(window)) == "Version two" && Text(window).Contains("Pending third"), "History overwrote pending text.");
            Call(window, "RefreshXmlEditor", false, true);
            Call(window, "Undo");
            Check(LabelText(Document(window)) == "QA Label", "Undo did not restore previous document.");
            Check(Document(window).Declaration?.Encoding == "us-ascii", "Undo lost declaration.");
            var index = Field<Dictionary<string, XElement>>(window, "_localItemElementIndex");
            Check(index.Values.All(e => ReferenceEquals(e.Document, Document(window))), "Undo left old document indexes.");
            Call(window, "Redo");
            Check(LabelText(Document(window)) == "Version two" && !Buffer(window).HasPendingChanges, "Redo failed.");
        });
        Add("Navigation Cancel and failed Save retain current file and pending text", () =>
        {
            var window = Window();
            SetText(window, "<XML>");
            var original = Document(window);
            Check(!(bool)Call(window, "ResolveUnsavedChangesChoice", MessageBoxResult.Cancel)!, "Cancel allowed navigation.");
            Check(!(bool)Call(window, "ResolveUnsavedChangesChoice", MessageBoxResult.Yes)!, "Failed Save allowed navigation.");
            Check(ReferenceEquals(original, Document(window)) && Buffer(window).HasPendingChanges, "Cancelled navigation lost edits.");
        });
        Add("Navigation Save persists pending XML before continuing", () =>
        {
            var window = Window();
            Edit(window, "Before navigation");
            Check((bool)Call(window, "ResolveUnsavedChangesChoice", MessageBoxResult.Yes)!, "Successful save blocked navigation.");
            Check(LabelText(EqXmlInspector.LoadDocument(Field<string>(window, "_currentFilePath"))) == "Before navigation", "Navigation omitted pending XML.");
        });
        Add("Navigation Discard clears pending text only when replacement loads", () =>
        {
            var window = Window();
            Edit(window, "Discard on navigation");
            Check((bool)Call(window, "ResolveUnsavedChangesChoice", MessageBoxResult.No)!, "Discard blocked navigation.");
            Check(Buffer(window).HasPendingChanges, "Choice erased text before a replacement loaded.");
            var path = WriteFixture();
            Call(window, "LoadFile", path);
            Check(!Buffer(window).HasPendingChanges && !Text(window).Contains("Discard on navigation"), "Replacement retained wrong buffer.");
        });

        ResourceEditingRegressionCases.Register(Add, _fixtureFolder);
        RenderingBaselineCases.Register(Add, _fixtureFolder);

        Add("New layout and tri-state controls preserve pending XML, history and save/reload", () =>
        {
            var window = Window();
            var label = Document(window).Descendants("Label").First();
            Call(window, "SelectSingleElement", label, false, true);
            Field<CheckBox>(window, "RelativePositionCheckBox").IsChecked = true;
            Field<CheckBox>(window, "AlignCenterCheckBox").IsChecked = false;
            Field<TextBox>(window, "TextOffsetXTextBox").Text = "7";
            Edit(window, "Pending edit");
            Call(window, "ApplyLayout_Click", null!, new RoutedEventArgs());
            Check(Buffer(window).HasPendingChanges && label.Element("TextOffsetX") is null, "New controls bypassed pending XML protection.");
            Call(window, "RefreshXmlEditor", false, true);
            // Selection/editor refresh may reset fields. Select the applied element and set them again deliberately.
            label = Document(window).Descendants("Label").First();
            Call(window, "SelectSingleElement", label, false, true);
            Field<CheckBox>(window, "RelativePositionCheckBox").IsChecked = true;
            Field<CheckBox>(window, "AlignCenterCheckBox").IsChecked = false;
            Field<TextBox>(window, "TextOffsetXTextBox").Text = "7";
            Call(window, "ApplyLayout_Click", null!, new RoutedEventArgs());
            label = Document(window).Descendants("Label").First();
            Check(label.Element("RelativePosition")?.Value == "true" && label.Element("AlignCenter")?.Value == "false" && label.Element("TextOffsetX")?.Value == "7", "New controls failed to write expected XML.");
            Call(window, "Undo");
            Check(Document(window).Descendants("Label").First().Element("TextOffsetX") is null, "Undo did not restore original controls.");
            Call(window, "Redo");
            Check(Document(window).Descendants("Label").First().Element("TextOffsetX")?.Value == "7", "Redo did not restore controls.");
            label = Document(window).Descendants("Label").First();
            Call(window, "SelectSingleElement", label, false, true);
            Field<CheckBox>(window, "RelativePositionCheckBox").IsChecked = null;
            Call(window, "ApplyLayout_Click", null!, new RoutedEventArgs());
            Check(Document(window).Descendants("Label").First().Element("RelativePosition") is null, "Indeterminate should remove explicit setting.");
            Check((bool)Call(window, "SaveCurrentFile")!, "Save failed.");
            var saved = EqXmlInspector.LoadDocument(Field<string>(window, "_currentFilePath")).Descendants("Label").First();
            Check(saved.Element("RelativePosition") is null && saved.Element("AlignCenter")?.Value == "false" && saved.Element("TextOffsetX")?.Value == "7", "Saved/reloaded settings differ.");
        });

        foreach (var name in TraversalRegressionCases.Names)
            Add("Isolated traversal: " + name, () => TraversalRegressionCases.RunIsolated(name));

        var failed = 0;
        foreach (var test in Tests)
        {
            try { test.Run(); Console.WriteLine("PASS " + test.Name); }
            catch (Exception ex) { failed++; Console.WriteLine("FAIL " + test.Name + ": " + ex); }
        }
        Console.WriteLine($"{Tests.Count - failed} passed, {failed} failed.");
        return failed == 0 ? 0 : 1;
    }

    private static void Add(string name, Action test) => Tests.Add((name, test));
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static MainWindow Window()
    {
        var window = new MainWindow();
        Call(window, "LoadFile", WriteFixture());
        Check(Document(window).Root is not null, "Fixture failed to load.");
        return window;
    }
    private static string WriteFixture()
    {
        var path = Path.Combine(_fixtureFolder, Guid.NewGuid().ToString("N") + ".xml");
        File.WriteAllText(path, QaSelfTestService.ValidXml);
        return path;
    }
    private static void Edit(MainWindow window, string text) => SetText(window, Text(window).Replace("QA Label", text).Replace("Version two", text));
    private static void SetText(MainWindow window, string text)
    {
        var editor = Field<RichTextBox>(window, "XmlCodeEditor");
        new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text = text;
    }
    private static string Text(MainWindow window) => (string)Call(window, "GetXmlEditorText")!;
    private static string LabelText(XDocument doc) => doc.Descendants("Label").First().Element("Text")!.Value;
    private static XDocument Document(MainWindow window) => Field<XDocument>(window, "_document");
    private static XmlEditBuffer Buffer(MainWindow window) => Field<XmlEditBuffer>(window, "_xmlEditBuffer");
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance)!;
    private static object? Call(object instance, string method, params object[] args)
    {
        try { return instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null) { throw ex.InnerException; }
    }
}
