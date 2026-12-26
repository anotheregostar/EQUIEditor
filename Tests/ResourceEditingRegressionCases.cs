using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using EQUILayoutStudio;
using EQUILayoutStudio.Models;
using EQUILayoutStudio.Services;

namespace EQUIEditor.RegressionTests;

internal static class ResourceEditingRegressionCases
{
    public static void Register(Action<string, Action> add, string fixtureFolder)
    {
        add("Ordinary rename replaces disk snapshot in lookup, reports, history and saved XML", () =>
        {
            var window = Load(fixtureFolder);
            var definition = Document(window).Descendants("TextureInfo").Single();
            Select(window, definition);
            Edit(window, "item", "Renamed");
            Check(ReferenceEquals(Resolve(window, "Renamed"), definition), "New name did not resolve to the live element.");
            // ScreenID still makes the old key valid until that field is edited too.
            Edit(window, "ScreenID", "Renamed");
            Check(Resolve(window, "Local") is null, "Old disk copy resurrected the renamed definition.");
            Check(Report(window).Any(r => r.Kind == "Definition" && r.Name == "Renamed" && ReferenceEquals(r.Element, definition)), "Report omitted live edit or replaced its identity.");
            Check(!Report(window).Any(r => r.Kind == "Definition" && r.Name == "Local"), "Report retained stale disk snapshot.");
            Call(window, "Undo");
            Check(Resolve(window, "Local")?.Document == Document(window), "Undo failed to rebind the old ScreenID.");
            Call(window, "Redo");
            Check(Resolve(window, "Local") is null && Resolve(window, "Renamed")?.Document == Document(window), "Redo kept stale lookup state.");
            Check(!EqXmlInspector.ValidateDocument(Document(window)).Any(i => i.Severity is "Warning" or "Error"), "Save fixture unexpectedly needs validation confirmation.");
            Check((bool)Call(window, "SaveCurrentFile")!, "Save failed.");
            var path = Field<string>(window, "_currentFilePath");
            Call(window, "LoadFile", path);
            Check(Resolve(window, "Renamed")?.Document == Document(window) && Resolve(window, "Local") is null, "Save/reload lost rename.");
        });

        add("Ordinary texture edit refreshes cached pixels, trace and undo/redo", () =>
        {
            var window = Load(fixtureFolder);
            var texture = Document(window).Descendants("TextureInfo").Single();
            Select(window, texture);
            Check(Pixel(window, texture)[2] == 255, "Initial red texture missing.");
            Edit(window, "Texture", "missing.png");
            Check(Call(window, "TryResolveTextureImage", texture, new ReferenceTraversal("Test missing image")) is null, "Missing texture unexpectedly resolved.");
            Edit(window, "Texture", "blue.png");
            Check(Pixel(window, texture)[0] == 255 && Pixel(window, texture)[2] == 0, "Texture edit retained red cached image.");
            Check(Path.GetFileName((string)Call(window, "FindResolvedTextureFile", texture)!) == "blue.png", "Trace retained old texture path.");
            Call(window, "Undo");
            texture = Document(window).Descendants("TextureInfo").Single();
            Check(Call(window, "TryResolveTextureImage", texture, new ReferenceTraversal("Test undo missing")) is null, "Undo did not restore missing texture.");
            Call(window, "Undo");
            texture = Document(window).Descendants("TextureInfo").Single();
            Check(Pixel(window, texture)[2] == 255, "Undo retained blue cached image.");
            Call(window, "Redo");
            Call(window, "Redo");
            texture = Document(window).Descendants("TextureInfo").Single();
            Check(Pixel(window, texture)[0] == 255, "Redo retained red cached image.");
        });

        add("Ordinary layout rename and duplicate refresh reference identities", () =>
        {
            var window = Load(fixtureFolder);
            var label = Document(window).Descendants("Label").Single();
            Select(window, label);
            Field<TextBox>(window, "ItemNameTextBox").Text = "LabelRenamed";
            Field<TextBox>(window, "ScreenIdTextBox").Text = "LabelRenamed";
            Call(window, "ApplyLayout_Click", null, new RoutedEventArgs());
            Check(ReferenceEquals(Resolve(window, "LabelRenamed"), label) && Resolve(window, "Child") is null, "Layout rename kept stale keys.");
            Call(window, "DuplicateSelected");
            var duplicate = Field<XElement>(window, "_selectedElement");
            Check(!ReferenceEquals(label, duplicate) && ReferenceEquals(Resolve(window, duplicate.Attribute("item")!.Value), duplicate), "Duplicate missing from lookup.");
            Call(window, "Undo");
            Check(Document(window).Descendants("Label").Count() == 1, "Undo retained duplicate.");
            Call(window, "Redo");
            Check(Document(window).Descendants("Label").Count() == 2, "Redo lost duplicate.");
            Select(window, Document(window).Descendants("Screen").Single());
            Edit(window, "item", "OwnerRenamed");
            Check(Field<ComboBox>(window, "ScreenSelectorComboBox").Items.Cast<ComboBoxItem>().Any(item => item.Content.ToString()!.Contains("OwnerRenamed")), "Preview targets retained the old screen name.");
        });

        add("Ordinary reference repair clears texture traversal warning and negative cache", () =>
        {
            var window = Load(fixtureFolder);
            Document(window).Root!.Add(XElement.Parse("<Ui2DAnimation item='A'><Animation>B</Animation></Ui2DAnimation>"),
                XElement.Parse("<Ui2DAnimation item='B'><Animation>A</Animation></Ui2DAnimation>"));
            var b = Resolve(window, "B")!;
            Select(window, b);
            Call(window, "FindResolvedTextureFile", b);
            Check(Field<List<ValidationIssue>>(window, "_textureTraversalIssues").Any(i => i.Message.Contains("ReferenceCycle")), "Cycle warning missing.");
            Edit(window, "Animation", "Local");
            Check(Pixel(window, b)[2] == 255, "Repaired reference retained negative cache.");
            Check(!Field<List<ValidationIssue>>(window, "_textureTraversalIssues").Any(), "Repaired reference retained traversal warnings.");
            Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Collapsed, "Incomplete inspection notice survived repair.");
        });

