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

internal static class RenderingBaselineCases
{
    public static void Register(Action<string, Action> add, string fixtureFolder)
    {
        add("Direct placement wins over a deeper helper; titlebar offset applies once", () =>
        {
            var doc = XDocument.Parse("""
                <XML>
                  <Screen item="Root"><Size><CX>180</CX><CY>140</CY></Size><Style_Titlebar>true</Style_Titlebar><Pieces>Helper</Pieces><Pieces>Leaf</Pieces></Screen>
                  <Screen item="Helper"><Location><X>40</X><Y>50</Y></Location><Size><CX>80</CX><CY>80</CY></Size><Pieces>Leaf</Pieces></Screen>
                  <Label item="Leaf"><Location><X>3</X><Y>5</Y></Location><Size><CX>12</CX><CY>9</CY></Size><Text>Example</Text></Label>
                </XML>
                """);
            var issues = new List<ValidationIssue>();
            var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), previewRootTitlebarHeight: 17, traversalIssues: issues);
            var leaf = visuals.Single(v => v.ItemName == "Leaf");
            Check(leaf.X == 3 && leaf.Y == 22 && leaf.HierarchyDepth == 1, $"Expected direct (3,22) depth 1, got ({leaf.X},{leaf.Y}) depth {leaf.HierarchyDepth}.");
            Check(issues.Count == 0, "Valid shared reference produced a warning.");
        });

        add("Tab frame renders fixed four-pixel rails and full corner caps", () =>
        {
            var folder = Path.Combine(fixtureFolder, "tab-frame-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var pixels = new byte[64 * 64 * 4];
            for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 70; pixels[i+1] = 150; pixels[i+2] = 230; pixels[i+3] = 255; }
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(64, 64, 96, 96, PixelFormats.Bgra32, null, pixels, 64 * 4)));
            using (var file = File.Create(Path.Combine(folder, "frame.png"))) encoder.Save(file);
            var root = new XElement("XML", new XElement("TextureInfo", new XAttribute("item", "FrameSheet"), new XElement("Texture", "frame.png"), Size(64, 64)));
            var frame = new XElement("FrameTemplate", new XAttribute("item", "FT_Test"));
            var parts = new (string Name, int Width, int Height)[] {
                ("TopLeft", 12, 7), ("Top", 8, 3), ("TopRight", 14, 7),
                ("LeftTop", 4, 5), ("Left", 4, 9), ("LeftBottom", 4, 6),
                ("RightTop", 4, 5), ("Right", 4, 9), ("RightBottom", 4, 6),
                ("BottomLeft", 12, 4), ("Bottom", 8, 4), ("BottomRight", 14, 4)
            };
            foreach (var part in parts)
            {
                var name = "A_" + part.Name;
                root.Add(new XElement("Ui2DAnimation", new XAttribute("item", name),
                    new XElement("Frames", new XElement("Texture", "FrameSheet"),
                    new XElement("Location", new XElement("X", 0), new XElement("Y", 0)), Size(part.Width, part.Height))));
                frame.Add(new XElement(part.Name, name));
            }
            root.Add(frame, XElement.Parse("<Screen item='Root'><Size><CX>220</CX><CY>100</CY></Size><Pieces>Tabs</Pieces></Screen>"),
                XElement.Parse("<TabBox item='Tabs'><Size><CX>200</CX><CY>80</CY></Size><TabBorderTemplate>FT_Test</TabBorderTemplate><Pages>PageOne</Pages></TabBox>"),
                XElement.Parse("<Page item='PageOne'><Size><CX>180</CX><CY>50</CY></Size><Location><X>0</X><Y>22</Y></Location></Page>"));
            var filePath = Path.Combine(folder, "EQUI_Frame.xml");
            new XDocument(root).Save(filePath);
            var window = new MainWindow();
            Call(window, "LoadFile", filePath);
            var actual = (XElement)Call(window, "ResolveItemElement", "Tabs")!;
            var inactive = (Grid)Call(window, "CreateTabBorderTemplateChrome", actual, false)!;
            Check(inactive.ColumnDefinitions.Count == 5 && inactive.RowDefinitions.Count == 5, "Frame no longer has five rows/columns.");
            Check(inactive.ColumnDefinitions[0].Width.Value == 4 && inactive.ColumnDefinitions[4].Width.Value == 4, "Side rails are not exactly four pixels.");
            Check(inactive.ColumnDefinitions[1].Width.Value == 8 && inactive.ColumnDefinitions[3].Width.Value == 10 && inactive.ColumnDefinitions[2].Width.IsStar, "Corner cap widths or center stretch were lost.");
            Check(inactive.RowDefinitions[1].Height.Value == 5 && inactive.RowDefinitions[3].Height.Value == 6, "Upper/lower frame cap heights changed.");
            var top = inactive.Children.OfType<Image>().Single(i => Grid.GetRow(i) == 0 && Grid.GetColumn(i) == 2);
            var left = inactive.Children.OfType<Image>().Single(i => Grid.GetRow(i) == 2 && Grid.GetColumn(i) == 0);
            var topLeft = inactive.Children.OfType<Image>().Single(i => Grid.GetRow(i) == 0 && Grid.GetColumn(i) == 0);
            Check(Grid.GetColumnSpan(topLeft) == 2 && Grid.GetColumnSpan(top) == 1 && Grid.GetColumnSpan(left) == 1, "Frame crops stretch into incorrect columns.");
            Check(((BitmapSource)left.Source).PixelWidth == 4 && ((BitmapSource)topLeft.Source).PixelWidth == 12, "Source texture crop dimensions changed.");
            inactive.Measure(new Size(100, 36)); inactive.Arrange(new Rect(0, 0, 100, 36)); inactive.UpdateLayout();
            Check(Math.Abs(left.ActualWidth - 4) < 0.1 && Math.Abs(top.ActualWidth - 74) < 0.1, $"Expected 4-pixel rail and 74-pixel top span, got {left.ActualWidth}/{top.ActualWidth}.");
            var selected = (Grid)Call(window, "CreateTabBorderTemplateChrome", actual, true)!;
            Check(selected.RowDefinitions[4].Height.Value == 0 && selected.Children.Count == 9 && inactive.Children.Count == 12, "Selected tab bottom should remain open, inactive bottom should retain its three pieces.");
        });

        add("Authored TabBox page offset is not applied twice", () =>
        {
            var doc = XDocument.Parse("""
                <XML><TabBox item="Tabs"><Size><CX>200</CX><CY>100</CY></Size><TabHeight>22</TabHeight><Pages>P</Pages></TabBox>
                <Page item="P"><Location><X>0</X><Y>22</Y></Location><Size><CX>180</CX><CY>60</CY></Size></Page></XML>
                """);
            var issues = new List<ValidationIssue>();
            var visuals = EqXmlInspector.GetVisualElements(doc.Root!.Elements().First(), traversalIssues: issues);
            var page = visuals.Single(v => v.ItemName == "P");
            Check(page.Y == 22, "Authored page Y=22 received a duplicate tab-strip offset: " + page.Y);
            Check(issues.Count == 0, "TabBox fixture produced unexpected traversal warnings.");
        });
    }

    private static XElement Size(int x, int y) => new("Size", new XElement("CX", x), new XElement("CY", y));
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static object? Call(object instance, string method, params object[] args)
    {
        try { return instance.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null) { throw ex.InnerException; }
    }
}
