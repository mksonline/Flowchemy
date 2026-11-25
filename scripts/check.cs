// The full check: build with warnings as errors, run every test with coverage, enforce the coverage gates from
// docs/CONVENTIONS.md, and print a summary of 20 lines or fewer. Exits non-zero when anything fails.
// Usage, from anywhere in the repository: dotnet run scripts/check.cs
// Uses the BCL only (DEC-011). Generated code (files under obj/ and EF Core migrations) and test projects don't count for coverage.
using System.Diagnostics;
using System.Globalization;
using System.Xml;
using System.Xml.Linq;

const string Solution = "Flowchemy.slnx";
const int MaxDetailLines = 6;

var root = FindRepositoryRoot(Environment.CurrentDirectory);
if (root is null)
{
    Console.Error.WriteLine($"check: {Solution} not found; run from inside the Flowchemy repository.");
    return 2;
}

var summary = new List<string> { "Flowchemy check" };
var results = Path.Join(root, "TestResults", "check");
if (Directory.Exists(results))
{
    Directory.Delete(results, recursive: true);
}

var build = await RunAsync(root, "build", Solution, "-v", "q", "-nologo");
if (build.ExitCode != 0)
{
    summary.Add("  Build     FAILED");
    summary.AddRange(DistinctLines(build.Output, " error ").Take(MaxDetailLines).Select(line => "    " + Shorten(line, root)));
    return Finish(summary, passed: false);
}

summary.Add("  Build     ok (warnings are errors)");

var test = await RunAsync(root, "test", Solution, "--no-build", "-v", "q", "-nologo", "--collect:XPlat Code Coverage", "--logger", "trx", "--results-directory", results);
var tests = ReadTestResults(results);
var testsPassed = test.ExitCode == 0 && tests.Total > 0 && tests.Failed.Count == 0;
summary.Add(tests.Total == 0
    ? "  Tests     FAILED: no test results"
    : $"  Tests     {tests.Passed} passed, {tests.Failed.Count} failed, {tests.Total - tests.Passed - tests.Failed.Count} not run");
summary.AddRange(tests.Failed.Take(MaxDetailLines).Select(name => "    failed: " + name));

var gates = ReadGates(Path.Join(root, "docs", "CONVENTIONS.md"));
var coverage = ReadCoverage(results);
var gatesPassed = gates.Count > 0;
summary.Add("  Coverage  line / branch   (gate)");
foreach (var gate in gates)
{
    var assemblies = gate.Projects.Count == 0 ? coverage.Assemblies : gate.Projects;
    var measured = coverage.Measure(assemblies);
    if (measured is null)
    {
        summary.Add($"    {gate.Area,-22} n/a");
        continue;
    }

    var (lineRate, branchRate) = measured.Value;
    var ok = lineRate * 100 >= gate.Line && branchRate * 100 >= gate.Branch;
    gatesPassed &= ok;
    summary.Add(string.Create(
        CultureInfo.InvariantCulture,
        $"    {gate.Area,-22} {lineRate * 100,5:F1}% / {branchRate * 100,5:F1}%   ({gate.Line}% / {gate.Branch}%)  {(ok ? "ok" : "BELOW GATE")}"));
}

if (gates.Count == 0)
{
    summary.Add("    FAILED: no coverage gate table in docs/CONVENTIONS.md");
}

return Finish(summary, testsPassed && gatesPassed);

static int Finish(List<string> summary, bool passed)
{
    summary.Add(passed ? "Result: PASS" : "Result: FAIL (details in TestResults/check)");
    foreach (var line in summary)
    {
        Console.WriteLine(line);
    }

    return passed ? 0 : 1;
}

static string? FindRepositoryRoot(string start)
{
    for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
    {
        if (File.Exists(Path.Join(directory.FullName, Solution)))
        {
            return directory.FullName;
        }
    }

    return null;
}

static async Task<(int ExitCode, string Output)> RunAsync(string workingDirectory, params string[] arguments)
{
    var startInfo = new ProcessStartInfo("dotnet")
    {
        WorkingDirectory = workingDirectory,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false,
    };
    foreach (var argument in arguments)
    {
        startInfo.ArgumentList.Add(argument);
    }

    startInfo.Environment["DOTNET_NOLOGO"] = "1";
    startInfo.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
    using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Couldn't start dotnet.");
    var output = process.StandardOutput.ReadToEndAsync();
    var errors = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await output + await errors);
}

static IEnumerable<string> DistinctLines(string output, string marker) =>
    output.Split('\n').Select(line => line.Trim()).Where(line => line.Contains(marker, StringComparison.Ordinal)).Distinct();

static string Shorten(string line, string root)
{
    var text = line.Replace(root + Path.DirectorySeparatorChar, string.Empty, StringComparison.OrdinalIgnoreCase);
    var project = text.IndexOf(" [", StringComparison.Ordinal);
    text = project > 0 ? text[..project] : text;
    return text.Length > 110 ? text[..110] + "…" : text;
}

static XDocument LoadXml(string path)
{
    var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
    using var reader = XmlReader.Create(path, settings);
    return XDocument.Load(reader);
}

