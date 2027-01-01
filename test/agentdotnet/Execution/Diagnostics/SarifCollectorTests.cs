// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Tests for <see cref="SarifCollector"/> over records and logs that the test writes itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SarifCollectorTests : IDisposable
{
	private const string CLEAN_LOG = """{"version":"2.1.0","runs":[{"results":[]}]}""";

	private static readonly DateTime _past = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);

	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-").FullName;
	private readonly string _records;
	private readonly string _project;

	/// <summary>
	/// Initializes a new instance of the <see cref="SarifCollectorTests"/> class with an empty record folder.
	/// </summary>
	public SarifCollectorTests()
	{
		_records = Path.Combine(_root, "records");
		_project = Path.Combine(_root, "A", "A.csproj");
		Directory.CreateDirectory(_records);
		Directory.CreateDirectory(Path.Combine(_root, "A"));
		File.WriteAllText(_project, "<Project />");
	}

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_root, recursive: true);

	[Fact]
	public async Task CollectAsync_NoRecord_IsUnknown()
	{
		ProjectDiagnostics result = Assert.Single(await CollectAsync());

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
		Assert.NotNull(result.Detail);
	}

	[Fact]
	public async Task CollectAsync_CurrentLog_IsRead()
	{
		Record("net10.0", Log("a.sarif"));

		ProjectDiagnostics result = Assert.Single(await CollectAsync());

		Assert.Equal(CheckOutcome.Clean, result.Outcome);
		Assert.Equal("net10.0", result.TargetFramework);
	}

	[Fact]
	public async Task CollectAsync_TwoFrameworks_ReturnsEach()
	{
		Record("net10.0", Log("a.sarif"));
		Record("netstandard2.0", Path.Combine(_root, "missing.sarif"));

		IReadOnlyList<ProjectDiagnostics> results = await CollectAsync();

		Assert.Equal([CheckOutcome.Clean, CheckOutcome.Unknown], results.Select(r => r.Outcome));
		Assert.Equal(["net10.0", "netstandard2.0"], results.Select(r => r.TargetFramework));
	}

	[Fact]
	public async Task CollectAsync_RecordOfAnotherConfiguration_IsIgnored()
	{
		Record("net10.0", Log("a.sarif"), "Release");

		ProjectDiagnostics result = Assert.Single(await CollectAsync());

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Fact]
	public async Task CollectAsync_LogOlderThanAChange_IsUnknown()
	{
		Record("net10.0", Log("a.sarif", _past));

		ProjectDiagnostics result = Assert.Single(await CollectAsync(_project));

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
		Assert.Contains(_project, result.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CollectAsync_LogNewerThanTheChange_IsRead()
	{
		File.SetLastWriteTimeUtc(_project, _past);
		Record("net10.0", Log("a.sarif"));

		ProjectDiagnostics result = Assert.Single(await CollectAsync(_project));

		Assert.Equal(CheckOutcome.Clean, result.Outcome);
	}

	[Fact]
	public async Task CollectAsync_FileDeletedAfterTheLog_IsUnknown()
	{
		Record("net10.0", Log("a.sarif", _past));

		ProjectDiagnostics result = Assert.Single(await CollectAsync(Path.Combine(_root, "A", "gone", "Gone.cs")));

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Fact]
	public void Prepare_StaleLog_IsDeletedWithItsRecord()
	{
		string log = Log("a.sarif", _past);
		string record = Record("net10.0", log);

		_ = Collector().Prepare([Inputs(_project)]);

		Assert.False(File.Exists(log));
		Assert.False(File.Exists(record));
	}

	[Fact]
	public void Prepare_CurrentLog_IsKeptAndItsRecordRemoved()
	{
		File.SetLastWriteTimeUtc(_project, _past);
		string log = Log("a.sarif");
		string record = Record("net10.0", log);

		_ = Collector().Prepare([Inputs(_project)]);

		Assert.True(File.Exists(log));
		Assert.False(File.Exists(record));
	}

	[Fact]
	public void Prepare_Twice_KeepsTheTargetsFile()
	{
		SarifCollector collector = Collector();
		_ = collector.Prepare([]);
		string targets = Path.Combine(_records, "AgentDotNet.Diagnostics.targets");
		File.SetLastWriteTimeUtc(targets, _past);

		IReadOnlyList<string> arguments = collector.Prepare([]);

		Assert.Equal(_past, File.GetLastWriteTimeUtc(targets));
		Assert.Equal(["-p:CustomAfterDirectoryBuildTargets=" + targets, "-p:AgentDotNetManifestDir=" + _records], arguments);
	}

	[Fact]
	public void Prepare_FolderWithSeparatorCharacters_EscapesThem()
	{
		SarifCollector collector = new(Path.Combine(_root, "a;b,c%d"), "Debug");

		IReadOnlyList<string> arguments = collector.Prepare([]);

		Assert.EndsWith("a%3Bb%2Cc%25d", arguments[1], StringComparison.Ordinal);
	}

	private SarifCollector Collector() => new(_records, "Debug");

	private ProjectInputs Inputs(params string[] changed) => new() { Project = _project, ChangedFiles = changed };

	private Task<IReadOnlyList<ProjectDiagnostics>> CollectAsync(params string[] changed) =>
		Collector().CollectAsync([Inputs(changed)], TestContext.Current.CancellationToken);

	private string Log(string name, DateTime? written = null)
	{
		string path = Path.Combine(_root, name);
		File.WriteAllText(path, CLEAN_LOG);
		if (written is DateTime time)
		{
			File.SetLastWriteTimeUtc(path, time);
		}

		return path;
	}

	private string Record(string framework, string log, string configuration = "Debug")
	{
		string path = Path.Combine(_records, framework + ".entry");
		File.WriteAllLines(path, ["project=" + _project, "configuration=" + configuration, "framework=" + framework, "log=" + log]);
		return path;
	}
}
