using System.IO;
using System.Text.Json.Nodes;
using MarfaWidgetDesigner.Models;
using MarfaWidgetDesigner.Services;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

var path = Path.Combine(Path.GetTempPath(), "marfa-widget-v2-test.json");
var layout = new WidgetLayout { Name = "Contract test" };
layout.Elements.Clear();
layout.Elements.Add(new WidgetElement { Type = "value", Text = "21.5" });
layout.Elements.Add(new WidgetElement { Type = "value", Text = "48.2" });
layout.Elements.Add(new WidgetElement { Type = "arcGauge", Text = "21.5", Width = 0.35, Height = 0.5 });
layout.Elements.Add(new WidgetElement { Type = "linearBar", Text = "48.2" });
layout.Elements.Add(new WidgetElement { Type = "sparkline", Text = "21.5" });
layout.Elements.Add(new WidgetElement
{
    Type = "image",
    Text = "logo.png",
    ImageData = "AQID",
    ImageFit = "contain"
});

await AndroidLayoutExportService.ExportAsync(path, layout);
var root = JsonNode.Parse(await File.ReadAllTextAsync(path))
    ?? throw new InvalidOperationException("Export produced empty JSON.");
var elements = root["Elements"]?.AsArray()
    ?? throw new InvalidOperationException("Export has no Elements array.");

Require(root["FormatVersion"]?.GetValue<int>() == 2, "Designer must export FormatVersion 2.");
Require(elements.Count == 6, "All six elements, including repeated VALUE types and an image, must be exported.");
Require(elements.Select(x => x?["id"]?.GetValue<string>()).Distinct().Count() == 6,
    "Every element must have a stable unique ID.");
Require(elements.Any(x => x?["type"]?.GetValue<string>() == "arcGauge"),
    "Arc gauge must be exported.");
Require(elements.Any(x => x?["type"]?.GetValue<string>() == "linearBar"),
    "Linear bar must be exported.");
Require(elements.Any(x => x?["type"]?.GetValue<string>() == "sparkline"),
    "Sparkline must be exported.");
var image = elements.Single(x => x?["type"]?.GetValue<string>() == "image");
Require(image?["imageData"]?.GetValue<string>() == "AQID", "Image bytes must be embedded in Android export.");
Require(image?["imageFit"]?.GetValue<string>() == "contain", "Image fit mode must be exported.");
Require(elements.All(x => x?["sourceId"] == null && x?["metricId"] == null),
    "Source bindings belong to Android and must not be assigned in Designer.");

Console.WriteLine("PASS: widget layout v2 export contract");

var invalidRange = new WidgetLayout { Name = "Invalid range" };
invalidRange.Elements.Clear();
invalidRange.Elements.Add(new WidgetElement
{
    Type = "arcGauge",
    MinValue = 50,
    MaxValue = 50
});
var rangeRejected = false;
try
{
    await AndroidLayoutExportService.ExportAsync(path, invalidRange);
}
catch (InvalidDataException)
{
    rangeRejected = true;
}
Require(rangeRejected, "Gauge with an empty numeric range must be rejected.");

var tooMany = new WidgetLayout { Name = "Too many elements" };
tooMany.Elements.Clear();
for (var index = 0; index < 51; index++)
    tooMany.Elements.Add(new WidgetElement { Type = "value", Text = index.ToString() });
var countRejected = false;
try
{
    await AndroidLayoutExportService.ExportAsync(path, tooMany);
}
catch (InvalidDataException)
{
    countRejected = true;
}
Require(countRejected, "Layouts above 50 elements must be rejected.");

Console.WriteLine("PASS: invalid ranges and 50-element limit");
File.Delete(path);
