// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

using GoldBull.AgentDotNet.Selection;

namespace GoldBull.AgentDotNet.Execution.Testing;

/// <summary>
/// Runs <see cref="TestRunner"/> with the real <c>dotnet test</c> on small xUnit v3 projects in a temporary folder.
/// </summary>
/// <remarks>The projects need the xUnit package of this test project, from the package cache or from nuget.org.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestRunnerEndToEndTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-e2e-").FullName;

	public void Dispose()
	{
		// A build server can still hold a file on Windows; the folder is in the temporary folder.
		try
		{
			Directory.Delete(_root, true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	[Fact]
	public async Task RunAsync_RealTestProjects_GivesTheCountsOfTheReportsAndTheExitCodes()
	{
		WriteFolderFiles();
		SelectionResult selection = new()
		{
			Projects =
			[
				Project("Mixed", """
					[Xunit.Fact] public void Passes() { }
					[Xunit.Fact] public void Fails() => Xunit.Assert.Fail("invented failure");
					[Xunit.Fact(Skip = "invented reason")] public void IsSkipped() { }
					"""),
				Project("Passing", "[Xunit.Fact] public void Passes() { }"),
				Project("Skipped", """[Xunit.Fact(Skip = "invented reason")] public void IsSkipped() { }"""),
			],
		};
		TestRunner runner = new(new ExecutionSettings { MaxParallelism = 2 });

		TestRunResult result = await runner.RunAsync(selection, Path.Join(_root, "results"), TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);

		string logs = await ReadLogsAsync(result);
		Assert.True(result.Outcome == CheckOutcome.Findings, logs);
		TestProjectResult mixed = result.Projects[0];
		Assert.True(mixed.ExitCode == 2, logs);
		Assert.True((mixed.Passed, mixed.Failed, mixed.Skipped) == (1, 1, 1), logs);
		TestFailure failure = Assert.Single(mixed.Failures);
		Assert.EndsWith("Fails", failure.Name, StringComparison.Ordinal);
		Assert.Contains("invented failure", failure.Message, StringComparison.Ordinal);
		Assert.NotNull(failure.StackTrace);

		TestProjectResult passing = result.Projects[1];
		Assert.True(passing is { ExitCode: 0, Outcome: CheckOutcome.Clean, Passed: 1, Failed: 0, Skipped: 0 }, logs);

		// A run of skipped tests only may end as a success or as zero tests; neither is clean.
		TestProjectResult skipped = result.Projects[2];
		Assert.True(skipped is { ExitCode: 0 or 8, Outcome: CheckOutcome.NotRun }, logs);
	}

	[Fact]
	public async Task RunAsync_ExcludedTraitsOfARealProject_LeavesTheirTestsOut()
	{
		WriteFolderFiles();
		SelectionResult selection = new()
		{
			Projects =
			[
				Project("Filtered", """
					[Xunit.Fact] public void Passes() { }
					[Xunit.Fact, Xunit.Trait("Category", "Docker")] public void NeedsDocker() => Xunit.Assert.Fail("excluded");
					[Xunit.Fact, Xunit.Trait("Category", "ContainerLab")] public void NeedsALab() => Xunit.Assert.Fail("excluded");
					"""),
			],
		};
		TestRunner runner = new(new ExecutionSettings { MaxParallelism = 2, ExcludedTraits = ["Category=Docker", "Category=ContainerLab"] });

		TestRunResult result = await runner.RunAsync(selection, Path.Join(_root, "results"), TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);

		string logs = await ReadLogsAsync(result);
		TestProjectResult project = Assert.Single(result.Projects);
		Assert.True(project is { ExitCode: 0, Outcome: CheckOutcome.NotRun, Passed: 1, Failed: 0 }, logs);
	}

	private static async Task<string> ReadLogsAsync(TestRunResult result)
	{
		List<string> logs = [];
		foreach (TestProjectResult project in result.Projects)
		{
			string log = project.LogPath is null ? string.Empty : await File.ReadAllTextAsync(project.LogPath, TestContext.Current.CancellationToken).ConfigureAwait(false);
			logs.Add($"{Path.GetFileName(project.Project)}: {project.Outcome}, exit {project.ExitCode}, {project.Detail}\n{log}");
		}

		return string.Join('\n', logs);
	}

	// The folder takes nothing from above it: its own build files, SDK choice, test runner and package source.
	private void WriteFolderFiles()
	{
		Write("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json");
		Write("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props");
		Write("<Project />", "Directory.Build.targets");
		Write("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props");
		Write("-maxcpucount:2\n-nodeReuse:false\n", "Directory.Build.rsp");
		Write("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config");
	}

	private SelectedProject Project(string name, string tests)
	{
		// The version of the package this test project runs on, which is the one the repository pins.
		string version = typeof(FactAttribute).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
		Write(
			$"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>net10.0</TargetFramework>
					<OutputType>Exe</OutputType>
					<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="xunit.v3.mtp-v2" Version="{version}" />
				</ItemGroup>
			</Project>
			""",
			name,
			name + ".csproj");
		Write($"public class {name}Tests\n{{\n{tests}\n}}\n", name, "Tests.cs");
		return new SelectedProject
		{
			ProjectPath = Path.Join(_root, name, name + ".csproj"),
			Reason = SelectionReason.ProjectChanged,
			Detail = "changed",
		};
	}

	private void Write(string content, params string[] segments)
	{
		string path = Path.Join([_root, .. segments]);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
	}
}
