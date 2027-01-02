// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Tests for how <see cref="TestRunner"/> schedules several projects, with a script in place of <c>dotnet test</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestSchedulingTests : IDisposable
{
	// Each run marks its project folder and waits some seconds for the mark of the other one.
	private const string MEET_SHELL = """
		: > started
		i=0
		while [ $i -lt 100 ]; do
		[ -f ../A/started ] && [ -f ../B/started ] && exit 0
		sleep 0.1
		i=$((i+1))
		done
		exit 1
		""";

	private const string MEET_BATCH = """
		echo.>started
		set /a i=0
		:wait
		if exist ..\A\started if exist ..\B\started exit /b 0
		set /a i+=1
		if %i% GEQ 10 exit /b 1
		ping -n 2 127.0.0.1 >nul
		goto wait
		""";

	// Fails while another run holds the folder that both would make.
	private const string ALONE_SHELL = """
		mkdir ../held || exit 1
		sleep 0.5
		rmdir ../held
		""";

	private const string ALONE_BATCH = """
		mkdir ..\held || exit /b 1
		ping -n 2 127.0.0.1 >nul
		rmdir ..\held
		exit /b 0
		""";

	// Fails in a folder that holds a file named fail.
	private const string FAIL_SHELL = "[ -f fail ] && exit 2; exit 0";

	private const string FAIL_BATCH = """
		if exist fail exit /b 2
		exit /b 0
		""";

	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Fact]
	public async Task RunAsync_TwoAtATime_RunsTheProjectsTogetherAndKeepsTheirLogsApart()
	{
		SelectionResult selection = Projects("A", "B");

		TestRunResult result = await Runner(MEET_SHELL, MEET_BATCH, parallel: 2).RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.All(result.Projects, static project => Assert.Equal(0, project.ExitCode));
		Assert.Equal(selection.Projects.Select(static project => project.ProjectPath), result.Projects.Select(static project => project.Project));
		Assert.Equal(2, result.Projects.Select(static project => project.LogPath).Distinct(StringComparer.Ordinal).Count());
	}

	[Theory]
	[InlineData(1, true)]
	[InlineData(4, false)]
	public async Task RunAsync_LimitOfOneOrProjectsNotBuilt_KeepsThemApart(int parallel, bool built)
	{
		TestRunner runner = Runner(ALONE_SHELL, ALONE_BATCH, parallel, built);

		TestRunResult result = await runner.RunAsync(Projects("A", "B"), _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.All(result.Projects, static project => Assert.Equal(0, project.ExitCode));
	}

	[Fact]
	public async Task RunAsync_RecordedTimes_StartTheShortestFirstAndReportInTheOrderOfTheSelection()
	{
		SelectionResult selection = Projects("A", "B", "C");
		string durations = _fake.File("durations.txt");
		await File.WriteAllLinesAsync(durations, [$"9000\t{selection.Projects[0].ProjectPath}", $"1000\t{selection.Projects[1].ProjectPath}"], TestContext.Current.CancellationToken);
		List<string> finished = [];

		TestRunResult result = await new TestRunner(Settings("exit 0", "exit /b 0", 1))
		{
			NoBuild = true,
			DurationsPath = durations,
			Completed = project => finished.Add(Path.GetFileNameWithoutExtension(project.Project)),
		}.RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		// C has no recorded time, so it comes last.
		Assert.Equal(["B", "A", "C"], finished);
		Assert.Equal(["A", "B", "C"], result.Projects.Select(static project => Path.GetFileNameWithoutExtension(project.Project)));
		Assert.All(result.Projects, static project => Assert.NotNull(project.Seconds));
		Assert.Equal(3, (await File.ReadAllLinesAsync(durations, TestContext.Current.CancellationToken)).Length);
	}

	[Fact]
	public async Task RunAsync_StopAtFirstFailure_StartsNoFurtherProjectAndIsNotClean()
	{
		SelectionResult selection = Projects("A", "B");
		await File.WriteAllTextAsync(_fake.File(Path.Join("A", "fail")), string.Empty, TestContext.Current.CancellationToken);

		TestRunResult result = await new TestRunner(Settings(FAIL_SHELL, FAIL_BATCH, 1)) { NoBuild = true, StopAtFirstFailure = true }
			.RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Findings, result.Outcome);
		Assert.Equal(CheckOutcome.NotRun, result.Projects[1].Outcome);
		Assert.Null(result.Projects[1].LogPath);
		Assert.Contains("Stopped at the first failure, so not run: B.", result.Detail, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a", null)]
	[InlineData(null, 5)]
	public async Task RunAsync_DeferredProject_IsNamedAndNotRun(string? name, int? seconds)
	{
		SelectionResult selection = Projects("A", "B");
		string durations = _fake.File("durations.txt");
		await File.WriteAllLinesAsync(durations, [$"9000\t{selection.Projects[0].ProjectPath}"], TestContext.Current.CancellationToken);

		TestRunResult result = await new TestRunner(Settings("exit 0", "exit /b 0", 1))
		{
			DurationsPath = durations,
			DeferredProjects = name is null ? [] : [name],
			DeferSlowerThan = seconds is int limit ? TimeSpan.FromSeconds(limit) : null,
		}.RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, result.Projects[0].Outcome);
		Assert.Null(result.Projects[0].ExitCode);
		Assert.NotNull(result.Projects[1].ExitCode);
		Assert.NotEqual(CheckOutcome.Clean, result.Outcome);
		Assert.Contains("Deferred, so not run: A.", result.Detail, StringComparison.Ordinal);
	}

	private ExecutionSettings Settings(string shell, string batch, int parallel)
		=> new() { CommandPrefix = _fake.Write(shell, batch), MaxParallelProjects = parallel };

	private TestRunner Runner(string shell, string batch, int parallel, bool built = true)
		=> new(Settings(shell, batch, parallel)) { NoBuild = built };

	// One folder each, which is the working directory of its run.
	private SelectionResult Projects(params string[] names)
		=> new()
		{
			Projects =
			[
				.. names.Select(name =>
				{
					string path = Path.Join(Directory.CreateDirectory(_fake.File(name)).FullName, name + ".csproj");
					File.WriteAllText(path, """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""");
					return new SelectedProject { ProjectPath = path, Reason = SelectionReason.ProjectChanged, Detail = "changed" };
				}),
			],
		};
}
