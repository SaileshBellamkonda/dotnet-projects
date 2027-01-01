// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers the report of what a selection would have missed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckSelectionVerbTests : IDisposable
{
	private readonly string _truth = Path.GetTempFileName();

	private readonly StringWriter _output = new();

	private readonly StringWriter _error = new();

	public CheckSelectionVerbTests()
	{
		TruthSet truth = new()
		{
			Commit = "abc123",
			Solution = "all.slnf",
			ExcludedTraits = [],
			Baseline = new RunResult { FailedTests = [], BrokenProjects = [], NotRunProjects = [], SkippedTests = [] },
			Faults =
			[
				new FaultResult
				{
					Id = "f1",
					File = "A.cs",
					Result = new RunResult
					{
						FailedTests = [new TestId("test/a/A.Tests.csproj", "A.Fails")],
						BrokenProjects = ["test/b/B.Tests.csproj"],
						NotRunProjects = ["test/c/C.Tests.csproj"],
						SkippedTests = [],
					},
				},
			],
		};
		File.WriteAllText(_truth, JsonSerializer.Serialize(truth, EvaluationJsonContext.Default.TruthSet));
	}

	public void Dispose()
	{
		File.Delete(_truth);
		_output.Dispose();
		_error.Dispose();
	}

	[Fact]
	public async Task Run_ShouldListEveryFailureOutsideTheSelection()
	{
		int exitCode = await RunAsync("--fault", "f1", "--selected", "test/b/B.Tests.csproj");

		Assert.Equal(3, exitCode);
		using JsonDocument json = JsonDocument.Parse(_output.ToString());
		JsonElement missed = Assert.Single(json.RootElement.GetProperty("missedTests").EnumerateArray());
		Assert.Equal("A.Fails", missed.GetProperty("name").GetString());
		Assert.Empty(json.RootElement.GetProperty("missedBrokenProjects").EnumerateArray());
		Assert.Equal("test/c/C.Tests.csproj", Assert.Single(json.RootElement.GetProperty("unknownProjects").EnumerateArray()).GetString());
	}

	[Fact]
	public async Task Run_ShouldSucceedWhenNothingFailingIsLeftOut()
	{
		int exitCode = await RunAsync("--fault", "f1", "--selected", @"test\a\A.Tests.csproj", "--selected", "test/b/B.Tests.csproj");

		Assert.Equal(0, exitCode);
	}

	[Theory]
	[InlineData]
	[InlineData("--fault", "unknown")]
	public async Task Run_ShouldRejectAnUnknownFault(params string[] arguments)
	{
		int exitCode = await RunAsync(arguments);

		Assert.Equal(1, exitCode);
		Assert.NotEmpty(_error.ToString());
	}

	private Task<int> RunAsync(params string[] arguments) =>
		CheckSelectionVerb.RunAsync(["--truth", _truth, .. arguments], _output, _error, TestContext.Current.CancellationToken);
}
