// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The report of a run: that the same archive versions and pack give it again, what it records, and that no text of a rule or a device acts in a spreadsheet or
/// in a rendered page.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ComplianceReportTests : IDisposable
{
	private static readonly DateTimeOffset _at = new(2026, 3, 1, 9, 30, 0, TimeSpan.Zero);

	private readonly string _directory = Directory.CreateTempSubdirectory("nettiller-report-").FullName;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		// Git writes its objects read-only, which Windows does not delete.
		foreach (string file in Directory.EnumerateFiles(_directory, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(_directory, recursive: true);
	}

	[Fact]
	public async Task Create_FromAStoredVersionAgain_GivesAnEqualReport()
	{
		GitConfigArchiveStore store = new(_directory, new ConfigArchiveOptions(), NullLogger<GitConfigArchiveStore>.Instance);
		ConfigArchiveAddResult added = await store.AddAsync(Entry("cmdb-1", "hostname edge-1\nip http server"), Ct);
		_ = await store.AddAsync(Entry("cmdb-1", "hostname edge-1\nno ip http server"), Ct);
		ComplianceDeviceFacts facts = new() { Attributes = new Dictionary<string, string>(StringComparer.Ordinal) { ["role"] = "edge", ["serial"] = "X1" } };

		string[] written = new string[2];
		for (int run = 0; run < written.Length; run++)
		{
			ComplianceRulePack pack = Pack();
			ConfigArchiveVersion version = (await store.GetAsync(added.VersionId, Ct))!;
			written[run] = ComplianceReport.Create("run-1", _at, pack, [ComplianceEvaluator.Evaluate(version, facts, pack)]).ToJson();
		}

		Assert.Equal(written[0], written[1]);
		using JsonDocument json = JsonDocument.Parse(written[0]);
		JsonElement root = json.RootElement;
		JsonElement device = root.GetProperty("devices")[0];
		Assert.Equal(("run-1", "branch", "1.0", Pack().Sha256), (Text(root, "runId"), Text(root, "packId"), Text(root, "packVersion"), Text(root, "packSha256")));
		Assert.Equal((added.VersionId, string.Empty, Pack().Sha256), (Text(device, "archiveVersionId"), Text(device, "configHash"), Text(device, "packSha256")));
		Assert.Equal("""{"role":"edge"}""", JsonSerializer.Serialize(device.GetProperty("attributes")));
		Assert.Equal("Failed", Text(device.GetProperty("results")[0], "outcome"));
		Assert.Equal(1, root.GetProperty("counts").GetProperty("failed").GetInt32());
	}

	[Fact]
	public void Create_WithADeviceOfAnotherPack_IsRefused()
	{
		ComplianceRulePack other = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("other", """{ "kind": "absent", "literal": "ip http server" }""")));
		ComplianceDeviceReport device = ComplianceEvaluator.Evaluate(Entry("cmdb-1", "hostname edge-1"), new ComplianceDeviceFacts(), other);

		_ = Assert.Throws<ArgumentException>(() => ComplianceReport.Create("run-1", _at, Pack(), [device]));
	}

	// A hash without a key would let a reader of the report test guesses of the secrets that redaction took out.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Evaluate_AConfigurationHash_IsReportedOnlyWhenItIsKeyed(bool keyed)
	{
		ComplianceRulePack pack = Pack();
		ConfigArchiveEntry entry = Entry("cmdb-1", "ip http server") with { IsKeyedHash = keyed };

		ComplianceReport report = ComplianceReport.Create("run-1", _at, pack, [ComplianceEvaluator.Evaluate(entry, new ComplianceDeviceFacts(), pack)]);

		string expected = keyed ? entry.Sha256 : string.Empty;
		Assert.Equal(expected, report.Devices[0].ConfigHash);
		Assert.Equal(keyed, report.ToJson().Contains(entry.Sha256, StringComparison.Ordinal));
		Assert.Equal(keyed, report.ToCsv().Contains(entry.Sha256, StringComparison.Ordinal));
		Assert.Equal(keyed, report.ToMarkdown().Contains(entry.Sha256, StringComparison.Ordinal));
		Assert.Equal(keyed, report.ToMarkdown().Contains("Configuration hash", StringComparison.Ordinal));
	}

	[Fact]
	public void ToCsv_GivesARowForEachEvidenceLineAndForAResultWithout()
	{
		ComplianceRulePack pack = Pack();
		ComplianceReport report = ComplianceReport.Create(
			"run-1",
			_at,
			pack,
			[
				ComplianceEvaluator.Evaluate(Entry("cmdb-1", "ip http server\nip http server"), new ComplianceDeviceFacts(), pack),
				ComplianceEvaluator.Evaluate(Entry("cmdb-2", "hostname edge-2"), new ComplianceDeviceFacts(), pack),
			]);

		string[] rows = report.ToCsv().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

		Assert.Equal("runId,createdAt,packId,packVersion,packSha256,deviceKey,name,deviceType,archiveVersionId,configHash,ruleId,title,severity,outcome,lineNumber,line", rows[0]);
		Assert.Equal(4, rows.Length);
		Assert.EndsWith(",http,Rule http,High,Failed,1,ip http server", rows[1], StringComparison.Ordinal);
		Assert.EndsWith(",http,Rule http,High,Failed,2,ip http server", rows[2], StringComparison.Ordinal);
		Assert.EndsWith(",http,Rule http,High,Passed,,", rows[3], StringComparison.Ordinal);
	}

	[Fact]
	public void ToCsv_OfTextThatStartsAFormula_WritesItAsText()
	{
		ComplianceReport report = Hostile("=HYPERLINK(\"http://a.invalid\")", "@SUM(A1)", "-2+3", "+cmd", "=1+1 ip http server");

		string csv = report.ToCsv();

		Assert.Contains("\"'=HYPERLINK(\"\"http://a.invalid\"\")\"", csv, StringComparison.Ordinal);
		Assert.Contains(",'@SUM(A1),", csv, StringComparison.Ordinal);
		Assert.Contains(",'-2+3,", csv, StringComparison.Ordinal);
		Assert.Contains(",'=1+1 ip http server", csv, StringComparison.Ordinal);
	}

	// Every character that starts a link, an image, a tag, a table cell or a heading stands behind a backslash, and a line break becomes a space.
	[Fact]
	public void ToMarkdown_OfTextWithMarkup_KeepsItAsText()
	{
		const string MARKUP = "<img src=x>![a](http://a.invalid)|\n# b www.a.invalid `c`";
		ComplianceReport report = Hostile(MARKUP, MARKUP, MARKUP, MARKUP, "hostname ``` <script>");

		string markdown = report.ToMarkdown();
		string[] outsideTheFences = [.. OutsideFences(markdown)];

		Assert.All(outsideTheFences, static line => Assert.DoesNotMatch(@"(?<!\\)<|!\[", line));
		Assert.DoesNotContain(outsideTheFences, static line => line.Contains("http://", StringComparison.Ordinal) || line.Contains("www.a", StringComparison.Ordinal));
		Assert.DoesNotContain(outsideTheFences, static line => line.StartsWith("# b", StringComparison.Ordinal));
		Assert.Contains("````text\n1: hostname ``` <script>\n````\n", markdown, StringComparison.Ordinal);
	}

	[Fact]
	public void ToMarkdown_ShowsTheCountsAndEveryResult()
	{
		ComplianceRulePack pack = Pack();
		ComplianceReport report = ComplianceReport.Create(
			"run-1", _at, pack, [ComplianceEvaluator.Evaluate(Entry("cmdb-1", "ip http server"), new ComplianceDeviceFacts(), pack)]);

		string markdown = report.ToMarkdown();

		Assert.StartsWith("# Configuration compliance report\n", markdown, StringComparison.Ordinal);
		Assert.Contains(pack.Sha256, markdown, StringComparison.Ordinal);
		Assert.Contains("| 0 | 1 | 0 | 0 |", markdown, StringComparison.Ordinal);
		Assert.Contains("| http | Rule http | High | Failed |", markdown, StringComparison.Ordinal);
		Assert.Contains("```text\n1: ip http server\n```\n", markdown, StringComparison.Ordinal);
	}

	private static string Text(JsonElement element, string name) => element.GetProperty(name).GetString()!;

	private static ComplianceRulePack Pack() =>
		TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("http", """{ "kind": "absent", "literal": "ip http server" }""")));

	private static ConfigArchiveEntry Entry(string key, string text) => new()
	{
		DeviceKey = key,
		Source = ConfigSource.Running,
		DeviceType = "cisco_ios",
		Text = text,
		Sha256 = new string('a', 64),
		CapturedAt = _at,
	};

	// A report whose free texts are given: the loader would refuse some of them, a store or a sink could hand back any.
	private static ComplianceReport Hostile(string title, string key, string name, string remediation, string line) => new()
	{
		RunId = "run-1",
		CreatedAt = _at,
		PackId = "branch",
		PackVersion = "1.0",
		PackSha256 = "0",
		Rules = [new ComplianceReportRule { Id = "rule", Title = title, Severity = ComplianceSeverity.High, Remediation = remediation }],
		Devices =
		[
			new ComplianceDeviceReport
			{
				DeviceKey = key,
				Name = name,
				Results =
				[
					new ComplianceRuleResult
					{
						RuleId = "rule",
						Severity = ComplianceSeverity.High,
						Outcome = ComplianceOutcome.Failed,
						Evidence = [new ComplianceEvidence { LineNumber = 1, Line = line }],
					},
				],
			},
		],
	};

	private static IEnumerable<string> OutsideFences(string markdown)
	{
		string? fence = null;
		foreach (string line in markdown.Split('\n'))
		{
			if (fence is null && line.StartsWith("```", StringComparison.Ordinal))
			{
				fence = line[..^"text".Length];
			}
			else if (line == fence)
			{
				fence = null;
			}
			else if (fence is null)
			{
				yield return line;
			}
		}
	}
}
