// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers the <c>inject</c> verb with fakes for git and dotnet.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InjectVerbTests : IDisposable
{
	private const string A = "test/a/A.Tests.csproj";

	private const string B = "test/b/B.Tests.csproj";

	private readonly FakeRepository _repository = new("src/a/A.csproj", A, B);

	private readonly StringWriter _output = new();

	private readonly StringWriter _error = new();

	public void Dispose()
	{
		_repository.Dispose();
		_output.Dispose();
		_error.Dispose();
	}

	[Fact]
	public async Task Run_ShouldRecordWhatTheFaultBreaksWithoutWhatFailedBefore()
	{
		_repository.Test = static (project, source) => (project, source) switch
		{
			(A, "broken") => (2, [("A.Old", "Failed"), ("A.New", "Failed"), ("A.Off", "NotExecuted")]),
			(A, _) => (2, [("A.Old", "Failed"), ("A.New", "Passed")]),
			(B, "broken") => (1, []),
			_ => (0, [("B.Passes", "Passed")]),
		};

		int exitCode = await RunAsync(_repository.WriteFaults(("f1", "sound", "broken")));

		Assert.Equal(0, exitCode);
		TruthSet truth = ReadTruth();
		Assert.Equal("abc123", truth.Commit);
		FaultResult fault = Assert.Single(truth.Faults);
		Assert.Equal("f1", fault.Id);
		Assert.Equal([new TestId(A, "A.New")], fault.Result.FailedTests);
		Assert.Equal([B], fault.Result.BrokenProjects);
		Assert.Equal([new TestId(A, "A.Off")], fault.Result.SkippedTests);
		Assert.Empty(fault.Result.NotRunProjects);
		Assert.Equal([new TestId(A, "A.Old")], truth.Baseline.FailedTests);
	}

	[Fact]
	public async Task Run_ShouldRecordProjectsWithoutAJudgementAsNotRun()
	{
		_repository.Test = static (project, _) => project == A ? (8, []) : (1, []);

		await RunAsync(_repository.WriteFaults(("f1", "sound", "broken")));

		FaultResult fault = Assert.Single(ReadTruth().Faults);
		Assert.Equal([A, B], fault.Result.NotRunProjects);
		Assert.Empty(fault.Result.BrokenProjects);
	}

	[Fact]
	public async Task Run_ShouldTestEveryTestProjectOfTheFilterThroughThePrefixAndRemoveTheTree()
	{
		await RunAsync(_repository.WriteFaults(("f1", "sound", "broken")), "--prefix", "gate", "--exclude-trait", "Category=Docker");

		Assert.Contains($"git worktree add --detach {_repository.Tree} abc123", _repository.Commands);
		Assert.Equal($"git worktree remove --force {_repository.Tree}", _repository.Commands[^1]);
		Assert.False(Directory.Exists(_repository.Tree));
		List<string> runs = [.. _repository.Commands.Where(static command => command.StartsWith("gate ", StringComparison.Ordinal))];
		Assert.Equal(4, runs.Count);
		Assert.All(runs, static run =>
		{
			Assert.Contains("dotnet test --project test/", run, StringComparison.Ordinal);
			Assert.Contains("--report-xunit-trx", run, StringComparison.Ordinal);
			Assert.EndsWith("--filter-not-trait Category=Docker", run, StringComparison.Ordinal);
		});
		Assert.Equal(["Category=Docker"], ReadTruth().ExcludedTraits);
	}

	[Fact]
	public async Task Run_ShouldFailBeforeAnyTestWhenAFaultTextIsNotThere()
	{
		int exitCode = await RunAsync(_repository.WriteFaults(("f1", "sound", "broken"), ("f2", "absent", "x")));

		Assert.Equal(2, exitCode);
		Assert.DoesNotContain(_repository.Commands, static command => command.StartsWith("dotnet test", StringComparison.Ordinal));
		Assert.Contains("f2", _error.ToString(), StringComparison.Ordinal);
		Assert.False(Directory.Exists(_repository.Tree));
	}

	[Fact]
	public async Task Run_ShouldStopWhenTheGateDidNotRun()
	{
		_repository.Test = static (_, _) => (75, []);

		int exitCode = await RunAsync(_repository.WriteFaults(("f1", "sound", "broken")));

		Assert.Equal(2, exitCode);
		Assert.False(File.Exists(_repository.Truth));
		Assert.False(Directory.Exists(_repository.Tree));
	}

	[Fact]
	public async Task Run_ShouldRefuseATreeInsideTheRepository()
	{
		int exitCode = await InjectVerb.RunAsync(
			["--directory", _repository.Repository, "--faults", _repository.WriteFaults(("f1", "sound", "broken")), "--solution", "all.slnf", "--output", _repository.Truth, "--worktree", "lane"],
			_repository,
			_output,
			_error,
			TestContext.Current.CancellationToken);

		Assert.Equal(1, exitCode);
		Assert.DoesNotContain(_repository.Commands, static command => command.StartsWith("git worktree", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("--fault", "unknown")]
	[InlineData("--unknown", "x")]
	public async Task Run_ShouldRejectBadArguments(string name, string value)
	{
		int exitCode = await RunAsync(_repository.WriteFaults(("f1", "sound", "broken")), name, value);

		Assert.Equal(1, exitCode);
		Assert.NotEmpty(_error.ToString());
	}

	private Task<int> RunAsync(string faults, params string[] more) => InjectVerb.RunAsync(
		["--directory", _repository.Repository, "--faults", faults, "--solution", "all.slnf", "--output", _repository.Truth, "--worktree", _repository.Tree, .. more],
		_repository,
		_output,
		_error,
		TestContext.Current.CancellationToken);

	private TruthSet ReadTruth() =>
		JsonSerializer.Deserialize(File.ReadAllText(_repository.Truth), EvaluationJsonContext.Default.TruthSet)!;
}
