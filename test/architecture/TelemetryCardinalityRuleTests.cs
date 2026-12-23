// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards the metric cardinality rule: an instance id or an execution id is never a metric tag, and a metric tag of the
/// <c>ssh</c> product has a key whose values are bounded.
/// </summary>
/// <remarks>
/// <strong>This rule exists because breaking it is invisible.</strong> A per-instance tag compiles, passes every unit
/// test, emits plausible-looking telemetry, and only shows up as unbounded series growth in a metrics backend that
/// nobody is watching until it falls over. There is no runtime signal at all.
/// <para>
/// It was broken in exactly that way across 24 call sites before this gate existed, and the tags there were a fresh
/// GUID per call — so every single measurement minted a series that was never written to again, and the id
/// correlated with nothing because no other signal ever emitted it.
/// </para>
/// <para>
/// <strong>Spans are the right home for these ids, and this rule does not touch them.</strong> A span is one
/// operation with a bounded lifetime, so a high-cardinality attribute costs storage rather than unbounded series;
/// <c>EngineTracing</c> deliberately records both ids that way. The check below matches the tag <em>key</em>
/// spellings used for metrics, not the span attribute names.
/// </para>
/// </remarks>
public class TelemetryCardinalityRuleTests
{
	/// <summary>
	/// Directory names never scanned, wherever they appear in the tree.
	/// </summary>
	/// <remarks>
	/// <c>node_modules</c> is here from the outset rather than after it first breaks something: the samples tree is
	/// expected to grow a web front end, and a scanner walking a dependency tree is slow long before it is wrong.
	/// </remarks>
	private static readonly string[] _excludedDirectories = ["bin", "obj", "node_modules", ".git", ".vs"];

	/// <summary>
	/// Matches a metric tag constructed with an instance-id or execution-id key.
	/// </summary>
	/// <remarks>
	/// Deliberately anchored on <c>new</c> plus an opening parenthesis rather than on the bare string, so the many
	/// prose mentions of these key names — including the ones in this file and in <c>EngineMetrics</c>' remarks,
	/// which exist to explain the rule — are not themselves violations of it.
	/// </remarks>
	private static readonly Regex _forbiddenTag = new(
		"""new\s*(?:KeyValuePair\s*<[^>]*>)?\s*\(\s*"(execution\.id|instance\.id|workflow\.instance_id|workflow\.execution_id)"\s*,""",
		RegexOptions.Compiled | RegexOptions.CultureInvariant,
		TimeSpan.FromSeconds(5));

	/// <summary>
	/// Verifies that no shipping source file tags a measurement with an instance or execution identifier.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void MetricTags_ShouldNeverCarryAnInstanceOrExecutionIdentifier()
	{
		// Arrange
		string sourceRoot = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, "src");

		// Act
		List<string> violations = [.. EnumerateSourceFiles(sourceRoot)
			.SelectMany(file => _forbiddenTag
				.Matches(File.ReadAllText(file))
				.Select(match => $"{Path.GetRelativePath(ProjectReferenceGraph.Instance.RepositoryRoot, file).Replace('\\', '/')}: {match.Groups[1].Value}"))
			.Order(StringComparer.Ordinal)];

