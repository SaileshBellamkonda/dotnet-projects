// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Tests for <see cref="AffectedTestService"/>, with a script in place of <c>dotnet</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AffectedTestServiceTests : IAsyncLifetime
{
	private readonly FakeProgram _fake = new();
	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);
		_repository.WriteFile("<Project />", "Directory.Build.props");
		_repository.WriteFile("<Project />", "Directory.Build.targets");
		_repository.WriteFile("""<Solution><Project Path="Tests/Tests.csproj" /></Solution>""", "Sample.slnx");
		_repository.WriteFile(
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup></Project>""",
			"Tests",
			"Tests.csproj");
		_repository.WriteFile("class TestsType { }\n", "Tests", "Code.cs");
		await _repository.CommitAllAsync().ConfigureAwait(false);
		_repository.WriteFile("class TestsType { } // changed\n", "Tests", "Code.cs");
	}

	public ValueTask DisposeAsync()
	{
		_repository.Dispose();
		_fake.Dispose();
		return ValueTask.CompletedTask;
	}

	[Fact]
	public async Task RunAsync_ListOnly_SelectsWithoutBuildingOrTesting()
	{
		AffectedTestReport report = await RunAsync(_fake.Write("echo \"$*\"", "echo %*"), listOnly: true);

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.True(report.SelectionOnly);
		Assert.Contains("no test was run", report.Detail, StringComparison.Ordinal);
		SelectedProject selected = Assert.Single(report.Selected);
		Assert.Equal("Tests/Code.cs changed in Tests/Tests.csproj", selected.Detail);
		Assert.Empty(report.Results);
		Assert.False(File.Exists(Path.Join(_fake.File("state"), "test", "build.log")));
	}

	[Fact]
	public async Task RunAsync_NewProjectOutsideTheSolution_IsUnknownAndNamesIt()
	{
		_repository.WriteFile("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "New", "New.csproj");

		AffectedTestReport report = await RunAsync(_fake.Write("exit 0", "exit /b 0"), listOnly: true);

		Assert.Equal(CheckOutcome.Unknown, report.Outcome);
		Assert.False(report.SelectionOnly);
		Assert.Contains("New/New.csproj", report.Detail, StringComparison.Ordinal);
		Assert.True(report.SelectedAllReason is not null);
	}

	[Fact]
	public async Task RunAsync_BuildThatFails_ReportsItsErrorsAndRunsNoTest()
	{
		IReadOnlyList<string> prefix = _fake.Write(
			"""
			[ "$2" = "build" ] || exit 0
			echo "Code.cs(1,1): error CS0103: invented [Tests.csproj]"
			exit 1
			""",
			"""
			if not "%2"=="build" exit /b 0
			echo Code.cs(1,1): error CS0103: invented [Tests.csproj]
			exit /b 1
			""");

		AffectedTestReport report = await RunAsync(prefix);

		Assert.Equal(CheckOutcome.Findings, report.Outcome);
		Assert.Equal("CS0103", Assert.Single(report.Build!.Diagnostics.Groups).Id);
		Assert.Empty(report.Results);
	}

	[Fact]
	public async Task RunAsync_CommandThatCouldNotRun_IsNotRun()
	{
		AffectedTestReport report = await RunAsync(_fake.Write("exit 75", "exit /b 75"));

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Contains("75", report.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_Tests_AreRunWithoutABuildAndInTheSolutionFolderOfTheBuild()
	{
		AffectedTestReport report = await RunAsync(_fake.Write("echo \"$*\"", "echo %*"));

		string log = await File.ReadAllTextAsync(Assert.Single(report.Results).LogPath!, TestContext.Current.CancellationToken);
		Assert.Contains("--no-build", log, StringComparison.Ordinal);
		Assert.Contains("-p:SolutionDir=", log, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Tests")]
	[InlineData("tests")]
	[InlineData("Tests/Tests.csproj")]
	public async Task RunAsync_NamedProject_RunsItWithoutAChangeAndSaysSo(string name)
	{
		await _repository.CommitAllAsync();

		AffectedTestReport report = await RunAsync(_fake.Write("echo \"$*\"", "echo %*"), named: name);

		Assert.EndsWith("Tests.csproj", Assert.Single(report.Results).Project, StringComparison.Ordinal);
		Assert.Contains("Only the named project was run", report.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_UnknownProjectName_IsNotRunAndNamesIt()
	{
		AffectedTestReport report = await RunAsync(_fake.Write("exit 0", "exit /b 0"), named: "Absent.Tests");

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Contains("Absent.Tests", report.Detail, StringComparison.Ordinal);
		Assert.Empty(report.Results);
	}

	[Fact]
	public async Task RunAsync_ClassThatIsNoClassName_IsNotRun()
	{
		AffectedTestReport report = await RunAsync(_fake.Write("exit 0", "exit /b 0"), named: "Tests", testClass: "--list-tests");

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
		Assert.Empty(report.Results);
	}

	private Task<AffectedTestReport> RunAsync(IReadOnlyList<string> prefix, bool listOnly = false, string? named = null, string? testClass = null)
	{
		AffectedTestRequest request = new()
		{
			Directory = _repository.Root,
			StateFolder = _fake.File("state"),
			ListOnly = listOnly,
			ProjectName = named,
			TestClass = testClass,
			Settings = new ExecutionSettings { CommandPrefix = prefix },
		};
		return new AffectedTestService().RunAsync(request, TestContext.Current.CancellationToken);
	}
}
