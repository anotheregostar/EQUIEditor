using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml.Linq;
using EQUILayoutStudio;
using EQUILayoutStudio.Models;
using EQUILayoutStudio.Services;

namespace EQUIEditor.RegressionTests;

internal static class TraversalRegressionCases
{
    public static readonly string[] Names =
    {
        "layout-self", "layout-indirect", "size-cycle", "tab-size-cycle", "tile-cycle", "linear-cycle",
        "shared-definition", "shared-graph", "deep-layout", "deep-size", "work-budget", "guard-lifecycle",
        "texture-cycle", "texture-deep", "texture-shared-fallback", "bundled-geometry", "window-cycle"
    };

    public static void RunIsolated(string name)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Missing test host path.");
        var start = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (string.Equals(Path.GetFileNameWithoutExtension(executable), "dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        start.ArgumentList.Add("--traversal-case");
        start.ArgumentList.Add(name);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start isolated case.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(30_000))
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new InvalidOperationException(name + " timed out after 30 seconds.");
        }
        Check(process.ExitCode == 0, name + " exited " + process.ExitCode + ": " + output.GetAwaiter().GetResult() + errors.GetAwaiter().GetResult());
    }

    public static int Run(string name, string folder)
    {
        try
        {
            switch (name)
            {
                case "layout-self":
                    CheckCycle(Doc(Control("Screen", "A", "<Pieces>A</Pieces><Pieces>Good</Pieces>"), Good()), "Layout");
                    break;
                case "layout-indirect":
                    CheckCycle(Doc(Control("Screen", "A", "<Pieces>B</Pieces><Pieces>Good</Pieces>"), Control("Page", "B", "<Pieces>A</Pieces>"), Good()), "Layout");
                    break;
                case "size-cycle":
                    CheckCycle(Doc(Control("Screen", "A", "<Pieces>B</Pieces><Pieces>Good</Pieces>", false), Control("Screen", "B", "<Pieces>A</Pieces>", false), Good()), "Size inference");
                    break;
                case "tab-size-cycle":
                    CheckCycle(Doc(Control("TabBox", "A", "<Pages>B</Pages><Pieces>Good</Pieces>", false), Control("Page", "B", "<Pieces>A</Pieces>", false), Good()), "Size inference");
                    break;
                case "tile-cycle":
                    CheckCycle(Doc(Control("Screen", "Root", "<Pieces>A</Pieces>"), Control("TileLayoutBox", "A", "<Pieces>A</Pieces><Pieces>Good</Pieces>"), Good()), "Layout");
                    break;
                case "linear-cycle":
                    foreach (var type in new[] { "VerticalLayoutBox", "HorizontalLayoutBox" })
                        CheckCycle(Doc(Control("Screen", "Root", "<Pieces>A</Pieces>"), Control(type, "A", "<Pieces>A</Pieces><Pieces>Good</Pieces>"), Good()), "Layout");
                    break;
                case "shared-definition":
                {
                    var doc = Doc(Control("Screen", "Root", "<Pieces>L</Pieces><Pieces>R</Pieces>", false),
                        Control("Screen", "L", "<Pieces>Good</Pieces>", false), Control("Screen", "R", "<Pieces>Good</Pieces>", false), Good());
                    var issues = new List<ValidationIssue>();
                    var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
                    Check(issues.Count == 0 && visuals.Count == 4, "Shared definition was treated as a cycle or changed emitted-instance policy.");
                    Check(visuals.Single(v => v.ItemName == "Good").Width == 12, "Shared leaf geometry changed.");
                    break;
                }
                case "shared-graph":
                {
                    // Thirty layers of shared diamonds would be exponential without
                    // per-preview size memoization and single-definition expansion.
                    var nodes = new List<string>();
                    for (var i = 0; i < 30; i++)
                    {
                        var children = i == 29 ? "<Pieces>Good</Pieces>" : $"<Pieces>L{i + 1}</Pieces><Pieces>R{i + 1}</Pieces>";
                        nodes.Add(Control("Screen", "L" + i, children, false));
                        nodes.Add(Control("Screen", "R" + i, children, false));
                    }
                    nodes.Add(Good());
                    var doc = Doc(nodes.ToArray());
                    var issues = new List<ValidationIssue>();
                    var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
                    Check(issues.Count == 0 && visuals.Count == 60, "Shared graph hit a false cycle/work/depth limit.");
                    break;
                }
                case "deep-layout": CheckDeepLayout(folder, inferSize: false); break;
                case "deep-size": CheckDeepLayout(folder, inferSize: true); break;
                case "work-budget":
                {
                    var doc = Doc(Control("Screen", "Root", string.Concat(Enumerable.Repeat("<Pieces>Good</Pieces>", ReferenceTraversal.DefaultMaximumVisits + 100))), Good());
                    var issues = new List<ValidationIssue>();
                    var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
                    Check(issues.Any(i => i.Message.Contains("ReferenceWorkLimit")), "Work limit was not reported.");
                    Check(!issues.Any(i => i.Message.Contains("ReferenceCycle")) && visuals.Count == 2, "Repeated references were classified as cycles.");
                    break;
                }
                case "guard-lifecycle": CheckGuardLifecycle(); break;
                case "texture-cycle": CheckTextureCycle(folder); break;
                case "texture-deep": CheckTextureDeep(folder); break;
                case "texture-shared-fallback": CheckTextureSharedFallback(folder); break;
                case "bundled-geometry": CheckBundledGeometry(); break;
                case "window-cycle":
                {
                    var doc = Doc(Control("Screen", "A", "<Pieces>B</Pieces><Pieces>Good</Pieces>"), Control("Page", "B", "<Pieces>A</Pieces>"), Good());
                    var window = LoadWindow(doc, folder);
                    Check(((IEnumerable<ValidationIssue>)Field<DataGrid>(window, "ValidationGrid").ItemsSource).Any(i => i.Message.Contains("ReferenceCycle")), "Cycle was absent from Validation.");
                    Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Visible, "Missing partial-preview notice.");
                    Check(Field<Dictionary<XElement, EqVisualElement>>(window, "_visualsByElement").Values.Any(v => v.ItemName == "Good"), "Valid sibling disappeared from actual preview.");
                    Invoke(window, "RenderPreview", Field<XDocument>(window, "_document").Root!.Elements().First(), null);
                    Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Visible, "Warnings disappeared on repeat render.");
                    var editor = Field<RichTextBox>(window, "XmlCodeEditor");
                    new TextRange(editor.Document.ContentStart, editor.Document.ContentEnd).Text = QaSelfTestService.ValidXml;
                    Check(Invoke(window, "TryApplyPendingXmlEdits") is true, "Could not apply repaired XML.");
                    Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Collapsed, "Cycle warning survived a successful XML repair.");
                    var validPath = Path.Combine(folder, "clean.xml");
                    File.WriteAllText(validPath, QaSelfTestService.ValidXml);
                    Invoke(window, "LoadFile", validPath);
                    Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Collapsed, "Previous file's warning leaked into clean file.");
                    break;
                }
                default: throw new ArgumentException("Unknown isolated case " + name);
            }
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    private static void CheckCycle(XDocument doc, string scope)
    {
        var original = doc.ToString(SaveOptions.DisableFormatting);
        var issues = new List<ValidationIssue>();
        var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
        Check(issues.Any(i => i.Message.Contains("ReferenceCycle") && i.Message.Contains(scope)), "Expected cycle diagnostic missing: " + scope);
        Check(issues.Any(i => i.Message.Contains("A") && i.Message.Contains(" -> ")), "Missing readable reference chain.");
        Check(visuals.Any(v => v.ItemName == "Good"), "Traversal skipped valid sibling after a cycle.");
        Check(doc.ToString(SaveOptions.DisableFormatting) == original, "Traversal changed XML.");
    }

    private static void CheckDeepLayout(string folder, bool inferSize)
    {
        var count = ReferenceTraversal.DefaultMaximumDepth + 40;
        var doc = new XDocument(new XElement("XML", Enumerable.Range(0, count).Select(i => XElement.Parse(Control("Screen", "N" + i,
            i + 1 < count ? $"<Pieces>N{i + 1}</Pieces>" : "<Pieces>Good</Pieces>", !inferSize))), XElement.Parse(Good())));
        var issues = new List<ValidationIssue>();
        var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
        Check(issues.Any(i => i.Message.Contains("ReferenceDepthLimit")), "Deep chain was not bounded.");
        Check(!issues.Any(i => i.Message.Contains("ReferenceCycle")), "Deep acyclic chain reported as cycle.");
        Check(visuals.Count <= ReferenceTraversal.DefaultMaximumDepth, "Depth bound failed.");
        // Also exercise hierarchy building and owner selection used during real loads.
        if (!inferSize)
        {
            var window = LoadWindow(doc, folder);
            Invoke(window, "SelectSingleElement", Field<XDocument>(window, "_document").Descendants("Screen").Last(), true, true);
            Check(Field<TextBlock>(window, "ReferenceTraversalNotice").Visibility == Visibility.Visible, "Deep hierarchy warning not visible.");
        }
    }

    private static void CheckGuardLifecycle()
    {
        var a = new XElement("Screen", new XAttribute("item", "A"));
        var b = new XElement("Page", new XAttribute("item", "B"));
        var issues = new List<ValidationIssue>();
        var traversal = new ReferenceTraversal("Test", issues, maximumDepth: 2, maximumVisits: 4);
        using (var first = traversal.Enter(a))
        {
            Check(first is not null && traversal.Enter(a) is null, "Self cycle not stopped.");
            using var second = traversal.Enter(b);
            Check(second is not null && traversal.Enter(new XElement("Label")) is null, "Depth limit failed.");
        }
        using (var revisit = traversal.Enter(a)) Check(revisit is not null, "Exited path was not released.");
        using (var revisit = traversal.Enter(b)) Check(revisit is not null, "Shared branch blocked.");
        Check(traversal.Enter(a) is null && traversal.IsExhausted, "Visit budget failed.");
        Check(issues.Any(i => i.Message.Contains("ReferenceCycle")) && issues.Any(i => i.Message.Contains("ReferenceDepthLimit")) && issues.Any(i => i.Message.Contains("ReferenceWorkLimit")), "Distinct reasons were not reported.");
        var capped = new List<ValidationIssue>();
        var guard = new ReferenceTraversal("Capped", capped, maximumDepth: 1);
        using var root = guard.Enter(a);
        for (var i = 0; i < 100; i++) guard.Enter(new XElement("Label", new XAttribute("item", i)));
        Check(capped.Count == ReferenceTraversal.MaximumIssues, "Diagnostics are unbounded.");
    }

    private static void CheckTextureCycle(string folder)
    {
        var doc = Doc("<Ui2DAnimation item='A'><Animation>B</Animation></Ui2DAnimation>", "<Ui2DAnimation item='B'><Animation>A</Animation></Ui2DAnimation>");
        var window = ResourceWindow(doc, folder);
        var a = doc.Root!.Elements().First();
        Check(Invoke(window, "FindResolvedTextureFile", a) is null, "Cycle unexpectedly found a file.");
        var traversal = new ReferenceTraversal("Texture image", Field<List<ValidationIssue>>(window, "_textureTraversalIssues"));
        Check(Invoke(window, "TryResolveTextureImage", a, traversal) is null, "Cycle unexpectedly found an image.");
        var issues = Field<List<ValidationIssue>>(window, "_textureTraversalIssues");
        Check(issues.Any(i => i.Message.Contains("Texture file") && i.Message.Contains("ReferenceCycle")), "File cycle diagnostic missing.");
        Check(issues.Any(i => i.Message.Contains("Texture image") && i.Message.Contains("ReferenceCycle")), "Image cycle diagnostic missing.");
    }

    private static void CheckTextureDeep(string folder)
    {
        var count = ReferenceTraversal.DefaultMaximumDepth + 20;
        var doc = new XDocument(new XElement("XML", Enumerable.Range(0, count).Select(i => new XElement("Ui2DAnimation",
            new XAttribute("item", "T" + i), new XElement("Animation", "T" + (i + 1))))));
        var window = ResourceWindow(doc, folder);
        var first = doc.Root!.Elements().First();
        Invoke(window, "FindResolvedTextureFile", first);
        var issues = Field<List<ValidationIssue>>(window, "_textureTraversalIssues");
        Invoke(window, "TryResolveTextureImage", first, new ReferenceTraversal("Texture image", issues));
        Check(issues.Any(i => i.Message.Contains("Texture file") && i.Message.Contains("ReferenceDepthLimit")), "Deep file trace was not bounded.");
        Check(issues.Any(i => i.Message.Contains("Texture image") && i.Message.Contains("ReferenceDepthLimit")), "Deep image resolution was not bounded.");
        Check(!issues.Any(i => i.Message.Contains("ReferenceCycle")), "Acyclic texture chain reported as cycle.");
    }

    private static void CheckTextureSharedFallback(string folder)
    {
        var bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[] { 0, 0, 255, 255 }, 4);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var file = File.Create(Path.Combine(folder, "good.png"))) encoder.Save(file);
        var doc = Doc("<Ui2DAnimation item='A'><Animation>B</Animation><Texture>good.png</Texture></Ui2DAnimation>",
            "<Ui2DAnimation item='B'><Animation>A</Animation></Ui2DAnimation>");
        var window = ResourceWindow(doc, folder);
        var issues = Field<List<ValidationIssue>>(window, "_textureTraversalIssues");
        Check(Invoke(window, "TryResolveTextureImage", doc.Root!.Elements().First(), new ReferenceTraversal("Texture image", issues)) is ImageSource, "Valid fallback after cycle was lost.");
        Check(Invoke(window, "TryResolveTextureImage", doc.Root!.Elements().Last(), new ReferenceTraversal("Texture image", issues)) is ImageSource, "Cycle-limited result poisoned shared resource cache.");
        Check(Invoke(window, "FindResolvedTextureFile", doc.Root!.Elements().Last()) is string path && Path.GetFileName(path) == "good.png", "File fallback failed.");
    }

    private static void CheckBundledGeometry()
    {
        var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));
        var expected = new Dictionary<string, int> { ["EQUI_QA_Broken.xml"] = 2, ["EQUI_QA_Valid.xml"] = 4,
            ["EQUI_RealTexture_Test.xml"] = 2, ["EQUI_SelectorWnd_Minimal.xml"] = 3, ["EQUI_TextureTemplate_Test.xml"] = 4 };
        foreach (var fixture in expected)
        {
            var doc = EqXmlInspector.LoadDocument(Path.Combine(repo, "SampleUI", fixture.Key));
            var before = doc.ToString(SaveOptions.DisableFormatting);
            var issues = new List<ValidationIssue>();
            var visuals = EqXmlInspector.GetVisualElements(EqXmlInspector.FindDefaultPreviewRoot(doc)!, true, traversalIssues: issues);
            Check(visuals.Count == fixture.Value && issues.Count == 0, "Bundled geometry/warnings changed: " + fixture.Key);
            Check(doc.ToString(SaveOptions.DisableFormatting) == before, "Fixture XML changed.");
        }
    }

    private static MainWindow LoadWindow(XDocument doc, string folder)
    {
        var path = Path.Combine(folder, "fixture.xml");
        doc.Save(path);
        var window = new MainWindow();
        Invoke(window, "LoadFile", path);
        Check(Field<XDocument>(window, "_document").Root is not null, "Fixture did not load.");
        return window;
    }
    private static MainWindow ResourceWindow(XDocument doc, string folder)
    {
        var window = new MainWindow();
        Set(window, "_document", doc);
        Set(window, "_textureRootFolder", folder);
        Invoke(window, "RebuildElementLookupIndexes");
        Invoke(window, "RebuildCachedTextureSearchFolders");
        Invoke(window, "BuildTextureFileIndex", (object)new[] { folder });
        return window;
    }
    private static XDocument Doc(params string[] elements) => XDocument.Parse("<XML>" + string.Concat(elements) + "</XML>");
    private static string Control(string type, string name, string children, bool sized = true) =>
        $"<{type} item='{name}'>" + (sized ? "<Size><CX>100</CX><CY>100</CY></Size>" : "") + children + $"</{type}>";
    private static string Good() => "<Label item='Good'><Size><CX>12</CX><CY>8</CY></Size><Text>Valid sibling</Text></Label>";
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static T Field<T>(object instance, string name) => (T)instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(instance)!;
    private static void Set(object instance, string name, object value) => instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(instance, value);
    private static object? Invoke(object instance, string method, params object?[] args)
    {
        var target = instance.GetType().GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(m => m.Name == method && m.GetParameters().Length == args.Length
                && m.GetParameters().Select((p, i) => args[i] is null || p.ParameterType.IsInstanceOfType(args[i])).All(v => v));
        try { return target.Invoke(instance, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null) { throw ex.InnerException; }
    }
}
