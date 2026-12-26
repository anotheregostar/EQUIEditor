using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace EQUILayoutStudio.Services;

public sealed class QaSelfTestResult
{
    public string Name { get; init; } = string.Empty;
    public bool Passed { get; init; }
    public string Details { get; init; } = string.Empty;
    public Exception? Exception { get; init; }
}

public sealed class QaSelfTestRun
{
    public IReadOnlyList<QaSelfTestResult> Results { get; init; } = Array.Empty<QaSelfTestResult>();
    public bool AllPassed => Results.All(r => r.Passed);
    public int PassedCount => Results.Count(r => r.Passed);
    public int FailedCount => Results.Count(r => !r.Passed);
    public string Summary => $"QA self-test complete: {PassedCount} passed, {FailedCount} failed.";
}

public static class QaSelfTestService
{
    public static QaSelfTestRun RunAll()
    {
        var results = new List<QaSelfTestResult>();

        Run(results, "App folders are writable", TestAppFoldersAreWritable);
        Run(results, "Valid sample XML parses and previews", TestValidSampleParsesAndPreviews);
        Run(results, "Broken sample XML triggers validation findings", TestBrokenSampleValidation);
        Run(results, "CreateNewVisualElement adds Location/Size and Pieces", TestCreateNewVisualElement);
        Run(results, "DuplicateElement creates unique names and Pieces entry", TestDuplicateElement);
        Run(results, "Location and Size setters round-trip numeric values", TestLocationSizeRoundTrip);

        return new QaSelfTestRun { Results = results };
    }

    public static string SaveReport(QaSelfTestRun run)
    {
        AppPaths.EnsureFoldersExist();
        var filePath = Path.Combine(AppPaths.LogsFolder, $"qa_self_test_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
        File.WriteAllText(filePath, BuildReport(run));
        return filePath;
    }

    public static void WriteSampleFiles()
    {
        AppPaths.EnsureFoldersExist();
        var sampleFolder = Path.Combine(AppPaths.RootFolder, "SampleUI");
        Directory.CreateDirectory(sampleFolder);
        File.WriteAllText(Path.Combine(sampleFolder, "EQUI_QA_Valid.xml"), ValidXml);
        File.WriteAllText(Path.Combine(sampleFolder, "EQUI_QA_Broken.xml"), BrokenXml);
    }

    private static string BuildReport(QaSelfTestRun run)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"EQUI Editor {AppPaths.ProductVersion} QA Self-Test Report");
        sb.AppendLine($"Generated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        sb.AppendLine(run.Summary);
        sb.AppendLine();

        foreach (var result in run.Results)
        {
            sb.AppendLine($"[{(result.Passed ? "PASS" : "FAIL")}] {result.Name}");
            if (!string.IsNullOrWhiteSpace(result.Details))
                sb.AppendLine("  " + result.Details.Replace(Environment.NewLine, Environment.NewLine + "  "));
            if (result.Exception is not null)
                sb.AppendLine("  Exception: " + result.Exception);
            sb.AppendLine();
        }

        sb.AppendLine("Manual QA still required:");
        sb.AppendLine("- Compile in Visual Studio with the .NET desktop development workload.");
        sb.AppendLine("- Open real EQUI XML files and confirm visual drag/resize behavior.");
        sb.AppendLine("- Confirm saved XML loads in EverQuest.");
        sb.AppendLine("- Confirm mouse, keyboard, right-click, zoom, and pan behavior in the WPF UI.");
        return sb.ToString();
    }

    private static void Run(List<QaSelfTestResult> results, string name, Action test)
    {
        try
        {
            test();
            results.Add(new QaSelfTestResult { Name = name, Passed = true, Details = "Completed without assertion failures." });
        }
        catch (Exception ex)
        {
            results.Add(new QaSelfTestResult { Name = name, Passed = false, Details = ex.Message, Exception = ex });
        }
    }

    private static XDocument Parse(string xml) => XDocument.Parse(xml, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);

