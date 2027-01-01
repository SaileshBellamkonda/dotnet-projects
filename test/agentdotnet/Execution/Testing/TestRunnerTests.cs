// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Tests for <see cref="TestRunner"/>, with a script in place of <c>dotnet test</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestRunnerTests : IDisposable
{
	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Theory]
	[InlineData(0, CheckOutcome.Unknown)]
	[InlineData(2, CheckOutcome.Findings)]
	[InlineData(8, CheckOutcome.NotRun)]
	[InlineData(1, CheckOutcome.NotRun)]
	[InlineData(75, CheckOutcome.NotRun)]
	public async Task RunAsync_ExitCodeWithoutAReportOption_GivesTheOutcomeWithoutCounts(int exitCode, CheckOutcome expected)
	{
		TestRunResult result = await RunAsync(exitCode, report: null, package: null);

		TestProjectResult project = Assert.Single(result.Projects);
		Assert.Equal(expected, project.Outcome);
		Assert.Equal(expected, result.Outcome);
		Assert.Null(project.Passed);
		Assert.DoesNotContain("--report", await File.ReadAllTextAsync(project.LogPath!, TestContext.Current.CancellationToken), StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_ExitCodeZeroWithoutAReport_SaysWhichPackageWritesOne()
	{
		TestRunResult result = await RunAsync(0, report: null, package: null);

		Assert.Contains("Microsoft.Testing.Extensions.TrxReport", Assert.Single(result.Projects).Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_ProjectThatDoesNotEvaluate_IsUnknownAndSaysWhy()
	{
		string path = _fake.File("Broken.Tests.csproj");
		await File.WriteAllTextAsync(path, "<Project", TestContext.Current.CancellationToken);
		SelectionResult selection = new()
		{
			Projects = [new SelectedProject { ProjectPath = path, Reason = SelectionReason.ProjectChanged, Detail = "changed" }],
		};

		TestRunResult result = await Runner(0, null).RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
		Assert.Contains("could not be evaluated", Assert.Single(result.Projects).Detail, StringComparison.Ordinal);
		Assert.Contains("Broken.Tests.csproj", Assert.Single(result.Projects).Detail, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("xunit.v3", "--report-xunit-trx")]
	[InlineData("xunit.v3.mtp-v2", "--report-xunit-trx")]
	[InlineData("Microsoft.Testing.Extensions.TrxReport", "--report-trx")]
	public async Task RunAsync_ProjectWithAReportPackage_AsksForTheReportAndReadsIt(string package, string option)
	{
		TestRunResult result = await RunAsync(0, SampleTrx.Create(SampleTrx.Passed("A"), SampleTrx.Passed("B")), package);

		TestProjectResult project = Assert.Single(result.Projects);
		Assert.Equal(CheckOutcome.Clean, project.Outcome);
		Assert.Equal((2, 0, 0), (project.Passed, project.Failed, project.Skipped));
		Assert.Contains(option, await File.ReadAllTextAsync(project.LogPath!, TestContext.Current.CancellationToken), StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_ReportWithAFailure_IsAFindingWhateverTheExitCode()
	{
		TestRunResult result = await RunAsync(1, SampleTrx.Create(SampleTrx.Failed("A", "broken")), "xunit.v3");

		Assert.Equal(CheckOutcome.Findings, result.Outcome);
		Assert.Equal("A", Assert.Single(Assert.Single(result.Projects).Failures).Name);
	}

	[Theory]
	[InlineData(0, CheckOutcome.Unknown)]
	[InlineData(2, CheckOutcome.Findings)]
	public async Task RunAsync_ExpectedReportThatIsMissing_HasNoCounts(int exitCode, CheckOutcome expected)
	{
		TestRunResult result = await RunAsync(exitCode, report: null, "xunit.v3");

		TestProjectResult project = Assert.Single(result.Projects);
		Assert.Equal(expected, project.Outcome);
		Assert.Null(project.Passed);
	}

	[Theory]
	[InlineData("<TestRun", CheckOutcome.Unknown)]
	[InlineData(null, CheckOutcome.NotRun)]
	public async Task RunAsync_ReportWithoutAnExecutedTestOrThatCannotBeRead_IsNotClean(string? content, CheckOutcome expected)
	{
		TestRunResult result = await RunAsync(0, content ?? SampleTrx.Create(SampleTrx.Skipped("A")), "xunit.v3");

		Assert.Equal(expected, result.Outcome);
	}

	[Fact]
	public async Task RunAsync_SecondRun_DoesNotReadTheFirstReport()
	{
		_ = await RunAsync(0, SampleTrx.Create(SampleTrx.Passed("A")), "xunit.v3");

		TestRunResult result = await RunAsync(0, report: null, "xunit.v3");

		Assert.Equal(CheckOutcome.Unknown, result.Outcome);
	}

	[Fact]
	public async Task RunAsync_EverythingSelectedButNothingKnown_IsNotRun()
	{
		SelectionResult selection = new() { Projects = [], SelectedAllReason = "The solution could not be read." };

		TestRunResult result = await Runner(0, null).RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, result.Outcome);
		Assert.Equal("The solution could not be read.", result.Detail);
	}

	[Fact]
	public async Task RunAsync_NothingSelected_IsCleanAndSaysSo()
	{
		TestRunResult result = await Runner(1, null).RunAsync(
			new SelectionResult { Projects = [] },
			_fake.File("results"),
			cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.Clean, result.Outcome);
		Assert.NotNull(result.Detail);
	}

	[Fact]
	public async Task RunAsync_FailureWithASecretAndALongText_IsRedactedAndCapped()
	{
		string message = "Password=Zx9-invented " + new string('a', 2000);
		string stack = string.Join('\n', Enumerable.Range(0, 50).Select(static line => $"at Frame{line}()"));

		TestRunResult result = await RunAsync(2, SampleTrx.Create(SampleTrx.Failed("C", message, stack)), "xunit.v3");

		TestFailure failure = Assert.Single(Assert.Single(result.Projects).Failures);
		Assert.Equal("C", failure.Name);
		Assert.DoesNotContain("Zx9-invented", failure.Message, StringComparison.Ordinal);
		Assert.True(failure.Message.Length <= 500);
		Assert.Equal(5, failure.StackTrace!.Split('\n').Length);
	}

	[Fact]
	public async Task RunAsync_ManyFailuresAndOneTimeout_CountsAllAndKeepsTheFirst()
	{
		string[] results =
		[
			.. Enumerable.Range(0, 24).Select(static number => SampleTrx.Failed($"T{number}", "broken")),
			"""<UnitTestResult testName="Slow" outcome="Timeout" />""",
		];

		TestRunResult run = await RunAsync(2, SampleTrx.Create(results), "xunit.v3");

		TestProjectResult project = Assert.Single(run.Projects);
		Assert.Equal(25, project.Failed);
		Assert.Equal(20, project.Failures.Count);
		Assert.Equal(5, project.OmittedFailures);
	}

	[Theory]
	[InlineData(0, CheckOutcome.NotRun)]
	[InlineData(2, CheckOutcome.Findings)]
	[InlineData(8, CheckOutcome.NotRun)]
	public async Task RunAsync_ExcludedTraits_ArePassedOnAndNeverClean(int exitCode, CheckOutcome expected)
	{
		string[] traits = ["Category=Docker", "Category=ContainerLab"];

		TestRunResult result = await RunAsync(exitCode, SampleTrx.Create(SampleTrx.Passed("A")), "xunit.v3", traits);

		TestProjectResult project = Assert.Single(result.Projects);
		Assert.Equal(expected, result.Outcome);
		Assert.Equal(expected, project.Outcome);
		Assert.Equal(traits, project.NotRunTraits);
		Assert.Contains("Category=Docker, Category=ContainerLab", result.Detail, StringComparison.Ordinal);
		string log = await File.ReadAllTextAsync(project.LogPath!, TestContext.Current.CancellationToken);
		Assert.Contains("--filter-not-trait Category=Docker Category=ContainerLab", log, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_ExcludedTraitsForAnotherFramework_DoesNotStartTheProject()
	{
		TestRunResult result = await RunAsync(0, report: null, "Microsoft.Testing.Extensions.TrxReport", "Category=Docker");

		TestProjectResult project = Assert.Single(result.Projects);
		Assert.Equal(CheckOutcome.NotRun, result.Outcome);
		Assert.Null(project.LogPath);
		Assert.Equal(["Category=Docker"], project.NotRunTraits);
	}

	[Theory]
	[InlineData("Docker")]
	[InlineData("Category=")]
	[InlineData("=Docker")]
	[InlineData("--list-tests=true")]
	public void ExcludedTraits_NotANameAndValue_Throws(string trait)
		=> Assert.Throws<ArgumentException>(() => new ExecutionSettings { ExcludedTraits = [trait] });

	// The script prints its arguments and puts the report, if any, into the results folder it was given.
	private TestRunner Runner(int exitCode, string? report, params string[] excluded)
	{
		string sample = _fake.File("sample.trx");
		File.Delete(sample);
		if (report is not null)
		{
			File.WriteAllText(sample, report);
		}

		string shell = $"""
			echo "$*"
			while [ $# -gt 0 ]; do
			if [ "$1" = "--results-directory" ] && [ -f "{sample}" ]; then cp "{sample}" "$2/out.trx"; fi
			shift
			done
			exit {exitCode}
			""";
		string batch = $"""
			echo %*
			:next
			if "%~1"=="" goto done
			if "%~1"=="--results-directory" if exist "{sample}" copy "{sample}" "%~2\out.trx" >nul
			shift
			goto next
			:done
			exit /b {exitCode}
			""";
		return new TestRunner(new ExecutionSettings { CommandPrefix = _fake.Write(shell, batch), ExcludedTraits = excluded });
	}

	private async Task<TestRunResult> RunAsync(int exitCode, string? report, string? package, params string[] excluded)
	{
		string reference = package is null ? string.Empty : $"""<ItemGroup><PackageReference Include="{package}" Version="1.0.0" /></ItemGroup>""";
		string path = _fake.File("Sample.Tests.csproj");
		await File.WriteAllTextAsync(path, $"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>{reference}</Project>""", TestContext.Current.CancellationToken).ConfigureAwait(false);
		SelectionResult selection = new()
		{
			Projects = [new SelectedProject { ProjectPath = path, Reason = SelectionReason.ProjectChanged, Detail = "changed" }],
		};

		return await Runner(exitCode, report, excluded).RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(false);
	}
}
