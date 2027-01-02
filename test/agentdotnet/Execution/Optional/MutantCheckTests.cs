// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Runs <see cref="MutantCheck"/> with the real <c>dotnet</c> and Stryker.NET on a small library and its test project in a
/// temporary repository.
/// </summary>
/// <remarks>The tool and the packages come from the package cache or from nuget.org.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MutantCheckTests : IAsyncLifetime
{
	private const string CALC = "namespace Lib; public static class Calc { public static int Add(int a, int b) => a + b; }";

	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-mutants-").FullName;
	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);

		// The version of the package this test project runs on, which is the one the repository pins.
		string xunit = typeof(FactAttribute).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

		// The folder takes nothing from above it: its own build files, SDK choice, test runner and package source.
		_repository.WriteFile("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json");
		_repository.WriteFile("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props");
		_repository.WriteFile("<Project />", "Directory.Build.targets");
		_repository.WriteFile("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props");
		_repository.WriteFile("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config");
		_repository.WriteFile(
			"""{ "version": 1, "isRoot": true, "tools": { "dotnet-stryker": { "version": "5.3.0", "commands": [ "dotnet-stryker" ] } } }""",
			".config",
			"dotnet-tools.json");
		_repository.WriteFile("bin/\nobj/\n", ".gitignore");
		_repository.WriteFile("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Tests/Tests.csproj" /></Solution>""", "Sample.slnx");
		_repository.WriteFile("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj");
		_repository.WriteFile(CALC, "Lib", "Calc.cs");
		_repository.WriteFile(
			$"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><IsTestProject>true</IsTestProject><UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner></PropertyGroup><ItemGroup><PackageReference Include="xunit.v3.mtp-v2" Version="{xunit}" /><ProjectReference Include="../Lib/Lib.csproj" /></ItemGroup></Project>""",
			"Tests",
			"Tests.csproj");

		// The test runs the code and asserts nothing about it.
		_repository.WriteFile("public class CalcTests { [Xunit.Fact] public void Runs() => Lib.Calc.Add(1, 2); }", "Tests", "CalcTests.cs");
		await _repository.CommitAllAsync().ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		_repository.Dispose();

		// A build server can still hold a file on Windows; the folder is in the temporary folder.
		try
		{
			Directory.Delete(_state, true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
		}

		return ValueTask.CompletedTask;
	}

	[Fact]
	public async Task RunAsync_TestWithoutAnAssertion_ReportsASurvivor()
	{
		ProcessRunner processes = new(new ExecutionSettings());
		ProcessResult tool = await processes
			.RunDotnetAsync(["tool", "restore"], _repository.Root, Path.Join(_state, "tool.log"), cancellationToken: TestContext.Current.CancellationToken);
		ProcessResult packages = await processes
			.RunDotnetAsync(["restore", "Sample.slnx"], _repository.Root, Path.Join(_state, "restore.log"), cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal((0, 0), (tool.ExitCode, packages.ExitCode));
		_repository.WriteFile(CALC + " // changed", "Lib", "Calc.cs");

		MutantReport report = await RunAsync();

		MutantProjectResult project = Assert.Single(report.Projects);
		string log = project.LogPath is null ? string.Empty : await File.ReadAllTextAsync(project.LogPath, TestContext.Current.CancellationToken);
		Assert.True(report.Outcome == CheckOutcome.Findings, $"{report.Detail} {project.Detail}\n{log}");
		Assert.Contains(project.Survivors, static survivor => survivor.StartsWith("Lib/Calc.cs:1 ", StringComparison.Ordinal));
		Assert.Empty(Directory.GetFileSystemEntries(Path.Join(_state, "mutants", "output")));
	}

	[Fact]
	public async Task RunAsync_NoChange_MutatesNothing()
	{
		MutantReport report = await RunAsync();

		Assert.Equal(CheckOutcome.Clean, report.Outcome);
		Assert.Empty(report.Projects);
	}

	private Task<MutantReport> RunAsync()
		=> new MutantCheck().RunAsync(
			new MutantCheckRequest
			{
				Directory = _repository.Root,
				StateFolder = _state,
				Settings = new ExecutionSettings { MaxParallelism = 2 },
			},
			TestContext.Current.CancellationToken);
}
