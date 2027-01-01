// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Testing;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Tests for <see cref="CsCheckFailureReader"/> on the failures that <see cref="TestRunner"/> reads from a TRX report.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CsCheckReportTests : IDisposable
{
	private const string REPORT = """
		<?xml version="1.0" encoding="utf-8"?>
		<TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
		<TestDefinitions>
		<UnitTest name="adds up" id="1"><TestMethod className="Sample.SumTests" name="Sum_IsCommutative" /></UnitTest>
		</TestDefinitions>
		<Results>
		<UnitTestResult testId="1" testName="adds up" outcome="Failed"><Output><ErrorInfo><Message>CsCheck.CsCheckException : Set seed: "61p-apqFle-1" or -e CsCheck_Seed=61p-apqFle-1 to reproduce (3 shrinks, 96 skipped, 100 total).
		1247</Message></ErrorInfo></Output></UnitTestResult>
		</Results>
		</TestRun>
		""";

	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Fact]
	public async Task Read_FailureOfATrxReport_NamesTheMethodAndTheSeed()
	{
		string sample = _fake.File("sample.trx");
		await File.WriteAllTextAsync(sample, REPORT, TestContext.Current.CancellationToken);
		string project = _fake.File("Sample.Tests.csproj");
		await File.WriteAllTextAsync(
			project,
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include="xunit.v3" Version="1.0.0" /></ItemGroup></Project>""",
			TestContext.Current.CancellationToken);
		string shell = $"""
			while [ $# -gt 0 ]; do
			if [ "$1" = "--results-directory" ]; then cp "{sample}" "$2/out.trx"; fi
			shift
			done
			exit 2
			""";
		string batch = $"""
			:next
			if "%~1"=="" goto done
			if "%~1"=="--results-directory" copy "{sample}" "%~2\out.trx" >nul
			shift
			goto next
			:done
			exit /b 2
			""";
		TestRunner runner = new(new ExecutionSettings { CommandPrefix = _fake.Write(shell, batch) });
		SelectionResult selection = new()
		{
			Projects = [new SelectedProject { ProjectPath = project, Reason = SelectionReason.ProjectChanged, Detail = "changed" }],
		};

		TestRunResult run = await runner.RunAsync(selection, _fake.File("results"), cancellationToken: TestContext.Current.CancellationToken);

		CsCheckFailure? result = CsCheckFailureReader.Read(Assert.Single(Assert.Single(run.Projects).Failures), project);
		Assert.NotNull(result);
		Assert.Equal("Sample.SumTests.Sum_IsCommutative", result.Test);
		Assert.Equal("61p-apqFle-1", result.Seed);
		Assert.NotNull(result.Replay);
	}
}