		// Assert
		Assert.True(
			violations.Count == 0,
			ViolationMessage.Describe(
				"Metric tags carrying an instance or execution id (use a span attribute instead)",
				violations));
	}

	/// <summary>
	/// Verifies the scanner actually reads files, so the rule above cannot pass by finding nothing.
	/// </summary>
	/// <remarks>
	/// The failure mode this guards is a silent one: a wrong root, an over-broad exclusion, or a renamed directory
	/// leaves the rule green forever while checking nothing at all.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SourceScanner_ShouldFindFilesToScan()
	{
		string sourceRoot = Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, "src");

		List<string> files = [.. EnumerateSourceFiles(sourceRoot)];

		Assert.True(files.Count > 100, $"Expected the source scan to reach a substantial tree, but it found {files.Count} file(s) under '{sourceRoot}'.");
		Assert.DoesNotContain(
			files.Select(static file => Path.GetRelativePath(ProjectReferenceGraph.Instance.RepositoryRoot, file).Replace('\\', '/')),
			static path => path.Contains("/obj/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that every metric tag of the <c>ssh</c> product has a key whose values are bounded, and that the list of
	/// those keys names none that is no longer used.
	/// </summary>
	/// <remarks>
	/// A user, a host, an address, a path, a command or a session identifier has no key in the list, so a tag that
	/// carries one is reported however its key is spelled. What a peer chose is mapped to a known value before it is
	/// recorded; the tests of the libraries check the values.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SshMetricTags_ShouldOnlyUseKeysWithBoundedValues()
	{
		// Arrange
		List<CSharpSourceFile> files = [.. SshRepositoryFiles.Sources(ProjectReferenceGraph.Instance.RepositoryRoot, SshRepositoryFiles.SOURCE_FOLDER)];

		// Act
		List<string> violations = [.. TelemetryCardinalityRules.Find(files).Select(static violation => violation.ToString())];
		List<string> used = [.. TelemetryCardinalityRules.Keys(files).Select(static tag => tag.Key!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Metric tags of the ssh product that may be unbounded", violations));
		Assert.Equal(TelemetryCardinalityRules.BoundedSshKeys.Order(StringComparer.Ordinal), used);
		Assert.Contains("ssh.role", used);
	}

	/// <summary>Verifies that a tag with a key outside the list is reported, in whatever way it is made.</summary>
	/// <param name="members">The members of an invented class that records metrics.</param>
	/// <param name="findings">How many findings they give.</param>
	[Theory]
	[InlineData("void M(Counter<long> c, string u) => c.Add(1, new TagList { { \"user.name\", u } });", 1)]
	[InlineData("void M(string p) { TagList tags = new(); tags.Add(\"ssh.path\", p); }", 1)]
	[InlineData("object M(string h) => new KeyValuePair<string, object?>(\"server.address\", h);", 1)]
	[InlineData("TagList M(string id) => new() { { \"ssh.session.id\", id } };", 1)]
	[InlineData("const string KEY = \"process.command_line\"; void M(TagList tags, string c) => tags.Add(KEY, c);", 1)]
	[InlineData("void M(TagList tags, string v) => tags.Add(Other.KEY, v);", 1)]
	[InlineData("object M(object a) => KeyValuePair.Create(\"client.address\", a);", 1)]
	[InlineData("void M(Counter<long> c, string p) => c.Add(1, new(\"url.path\", p));", 1)]
	[InlineData("void M(Histogram<double> h, string u, string n) => h.Record(1, new(\"ssh.role\", u), new(\"host.name\", n));", 1)]
	[InlineData("TagList M(string r) => new() { { \"ssh.role\", r } };", 0)]
	[InlineData("const string WAY = \"ssh.sftp.transfer.direction\"; void M(TagList tags, string d) => tags.Add(WAY, d);", 0)]
	[InlineData("void M(Activity span, long n) => span.SetTag(\"ssh.sftp.transfer.bytes\", n);", 0)]
	[InlineData("static readonly UpDownCounter<long> Open = null!; void M(int change) => Open.Add(change);", 0)]
	[InlineData("void M(Counter<long> c, int n) => c.Add(n, new KeyValuePair<string, object?>(\"ssh.role\", \"x\"));", 0)]
	[InlineData("void M(UpDownCounter<long> c, int n, TagList tags) => c.Add(n, tags);", 0)]
	[InlineData("// tags.Add(\"user.name\", u)\r\n string Text => \"{ \\\"user.name\\\", u }\";", 0)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Find_ShouldReportATagWithAnUnboundedKey(string members, int findings)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse("src/ssh/Probe.cs", $"using System.Diagnostics.Metrics;\r\nclass Probe {{ {members} }}");

		// Act
		List<SourceViolation> violations = [.. TelemetryCardinalityRules.Find([file])];

		// Assert
		Assert.Equal(findings, violations.Count);
	}

	/// <summary>Verifies that a file that records no metric may add to its own collections as it likes.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Find_ShouldLeaveFilesWithoutMetricsAlone()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(
			"src/ssh/Probe.cs",
			"class Probe { Dictionary<string, string> M(Dictionary<string, string> d, string u) { d.Add(\"user\", u); return new() { { \"host\", u } }; } }");

		// Act and assert
		Assert.Empty(TelemetryCardinalityRules.Find([file]));
	}

	/// <summary>
	/// Enumerates every C# source file under a root, skipping build output and dependency trees.
	/// </summary>
	/// <param name="root">The directory to walk.</param>
	/// <returns>The absolute path of each file to scan.</returns>
	private static IEnumerable<string> EnumerateSourceFiles(string root)
		=> Directory
			.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
			.Where(static file => !Path
				.GetRelativePath(ProjectReferenceGraph.Instance.RepositoryRoot, file)
				.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
				.Any(segment => _excludedDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase)));
}