        add("Removed and commented definitions cannot resolve through active disk copies", () =>
        {
            var window = Load(fixtureFolder);
            var texture = Document(window).Descendants("TextureInfo").Single();
            texture.Remove();
            Check(Resolve(window, "Local") is null, "Removed definition resolved through stale disk copy.");
            var label = Document(window).Descendants("Label").Single();
            Select(window, label);
            Call(window, "SmartCommentSelected_Click", null, new RoutedEventArgs());
            Check(Resolve(window, "Child") is null, "Commented definition still resolves.");
            Call(window, "Undo");
            Check(Resolve(window, "Child")?.Document == Document(window), "Undo did not restore live definition.");
        });

        add("Foreign resource inspection blocks property, layout and command mutations", () =>
        {
            var window = Load(fixtureFolder);
            var resource = Resolve(window, "External")!;
            Select(window, resource);
            var active = Document(window).ToString();
            var foreign = resource.Document!.ToString();
            var history = Field<Stack<string>>(window, "_undoStack").Count;
            Check(Field<DataGrid>(window, "PropertyGrid").IsReadOnly && Field<TextBox>(window, "ItemNameTextBox").IsReadOnly, "Resource fields remain editable.");
            Check(Field<TextBlock>(window, "SelectionOwnershipText").Text.Contains("Read-only resource:"), "Missing read-only notice.");
            Check(Field<Button>(window, "OpenResourceSourceButton").IsEnabled, "Source file affordance disabled.");
            Edit(window, "Texture", "blue.png");
            Call(window, "ApplyLayout_Click", null, new RoutedEventArgs());
            Call(window, "DuplicateSelected");
            Call(window, "NudgeSelected", 2, 3);
            Call(window, "BulkMove", 2, 3);
            Call(window, "DeleteSelected");
            Call(window, "CommentOutSelected");
            Call(window, "CreateNewElement", "Label");
            Call(window, "PickTextColor_Click", null, new RoutedEventArgs());
            Check(Document(window).ToString() == active && resource.Document.ToString() == foreign, "Blocked command modified XML.");
            Check(!Field<bool>(window, "_hasUnsavedChanges") && Field<Stack<string>>(window, "_undoStack").Count == history, "Blocked commands altered dirty/history state.");
        });

        add("Foreign and stale Pieces rows cannot bypass active selection ownership", () =>
        {
            var window = Load(fixtureFolder);
            var screen = Document(window).Descendants("Screen").Single();
            Select(window, screen);
            var foreign = Resolve(window, "External")!;
            var piece = new XElement("Pieces", "Child");
            var comment = new XComment("<Label item='Unsavable'/>");
            foreign.Add(piece, new XElement("Pieces", "Other"), comment);
            var before = foreign.Document!.ToString();
            var active = Document(window).ToString();
            var pieceRow = new PiecesReference { Name = "Child", PieceElement = piece };
            var pieces = Field<DataGrid>(window, "IncludedPiecesGrid");
            pieces.ItemsSource = new[] { pieceRow };
            pieces.SelectedItem = pieceRow;
            Call(window, "RemoveSelectedPiece_Click", null, new RoutedEventArgs());
            var smartRow = new SmartToolResultRow { XmlElement = piece };
            var smartPieces = Field<DataGrid>(window, "SmartPiecesGrid");
            smartPieces.ItemsSource = new[] { smartRow };
            smartPieces.SelectedItem = smartRow;
            Call(window, "MoveSelectedPieceReference", 1);
            var commentRow = new CommentedElementRow { Comment = comment };
            var comments = Field<DataGrid>(window, "CommentedElementsGrid");
            comments.ItemsSource = new[] { commentRow };
            comments.SelectedItem = commentRow;
            Call(window, "RestoreSelectedCommentedElement");
            Check(!(bool)Call(window, "SaveUndoSnapshot", "foreign target", new XObject[] { foreign })!, "Foreign operation target accepted.");
            Call(window, "Undo"); // No history; must stay harmless.
            Check(foreign.Document.ToString() == before && Document(window).ToString() == active, "Foreign row command modified XML.");
            var detached = new XElement("Pieces", "Child");
            Check(!(bool)Call(window, "SaveUndoSnapshot", "detached target", new XObject[] { detached })!, "Detached operation target accepted.");
            var selections = Field<HashSet<XElement>>(window, "_selectedElements");
            selections.Add(foreign);
            Call(window, "NudgeSelected", 5, 5);
            Check(!Field<bool>(window, "_hasUnsavedChanges"), "Mixed selection partially modified active XML.");
        });

