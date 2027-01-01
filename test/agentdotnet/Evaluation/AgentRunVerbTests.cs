// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers recording agent runs and comparing the two modes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AgentRunVerbTests : IDisposable
{
	private readonly string _directory = Directory.CreateTempSubdirectory("evaluation").FullName;

	private readonly StringWriter _output = new();

	private readonly StringWriter _error = new();

	private string Runs => Path.Combine(_directory, "runs.jsonl");

	public void Dispose()
	{
		Directory.Delete(_directory, recursive: true);
		_output.Dispose();
		_error.Dispose();
	}

	[Fact]
	public async Task Record_ShouldAppendOneJsonLinePerRun()
	{
		Assert.Equal(0, await RecordAsync("compile-error", "without", 12, 45000, 2100, success: true));
		Assert.Equal(0, await RecordAsync("compile-error", "with", 8, 30000, 1500, success: false));

		string[] lines = await File.ReadAllLinesAsync(Runs, TestContext.Current.CancellationToken);
		Assert.Equal(2, lines.Length);
		using JsonDocument json = JsonDocument.Parse(lines[1]);
		JsonElement run = json.RootElement;
		Assert.Equal("compile-error", run.GetProperty("task").GetString());
		Assert.Equal("with", run.GetProperty("mode").GetString());
		Assert.Equal("m1", run.GetProperty("model").GetString());
		Assert.Equal("high", run.GetProperty("effort").GetString());
		Assert.Equal(8, run.GetProperty("iterations").GetInt32());
		Assert.Equal(30000, run.GetProperty("inputTokens").GetInt64());
		Assert.Equal(1500, run.GetProperty("outputTokens").GetInt64());
		Assert.False(run.GetProperty("success").GetBoolean());
		Assert.Equal("abc123", run.GetProperty("commit").GetString());
	}

	[Fact]
	public async Task Record_ShouldPrintTheLineItAppends()
	{
		int exitCode = await RecordVerb.RunAsync(
			Arguments("compile-error", "with", 1, 1, 1, success: true), _output, _error, TestContext.Current.CancellationToken);

		Assert.Equal(0, exitCode);
		string line = Assert.Single(await File.ReadAllLinesAsync(Runs, TestContext.Current.CancellationToken));
		Assert.Equal(line + Environment.NewLine, _output.ToString());
	}

	[Theory]
	[InlineData("--task", "other")]
	[InlineData("--mode", "both")]
	[InlineData("--iterations", "-1")]
	[InlineData("--input-tokens", "many")]
	[InlineData("--success", "yes")]
	[InlineData("--model", " ")]
	[InlineData("--unknown", "x")]
	public async Task Record_ShouldRejectABadValueAndWriteNothing(string name, string value)
	{
		int exitCode = await RecordVerb.RunAsync(
			[.. Arguments("compile-error", "with", 1, 1, 1, success: true), name, value],
			_output,
			_error,
			TestContext.Current.CancellationToken);

		Assert.Equal(1, exitCode);
		Assert.NotEmpty(_error.ToString());
		Assert.False(File.Exists(Runs));
	}

	[Fact]
	public async Task Record_ShouldRejectARunWithAMissingValue()
	{
		int exitCode = await RecordVerb.RunAsync(["--output", Runs], _output, _error, TestContext.Current.CancellationToken);

		Assert.Equal(1, exitCode);
		Assert.NotEmpty(_error.ToString());
	}

	[Fact]
	public async Task Compare_ShouldPutTheMediansOfTheTwoModesSideBySide()
	{
		await RecordAsync("compile-error", "without", 10, 40000, 2000, success: true);
		await RecordAsync("compile-error", "without", 14, 50000, 3000, success: false);
		await RecordAsync("compile-error", "with", 8, 30000, 1500, success: true);
		await RecordAsync("failing-test", "with", 5, 1000, 100, success: true);

		int exitCode = await CompareAsync();

		Assert.Equal(0, exitCode);
		string[] rows = [.. _output.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries)
			.Select(static row => string.Join(' ', row.Split(' ', StringSplitOptions.RemoveEmptyEntries)))];
		Assert.Equal(
			[
				"model m1, effort high, commit abc123",
				"task measure without with",
				"compile-error runs 2 1",
				"compile-error passed 1 1",
				"compile-error iterations 12 8",
				"compile-error input tokens 45000 30000",
				"compile-error output tokens 2500 1500",
				"failing-test runs 0 1",
				"failing-test passed - 1",
				"failing-test iterations - 5",
				"failing-test input tokens - 1000",
				"failing-test output tokens - 100",
			],
			rows);
	}

	[Fact]
	public async Task Compare_ShouldNotMixModelsEffortsOrCommits()
	{
		await RecordAsync("compile-error", "without", 10, 1, 1, success: true);
		await RecordVerb.RunAsync(
			[.. Arguments("compile-error", "with", 8, 1, 1, success: true), "--model", "m2"],
			TextWriter.Null,
			_error,
			TestContext.Current.CancellationToken);

		await CompareAsync();

		string text = _output.ToString();
		Assert.Contains("model m1,", text, StringComparison.Ordinal);
		Assert.Contains("model m2,", text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("not json\n")]
	[InlineData("{\"task\":\"compile-error\"}\n")]
	public async Task Compare_ShouldRejectAFileWithoutReadableRuns(string? content)
	{
		if (content is not null)
		{
			await File.WriteAllTextAsync(Runs, content, TestContext.Current.CancellationToken);
		}

		int exitCode = await CompareAsync();

		Assert.Equal(1, exitCode);
		Assert.NotEmpty(_error.ToString());
	}

	private string[] Arguments(string task, string mode, int iterations, long input, long output, bool success) =>
	[
		"--output", Runs, "--task", task, "--mode", mode, "--model", "m1", "--effort", "high",
		"--iterations", iterations.ToString(CultureInfo.InvariantCulture),
		"--input-tokens", input.ToString(CultureInfo.InvariantCulture),
		"--output-tokens", output.ToString(CultureInfo.InvariantCulture),
		"--success", success ? "true" : "false",
		"--commit", "abc123",
	];

	private Task<int> RecordAsync(string task, string mode, int iterations, long input, long output, bool success) =>
		RecordVerb.RunAsync(
			Arguments(task, mode, iterations, input, output, success), TextWriter.Null, _error, TestContext.Current.CancellationToken);

	private Task<int> CompareAsync() =>
		CompareVerb.RunAsync(["--input", Runs], _output, _error, TestContext.Current.CancellationToken);
}