static TestResults ReadTestResults(string directory)
{
    XNamespace trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";
    var total = 0;
    var passed = 0;
    var failed = new List<string>();
    var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "*.trx", SearchOption.AllDirectories) : [];
    foreach (var file in files)
    {
        var document = LoadXml(file);
        var counters = document.Descendants(trx + "Counters").FirstOrDefault();
        total += (int?)counters?.Attribute("total") ?? 0;
        passed += (int?)counters?.Attribute("passed") ?? 0;
        failed.AddRange(document.Descendants(trx + "UnitTestResult")
            .Where(result => (string?)result.Attribute("outcome") == "Failed")
            .Select(result => (string?)result.Attribute("testName") ?? "?"));
    }

    return new TestResults(total, passed, failed);
}

static List<Gate> ReadGates(string conventionsPath)
{
    var gates = new List<Gate>();
    if (!File.Exists(conventionsPath))
    {
        return gates;
    }

    var lines = File.ReadAllLines(conventionsPath);
    var header = Array.FindIndex(lines, line => line.Replace(" ", string.Empty, StringComparison.Ordinal).StartsWith("|Area|Line|Branch|", StringComparison.Ordinal));
    for (var i = header + 2; header >= 0 && i < lines.Length && lines[i].StartsWith('|'); i++)
    {
        var cells = lines[i].Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (cells.Length == 3
            && int.TryParse(cells[1].TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var line)
            && int.TryParse(cells[2].TrimEnd('%'), NumberStyles.Integer, CultureInfo.InvariantCulture, out var branch))
        {
            // "Core, Engine, Widgets" names projects; "Whole solution" covers every measured assembly.
            var projects = cells[0].StartsWith("Whole", StringComparison.OrdinalIgnoreCase)
                ? []
                : cells[0].Split(',', StringSplitOptions.TrimEntries).Select(name => "Flowchemy." + name).ToList();
            gates.Add(new Gate(cells[0], line, branch, projects));
        }
    }

    return gates;
}

static Coverage ReadCoverage(string directory)
{
    var coverage = new Coverage();
    var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "coverage.cobertura.xml", SearchOption.AllDirectories) : [];
    foreach (var file in files)
    {
        // Coverlet writes file names relative to the common root of the files a run instrumented, which differs between
        // test projects (src/ for one, the repository for another), so each name is made absolute before merging.
        var report = LoadXml(file);
        var roots = report.Descendants("source").Select(source => source.Value.Replace('\\', '/')).ToList();
        var root = roots.Count == 1 ? roots[0].TrimEnd('/') + "/" : string.Empty;
        foreach (var package in report.Descendants("package"))
        {
            var assembly = (string?)package.Attribute("name") ?? string.Empty;
            if (!assembly.StartsWith("Flowchemy.", StringComparison.Ordinal) || assembly.EndsWith(".Tests", StringComparison.Ordinal) || assembly.EndsWith(".TestKit", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var type in package.Descendants("class"))
            {
                var name = ((string?)type.Attribute("filename") ?? string.Empty).Replace('\\', '/');
                var source = Path.IsPathRooted(name) ? name : root + name;
                if (source.Contains("/obj/", StringComparison.Ordinal) || source.Contains("/Migrations/", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var line in type.Elements("lines").Elements("line"))
                {
                    coverage.Add(assembly, source, line);
                }
            }
        }
    }

    return coverage;
}

/// <summary>Test totals and the names of failed tests.</summary>
internal sealed record TestResults(int Total, int Passed, List<string> Failed);

/// <summary>One row of the coverage gate table in docs/CONVENTIONS.md.</summary>
internal sealed record Gate(string Area, int Line, int Branch, List<string> Projects);

/// <summary>Line and branch hits merged across every coverage report, by assembly, file and line.</summary>
internal sealed class Coverage
{
    private readonly Dictionary<(string Assembly, string File, int Line), (bool Hit, int Covered, int Total)> _lines = [];

    public List<string> Assemblies => [.. _lines.Keys.Select(key => key.Assembly).Distinct()];

    public void Add(string assembly, string file, XElement line)
    {
        var key = (assembly, file, (int?)line.Attribute("number") ?? 0);
        var hit = ((int?)line.Attribute("hits") ?? 0) > 0;
        var (covered, total) = ParseConditions((string?)line.Attribute("condition-coverage"));
        _lines[key] = _lines.TryGetValue(key, out var seen)
            ? (seen.Hit || hit, Math.Max(seen.Covered, covered), Math.Max(seen.Total, total))
            : (hit, covered, total);
    }

    public (double Line, double Branch)? Measure(List<string> assemblies)
    {
        var lines = _lines.Where(entry => assemblies.Contains(entry.Key.Assembly)).Select(entry => entry.Value).ToList();
        if (lines.Count == 0)
        {
            return null;
        }

        var branches = lines.Sum(line => line.Total);
        var branchRate = branches == 0 ? 1 : (double)lines.Sum(line => line.Covered) / branches;
        return ((double)lines.Count(line => line.Hit) / lines.Count, branchRate);
    }

    // Coverlet writes branch coverage as, for example, "50% (1/2)".
    private static (int Covered, int Total) ParseConditions(string? text)
    {
        var open = text?.IndexOf('(', StringComparison.Ordinal) ?? -1;
        var slash = text?.IndexOf('/', StringComparison.Ordinal) ?? -1;
        var close = text?.IndexOf(')', StringComparison.Ordinal) ?? -1;
        return open >= 0 && slash > open && close > slash
            && int.TryParse(text![(open + 1)..slash], NumberStyles.Integer, CultureInfo.InvariantCulture, out var covered)
            && int.TryParse(text[(slash + 1)..close], NumberStyles.Integer, CultureInfo.InvariantCulture, out var total)
            ? (covered, total)
            : (0, 0);
    }
}
