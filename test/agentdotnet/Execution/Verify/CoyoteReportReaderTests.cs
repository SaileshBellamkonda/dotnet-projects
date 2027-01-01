// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Tests for <see cref="CoyoteReportReader"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoyoteReportReaderTests : IDisposable
{
	private const string PROJECT = "test/Sample.Tests.csproj";
	private const string METHOD = "Sample.CounterTests.Increment_IsCounted";

	private readonly string _temporary;
	private readonly string _root;

	public CoyoteReportReaderTests()
	{
		string folder = Directory.CreateTempSubdirectory("coyote-report-").FullName;
		_temporary = WorkspacePath.Resolve(folder, folder);
		_root = Directory.CreateDirectory(Path.Combine(_temporary, "workspace")).FullName;
		File.WriteAllText(Path.Combine(_temporary, "outside.coyote-trace"), "trace");
	}

	public void Dispose() => Directory.Delete(_temporary, recursive: true);

	[Fact]
	public async Task ReadAsync_SharedSample_FailsWithTraceAndCommands()
	{
		string trace = await TraceAsync("traces/sample.coyote-trace");
		string sample = Path.Combine(AppContext.BaseDirectory, "Verify", "TestData", "failed.coyote-report.json");

		CoyoteResult result = await ReadAsync(sample);

		Assert.Equal(CoyoteVerdict.Failed, result.Verdict);
		Assert.Equal(METHOD, result.Test);
		Assert.Equal(trace, result.TracePath);
		Assert.Equal(3, result.Iterations);
		Assert.Equal(1u, result.Seed);
		Assert.Contains("lost update", result.Detail, StringComparison.Ordinal);
		Assert.NotNull(result.Replay);
		Assert.StartsWith($"agentdotnet verify --project {PROJECT} --test {METHOD} --trace ", result.Replay.Verify, StringComparison.Ordinal);
		Assert.Contains("AGENTDOTNET_REPLAY_TRACE=", result.Replay.Raw, StringComparison.Ordinal);
		Assert.EndsWith($" --filter-method {METHOD}", result.Replay.Raw, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ReadAsync_Passed_SaysTestedAndNotProven()
	{
		CoyoteResult result = await ReadAsync(await ReportAsync(Content("passed")));

		Assert.Equal(CoyoteVerdict.Passed, result.Verdict);
		Assert.Null(result.Replay);
		Assert.Contains("not a proof", result.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task ReadAsync_Incomplete_IsNotPassed()
	{
		CoyoteResult result = await ReadAsync(await ReportAsync(Content("incomplete", reasons: "\"NoSchedulingDecisions\"")));

		Assert.Equal(CoyoteVerdict.Incomplete, result.Verdict);
		Assert.Equal("NoSchedulingDecisions", Assert.Single(result.Reasons));
		Assert.Null(result.Replay);
	}

	[Theory]
	[InlineData("")]
	[InlineData("{")]
	[InlineData("[]")]
	[InlineData("{}")]
	[InlineData("""{"version":2,"testName":"A.B","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":"1","testName":"A.B","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"A.B","verdict":"proven","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"A.B","verdict":"passed","tracePath":null,"iterations":0,"seed":1,"replayed":false,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"A.B","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":true,"reasons":[],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"A.B","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":["ReplayOnly"],"bugs":[]}""")]
	[InlineData("""{"version":1,"testName":"A.B","verdict":"passed","tracePath":null,"iterations":1,"seed":1,"replayed":false,"reasons":[],"bugs":["x"]}""")]
	public async Task ReadAsync_CorruptOrContradictingReport_IsUnknown(string content)
	{
		CoyoteResult result = await ReadAsync(await ReportAsync(content));

		Assert.Equal(CoyoteVerdict.Unknown, result.Verdict);
		Assert.Null(result.Replay);
	}

	[Theory]
	[InlineData("Sample.Tests.Run; whoami")]
	[InlineData("$(id)")]
	[InlineData("--list-tests")]
	public async Task ReadAsync_TestNameThatCannotBeInACommand_HasNoReplay(string name)
	{
		_ = await TraceAsync("t.coyote-trace");

		CoyoteResult result = await ReadAsync(await ReportAsync(Content("failed", name, "\"t.coyote-trace\"")));

		Assert.Equal(CoyoteVerdict.Failed, result.Verdict);
		Assert.Null(result.Replay);
	}

	[Theory]
	[InlineData("null")]
	[InlineData("\"\"")]
	[InlineData("\"../outside.coyote-trace\"")]
	[InlineData("\"missing.coyote-trace\"")]
	[InlineData("\"a\\u0000b\"")]
	public async Task ReadAsync_TraceThatIsNotInTheWorkspace_HasNoReplay(string trace)
	{
		CoyoteResult result = await ReadAsync(await ReportAsync(Content("failed", trace: trace)));

		Assert.Equal(CoyoteVerdict.Failed, result.Verdict);
		Assert.Null(result.TracePath);
		Assert.Null(result.Replay);
	}

	[Fact]
	public async Task ReadAsync_TracePathWithAShellCharacter_HasNoReplay()
	{
		_ = await TraceAsync("a$b.coyote-trace");

		CoyoteResult result = await ReadAsync(await ReportAsync(Content("failed", trace: "\"a$b.coyote-trace\"")));

		Assert.Null(result.Replay);
	}

	[Fact]
	public async Task ReadFolderAsync_ReadsEveryReportInNameOrder()
	{
		_ = await ReportAsync(Content("passed"), "b.coyote-report.json");
		_ = await ReportAsync("{", "a.coyote-report.json");
		_ = await ReportAsync("{", "other.json");

		IReadOnlyList<CoyoteResult> results =
			await CoyoteReportReader.ReadFolderAsync(_root, PROJECT, _root, TestContext.Current.CancellationToken);

		Assert.Equal([CoyoteVerdict.Unknown, CoyoteVerdict.Passed], results.Select(result => result.Verdict));
	}

	[Fact]
	public async Task ReadFolderAsync_MissingFolder_IsEmpty()
		=> Assert.Empty(await CoyoteReportReader.ReadFolderAsync(
			Path.Combine(_root, "none"), PROJECT, _root, TestContext.Current.CancellationToken));

	private static string Content(string verdict, string name = METHOD, string trace = "null", string reasons = "")
		=> $$"""{"version":1,"testName":"{{name}}","verdict":"{{verdict}}","tracePath":{{trace}},"iterations":100,"seed":1,"replayed":false,"reasons":[{{reasons}}],"bugs":[]}""";

	private Task<CoyoteResult> ReadAsync(string path)
		=> CoyoteReportReader.ReadAsync(path, PROJECT, _root, TestContext.Current.CancellationToken);

	private async Task<string> ReportAsync(string content, string file = "test.coyote-report.json")
	{
		string path = Path.Combine(_root, file);
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(true);
		return path;
	}

	private async Task<string> TraceAsync(string relative)
	{
		string path = Path.Combine([_root, .. relative.Split('/')]);
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, "trace", TestContext.Current.CancellationToken).ConfigureAwait(true);
		return path;
	}
}