    private static void Ensure(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void TestAppFoldersAreWritable()
    {
        AppPaths.EnsureFoldersExist();
        Ensure(Directory.Exists(AppPaths.SettingsFolder), "Settings folder was not created.");
        Ensure(Directory.Exists(AppPaths.LogsFolder), "Logs folder was not created.");
        Ensure(Directory.Exists(AppPaths.BackupsFolder), "Backups folder was not created.");
        Ensure(Directory.Exists(AppPaths.ExportsFolder), "Exports folder was not created.");

        var probe = Path.Combine(AppPaths.LogsFolder, "qa_write_probe.tmp");
        File.WriteAllText(probe, "ok");
        Ensure(File.ReadAllText(probe) == "ok", "Could not read back QA write probe.");
        File.Delete(probe);
    }

    private static void TestValidSampleParsesAndPreviews()
    {
        var doc = Parse(ValidXml);
        var root = EqXmlInspector.FindDefaultPreviewRoot(doc);
        Ensure(root is not null, "No preview root was found.");
        var visuals = EqXmlInspector.GetVisualElements(root!, includePreviewRootLocation: true);
        Ensure(visuals.Count >= 4, $"Expected at least 4 visual elements, found {visuals.Count}.");
        var issues = EqXmlInspector.ValidateDocument(doc);
        Ensure(!issues.Any(i => string.Equals(i.Severity, "Error", StringComparison.OrdinalIgnoreCase)), "Valid sample produced validation errors: " + string.Join("; ", issues.Where(i => i.Severity == "Error").Select(i => i.Message)));
    }

    private static void TestBrokenSampleValidation()
    {
        var doc = Parse(BrokenXml);
        var issues = EqXmlInspector.ValidateDocument(doc).ToList();
        Ensure(issues.Count >= 6, $"Expected several validation issues, found {issues.Count}.");
        Ensure(issues.Any(i => i.Message.Contains("Duplicate item name", StringComparison.OrdinalIgnoreCase)), "Duplicate item validation was not reported.");
        Ensure(issues.Any(i => i.Message.Contains("references an element that does not exist", StringComparison.OrdinalIgnoreCase)), "Missing Pieces reference was not reported.");
        Ensure(issues.Any(i => i.Message.Contains("blank Pieces", StringComparison.OrdinalIgnoreCase)), "Blank Pieces entry was not reported.");
        Ensure(issues.Any(i => i.Message.Contains("non-numeric Location/X", StringComparison.OrdinalIgnoreCase)), "Non-numeric Location/X was not reported.");
        Ensure(issues.Any(i => i.Message.Contains("negative Size", StringComparison.OrdinalIgnoreCase)), "Negative size was not reported.");
        Ensure(issues.Any(i => i.Message.Contains("zero width or height", StringComparison.OrdinalIgnoreCase)), "Zero size was not reported.");
    }

    private static void TestCreateNewVisualElement()
    {
        var doc = Parse(ValidXml);
        var screen = doc.Descendants("Screen").First();
        var created = EqXmlInspector.CreateNewVisualElement(screen, "Label", 77, 88, 111, 22, "QA_NewLabel", "QA_NewLabelScreen", "QA Text");
        Ensure(created.Name.LocalName == "Label", "Created element was not a Label.");
        Ensure(created.Attribute("item")?.Value == "QA_NewLabel", "Created element item name was not applied.");
        Ensure(created.Element("ScreenID")?.Value == "QA_NewLabelScreen", "Created ScreenID was not applied.");
        Ensure(screen.Elements("Pieces").Any(p => p.Value.Trim() == "QA_NewLabel"), "Created element was not added to Pieces.");
        var createdLocation = EqXmlInspector.GetElementLocation(created);
        var createdSize = EqXmlInspector.GetElementSize(created);
        Ensure(createdLocation is not null && createdLocation.Value.x == 77 && createdLocation.Value.y == 88, "Created Location did not match requested coordinates.");
        Ensure(createdSize is not null && createdSize.Value.cx == 111 && createdSize.Value.cy == 22, "Created Size did not match requested size.");
    }

    private static void TestDuplicateElement()
    {
        var doc = Parse(ValidXml);
        var screen = doc.Descendants("Screen").First();
        var source = doc.Descendants("Label").First(e => e.Attribute("item")?.Value == "QA_Label");
        var duplicate = EqXmlInspector.DuplicateElement(source, screen, 10, 10);
        var item = duplicate.Attribute("item")?.Value;
        Ensure(!string.IsNullOrWhiteSpace(item), "Duplicate did not receive an item name.");
        Ensure(!string.Equals(item, "QA_Label", StringComparison.OrdinalIgnoreCase), "Duplicate reused the source item name.");
        Ensure(screen.Elements("Pieces").Any(p => p.Value.Trim() == item), "Duplicate was not added to Pieces.");
        Ensure(doc.Descendants().Count(e => e.Attribute("item")?.Value == item) == 1, "Duplicate item name was not unique.");
    }

    private static void TestLocationSizeRoundTrip()
    {
        var doc = Parse(ValidXml);
        var label = doc.Descendants("Label").First(e => e.Attribute("item")?.Value == "QA_Label");
        EqXmlInspector.SetLocation(label, 10, 20);
        EqXmlInspector.SetSize(label, 30, 40);
        EqXmlInspector.OffsetLocation(label, 5, -10);
        var location = EqXmlInspector.GetElementLocation(label);
        var size = EqXmlInspector.GetElementSize(label);
        Ensure(location is not null && location.Value.x == 15 && location.Value.y == 10, "Location round-trip failed.");
        Ensure(size is not null && size.Value.cx == 30 && size.Value.cy == 40, "Size round-trip failed.");
    }

    public const string ValidXml = @"<?xml version=""1.0"" encoding=""us-ascii""?>
<XML ID=""EQInterfaceDefinitionLanguage"">
  <Label item=""QA_Label"">
    <ScreenID>QA_LabelScreen</ScreenID>
    <RelativePosition>true</RelativePosition>
    <Location><X>20</X><Y>20</Y></Location>
    <Size><CX>90</CX><CY>20</CY></Size>
    <Text>QA Label</Text>
  </Label>
  <Button item=""QA_Button"">
    <ScreenID>QA_ButtonScreen</ScreenID>
    <RelativePosition>true</RelativePosition>
    <Location><X>20</X><Y>50</Y></Location>
    <Size><CX>90</CX><CY>24</CY></Size>
    <Text>Click</Text>
  </Button>
  <Gauge item=""QA_Gauge"">
    <ScreenID>QA_GaugeScreen</ScreenID>
    <RelativePosition>true</RelativePosition>
    <Location><X>20</X><Y>85</Y></Location>
    <Size><CX>160</CX><CY>18</CY></Size>
  </Gauge>
  <Screen item=""QA_MainScreen"">
    <ScreenID>QA_MainScreen</ScreenID>
    <RelativePosition>false</RelativePosition>
    <Location><X>100</X><Y>100</Y></Location>
    <Size><CX>240</CX><CY>160</CY></Size>
    <Pieces>QA_Label</Pieces>
    <Pieces>QA_Button</Pieces>
    <Pieces>QA_Gauge</Pieces>
  </Screen>
</XML>";

    public const string BrokenXml = @"<?xml version=""1.0"" encoding=""us-ascii""?>
<XML ID=""EQInterfaceDefinitionLanguage"">
  <Label item=""DuplicateThing"">
    <ScreenID>DupOne</ScreenID>
    <Location><X>abc</X><Y>10</Y></Location>
    <Size><CX>80</CX><CY>20</CY></Size>
    <Text>Bad X</Text>
  </Label>
  <Button item=""DuplicateThing"">
    <ScreenID>DupTwo</ScreenID>
    <Location><X>30</X><Y>40</Y></Location>
    <Size><CX>-10</CX><CY>25</CY></Size>
    <Text>Negative Width</Text>
  </Button>
  <Gauge item=""ZeroHeightGauge"">
    <ScreenID>ZeroHeightGauge</ScreenID>
    <Location><X>10</X><Y>80</Y></Location>
    <Size><CX>100</CX><CY>0</CY></Size>
  </Gauge>
  <Label item=""NotInPieces"">
    <ScreenID>NotInPieces</ScreenID>
    <Size><CX>100</CX><CY>20</CY></Size>
    <Text>Missing Location</Text>
  </Label>
  <Screen item=""BrokenScreen"">
    <ScreenID>BrokenScreen</ScreenID>
    <Size><CX>200</CX><CY>120</CY></Size>
    <Pieces>DuplicateThing</Pieces>
    <Pieces>MissingPiece</Pieces>
    <Pieces>   </Pieces>
  </Screen>
</XML>";
}