        add("Resource source opens as an editable active document", () =>
        {
            var window = Load(fixtureFolder);
            var resource = Resolve(window, "External")!;
            Select(window, resource);
            var source = resource.Ancestors("ResourceFile").Single().Attribute("path")!.Value;
            Call(window, "OpenResourceSource_Click", null, new RoutedEventArgs());
            Check(Field<string>(window, "_currentFilePath") == source, "Wrong resource source opened.");
            var live = Resolve(window, "External")!;
            Check(ReferenceEquals(live.Document, Document(window)), "Source still resolves to copied resource.");
            Select(window, live);
            Check(!Field<DataGrid>(window, "PropertyGrid").IsReadOnly, "Source remained read-only.");
            Edit(window, "Texture", "blue.png");
            Check(live.Element("Texture")!.Value == "blue.png" && Field<bool>(window, "_hasUnsavedChanges"), "Opened source cannot be edited.");
        });

        add("Replacing document detaches change observer from previous model", () =>
        {
            var window = Load(fixtureFolder);
            var old = Document(window);
            Select(window, old.Descendants("Label").Single());
            Edit(window, "Text", "Changed");
            Call(window, "Undo");
            old.Root!.Add(new XElement("Label", new XAttribute("item", "Ghost")));
            Check(!Field<bool>(window, "_derivedStateInvalid") && Resolve(window, "Ghost") is null, "Old document still invalidates current state.");
            Check(Report(window).All(row => row.Element?.Document != old), "Report retained previous model.");
        });
    }

    private static MainWindow Load(string root)
    {
        var folder = Path.Combine(root, "resources-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        WritePixel(Path.Combine(folder, "red.png"), new byte[] { 0, 0, 255, 255 });
        WritePixel(Path.Combine(folder, "blue.png"), new byte[] { 255, 0, 0, 255 });
        var path = Path.Combine(folder, "EQUI_Active.xml");
        File.WriteAllText(path, "<XML><TextureInfo item='Local'><ScreenID>Local</ScreenID><Location><X>0</X><Y>0</Y></Location><Size><CX>1</CX><CY>1</CY></Size><Texture>red.png</Texture></TextureInfo><Screen item='Owner'><Size><CX>120</CX><CY>90</CY></Size><Pieces>Child</Pieces></Screen><Label item='Child'><ScreenID>Child</ScreenID><Location><X>1</X><Y>1</Y></Location><Size><CX>20</CX><CY>15</CY></Size><Text>Child text</Text></Label></XML>");
        File.WriteAllText(Path.Combine(folder, "EQUI_Resources.xml"), "<XML><TextureInfo item='External'><Texture>red.png</Texture></TextureInfo></XML>");
        var window = new MainWindow();
        Call(window, "LoadFile", path);
        Check(Document(window).Descendants("TextureInfo").Any(), "Resource fixture failed to load.");
        return window;
    }

    private static void WritePixel(string path, byte[] pixel)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, pixel, 4)));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private static byte[] Pixel(MainWindow window, XElement element)
    {
        var image = (BitmapSource)Call(window, "TryResolveTextureImage", element, new ReferenceTraversal("Test image"))!;
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixels = new byte[4];
        converted.CopyPixels(pixels, 4, 0);
        return pixels;
    }
    private static IEnumerable<TextureTemplateRow> Report(MainWindow window) => Field<DataGrid>(window, "TextureTemplateGrid").ItemsSource.Cast<TextureTemplateRow>();
    private static void Select(MainWindow window, XElement element) => Call(window, "SelectSingleElement", element, false, true);
    private static void Edit(MainWindow window, string name, string value) => Call(window, "ApplyEditedXmlProperty", new PropertyRow { Property = name, Value = value });
    private static XElement? Resolve(MainWindow window, string name) => (XElement?)Call(window, "ResolveItemElement", name);
    private static XDocument Document(MainWindow window) => Field<XDocument>(window, "_document");
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance)!;
    private static object? Call(object instance, string method, params object?[] args)
    {
        var target = instance.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length
                && m.GetParameters().Select((p, i) => args[i] is null || p.ParameterType.IsInstanceOfType(args[i])).All(v => v));
        try { return target.Invoke(instance, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null) { throw ex.InnerException; }
    }
}
