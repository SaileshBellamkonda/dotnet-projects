// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Tests for <see cref="VerifyService"/>, with a script in place of <c>dotnet</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VerifyServiceTests : IAsyncLifetime
{
	private const string PROJECT = "Tests/Tests.csproj";

	private readonly FakeProgram _fake = new();
	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);
		_repository.WriteFile("<Project />", "Directory.Build.props");
		_repository.WriteFile("<Project />", "Directory.Build.targets");
		_repository.WriteFile($"""<Solution><Project Path="{PROJECT}" /></Solution>""", "Sample.slnx");
		_repository.WriteFile(
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup><ItemGroup><PackageReference Include="xunit.v3" Version="1.0.0" /></ItemGroup></Project>""",
			"Tests",
			"Tests.csproj");
		await _repository.CommitAllAsync().ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		_repository.Dispose();
		_fake.Dispose();
		return ValueTask.CompletedTask;
	}

	[Theory]
	[InlineData("passed", CheckOutcome.Clean, VerifyEvidence.Tested)]
	[InlineData("incomplete", CheckOutcome.Unknown, VerifyEvidence.Unverified)]
	[InlineData("failed", CheckOutcome.Findings, VerifyEvidence.Tested)]
	public async Task RunAsync_ConcurrencyReport_DecidesWithTheTests(string verdict, CheckOutcome expected, VerifyEvidence evidence)
	{
		VerifyReport report = await RunAsync(Request(0, SampleTrx.Create(SampleTrx.Passed("A")), Report(verdict)));

		Assert.Equal(expected, report.Outcome);
		Assert.Equal(evidence, report.Evidence);
		CoyoteResult result = Assert.Single(Assert.Single(report.Projects).Concurrency);
		Assert.Equal(evidence, result.Evidence);
	}

	[Fact]
	public async Task RunAsync_FailedProperty_GivesItsReplay()
	{
		string trx = """
			<?xml version="1.0" encoding="utf-8"?>
			<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
			<TestDefinitions><UnitTest id="1"><TestMethod className="Sample.Tests" name="Holds" /></UnitTest></TestDefinitions>
			<Results><UnitTestResult testId="1" testName="Holds" outcome="Failed"><Output><ErrorInfo><Message>CsCheck.CsCheckException : Set seed: "-abc123" or -e CsCheck_Seed=-abc123 to reproduce.</Message></ErrorInfo></Output></UnitTestResult></Results>
			</TestRun>
			""";

		VerifyReport report = await RunAsync(Request(2, trx));

		Assert.Equal(CheckOutcome.Findings, report.Outcome);
		CsCheckFailure property = Assert.Single(Assert.Single(report.Projects).Properties);
		Assert.Equal("-abc123", property.Seed);
		Assert.Contains("--test Sample.Tests.Holds --seed=-abc123", property.Replay!.Verify, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(8)]
	[InlineData(75)]
	public async Task RunAsync_NothingExecuted_IsNotRunAndUnverified(int exitCode)
	{
		VerifyReport report = await RunAsync(Request(exitCode, trx: null));

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Equal(VerifyEvidence.Unverified, report.Evidence);
	}

	[Fact]
	public async Task RunAsync_NothingAffected_IsNotRun()
	{
		// Without a package, which would have to be restored for the selection not to be widened.
		_repository.WriteFile("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup></Project>""", "Tests", "Tests.csproj");
		await _repository.CommitAllAsync().ConfigureAwait(true);

		VerifyReport report = await RunAsync(Request(0, trx: null) with { ProjectPath = null });

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Empty(report.Projects);
	}

	[Fact]
	public async Task RunAsync_ChangedProjectOutsideTheSolution_IsUnknownAndNamed()
	{
		_repository.WriteFile("public class Changed { }", "Tests", "Changed.cs");
		_repository.WriteFile("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Other", "Other.csproj");

		VerifyReport report = await RunAsync(Request(0, SampleTrx.Create(SampleTrx.Passed("A"))) with { ProjectPath = null });

		Assert.Equal(CheckOutcome.Unknown, report.Outcome);
		Assert.Equal(VerifyEvidence.Unverified, report.Evidence);
		Assert.Contains("Not in the solution, so not checked: Other/Other.csproj.", report.Detail, StringComparison.Ordinal);
		Assert.Equal(CheckOutcome.Clean, Assert.Single(report.Projects).Outcome);
	}

	[Fact]
	public async Task RunAsync_SeedTestAndCap_ReachTheTestProcess()
	{
		VerifyRequest request = Request(0, SampleTrx.Create(SampleTrx.Passed("A")));
		request = request with
		{
			Test = "Sample.Tests.Holds",
			Seed = "abc123",
			Settings = request.Settings with { MaxParallelism = 3 },
		};

		VerifyReport report = await RunAsync(request);

		VerifyProjectResult project = Assert.Single(report.Projects);
		string log = await File.ReadAllTextAsync(project.LogPath!, TestContext.Current.CancellationToken);
		Assert.Contains("seed=abc123 threads=3", log, StringComparison.Ordinal);
		Assert.Contains("--filter-method Sample.Tests.Holds", log, StringComparison.Ordinal);
		Assert.Contains("did not fail", project.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_TraceThatNoTestReplays_IsUnknown()
	{
		_repository.WriteFile("{}", "sample.coyote-trace");
		VerifyRequest request = Request(0, SampleTrx.Create(SampleTrx.Passed("A")), Report("passed")) with
		{
			Test = "Sample.Tests.Holds",
			TracePath = "sample.coyote-trace",
		};

		VerifyReport report = await RunAsync(request);

		Assert.Equal(CheckOutcome.Unknown, report.Outcome);
	}

	[Theory]
	[InlineData("../outside.coyote-trace")]
	[InlineData("missing.coyote-trace")]
	public async Task RunAsync_TraceOutsideTheWorkspaceOrMissing_IsNotRun(string trace)
	{
		VerifyReport report = await RunAsync(Request(0, trx: null) with { Test = "Sample.Tests.Holds", TracePath = trace });

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Empty(report.Projects);
	}

	[Theory]
	[InlineData(PROJECT, "A.B", "x;y", null)]
	[InlineData(PROJECT, "A B", null, null)]
	[InlineData(PROJECT, null, "abc", null)]
	[InlineData(null, "A.B", null, "t")]
	public void FindProblem_ValuesThatCannotBeUsed_IsReported(string? project, string? test, string? seed, string? trace)
		=> Assert.NotNull(VerifyService.FindProblem(project, test, seed, trace));

	private static string Report(string verdict)
	{
		string bugs = verdict == "failed" ? "\"lost update\"" : string.Empty;
		string reasons = verdict == "incomplete" ? "\"NoSchedulingDecisions\"" : string.Empty;
		return $$"""{"version":1,"testName":"Sample.Tests.Holds","verdict":"{{verdict}}","tracePath":null,"iterations":5,"seed":1,"replayed":false,"reasons":[{{reasons}}],"bugs":[{{bugs}}]}""";
	}

	// The script prints what it was given and puts the reports where the test run would.
	private VerifyRequest Request(int exitCode, string? trx, string? coyote = null)
	{
		string trxSample = _fake.File("sample.trx");
		string coyoteSample = _fake.File("sample.json");
		File.Delete(trxSample);
		File.Delete(coyoteSample);
		if (trx is not null)
		{
			File.WriteAllText(trxSample, trx);
		}

		if (coyote is not null)
		{
			File.WriteAllText(coyoteSample, coyote);
		}

		string shell = $"""
			echo "$* seed=$CsCheck_Seed threads=$CsCheck_Threads"
			if [ -f "{coyoteSample}" ]; then mkdir -p "$AGENTDOTNET_REPORT_DIR"; cp "{coyoteSample}" "$AGENTDOTNET_REPORT_DIR/a.coyote-report.json"; fi
			while [ $# -gt 0 ]; do
			if [ "$1" = "--results-directory" ] && [ -f "{trxSample}" ]; then cp "{trxSample}" "$2/out.trx"; fi
			shift
			done
			exit {exitCode}
			""";
		string batch = $"""
			echo %* seed=%CsCheck_Seed% threads=%CsCheck_Threads%
			if exist "{coyoteSample}" mkdir "%AGENTDOTNET_REPORT_DIR%" 2>nul
			if exist "{coyoteSample}" copy "{coyoteSample}" "%AGENTDOTNET_REPORT_DIR%\a.coyote-report.json" >nul
			:next
			if "%~1"=="" goto done
			if "%~1"=="--results-directory" if exist "{trxSample}" copy "{trxSample}" "%~2\out.trx" >nul
			shift
			goto next
			:done
			exit /b {exitCode}
			""";
		return new VerifyRequest
		{
			Directory = _repository.Root,
			ProjectPath = PROJECT,
			StateFolder = _fake.File("state"),
			Settings = new ExecutionSettings { CommandPrefix = _fake.Write(shell, batch) },
		};
	}

	private static Task<VerifyReport> RunAsync(VerifyRequest request)
		=> new VerifyService().RunAsync(request, TestContext.Current.CancellationToken);
}
