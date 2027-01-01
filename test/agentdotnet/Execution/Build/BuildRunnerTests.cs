// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Execution.Build;

/// <summary>
/// Tests for <see cref="BuildRunner"/>, with a script in place of the build.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BuildRunnerTests : IDisposable
{
	private readonly FakeProgram _fake = new();

	public void Dispose() => _fake.Dispose();

	[Theory]
	[InlineData(0, BuildRunStatus.Succeeded)]
	[InlineData(1, BuildRunStatus.Failed)]
	[InlineData(75, BuildRunStatus.CouldNotRun)]
	public async Task BuildAsync_ExitCode_GivesTheStatus(int exitCode, BuildRunStatus expected)
	{
		BuildRunResult result = await BuildAsync(Runner(exitCode), "One");

		Assert.Equal(expected, result.Status);
		Assert.Equal(exitCode, result.ExitCode);
		Assert.True(File.Exists(result.LogPath));
	}

	[Fact]
	public async Task BuildAsync_ConfiguredExitCode_ReplacesTheDefault()
	{
		BuildRunner runner = Runner(9, couldNotRunExitCodes: [9]);

		BuildRunResult result = await BuildAsync(runner, "One");

		Assert.Equal(BuildRunStatus.CouldNotRun, result.Status);
	}

	[Fact]
	public async Task BuildAsync_OneProject_PassesTheCapAndTheDiagnosticsTargets()
	{
		BuildRunResult result = await BuildAsync(Runner(0), "One");

		string line = Assert.Single(await File.ReadAllLinesAsync(result.LogPath, TestContext.Current.CancellationToken));
		Assert.Contains("dotnet build", line, StringComparison.Ordinal);
		Assert.Contains("One.csproj", line, StringComparison.Ordinal);
		Assert.Contains("-maxcpucount:2", line, StringComparison.Ordinal);
		Assert.Contains("-nodeReuse:false", line, StringComparison.Ordinal);
		Assert.Contains("CustomAfterDirectoryBuildTargets=", line, StringComparison.Ordinal);
		Assert.Contains("AgentDotNetManifestDir=", line, StringComparison.Ordinal);
	}

	[Fact]
	public async Task BuildAsync_SeveralProjects_BuildsThemInOneGeneratedSolution()
	{
		BuildRunResult result = await BuildAsync(Runner(0), "One", "Two");

		string line = Assert.Single(await File.ReadAllLinesAsync(result.LogPath, TestContext.Current.CancellationToken));
		Assert.Contains("affected.slnx", line, StringComparison.Ordinal);
		Assert.Contains("ShouldUnsetParentConfigurationAndPlatform=false", line, StringComparison.Ordinal);
		string solution = await File.ReadAllTextAsync(Path.Join(_fake.File("out"), "affected.slnx"), TestContext.Current.CancellationToken);
		Assert.Contains("../One.csproj", solution, StringComparison.Ordinal);
		Assert.Contains("../Two.csproj", solution, StringComparison.Ordinal);
	}

	[Fact]
	public async Task BuildAsync_SolutionFolderWithASeparator_IsEscaped()
	{
		string folder = _fake.File("x;RunAnalyzers=false");
		Directory.CreateDirectory(folder);
		BuildRequest request = new()
		{
			Projects = [new ProjectInputs { Project = _fake.File("One.csproj") }],
			Collector = new SarifCollector(_fake.File("records"), "Debug"),
			OutputFolder = _fake.File("out"),
			SolutionDirectory = folder,
		};

		BuildRunResult result = await Runner(0).BuildAsync(request, TestContext.Current.CancellationToken);

		string line = Assert.Single(await File.ReadAllLinesAsync(result.LogPath, TestContext.Current.CancellationToken));
		Assert.Contains("x%3BRunAnalyzers=false", line, StringComparison.Ordinal);
		Assert.DoesNotContain("x;RunAnalyzers", line, StringComparison.Ordinal);
	}

	private BuildRunner Runner(int exitCode, IReadOnlyCollection<int>? couldNotRunExitCodes = null)
	{
		ExecutionSettings settings = new()
		{
			CommandPrefix = _fake.Write($"echo \"$*\"\nexit {exitCode}", $"echo %*\nexit /b {exitCode}"),
			MaxParallelism = 2,
		};
		return new BuildRunner(settings, couldNotRunExitCodes);
	}

	private Task<BuildRunResult> BuildAsync(BuildRunner runner, params string[] names)
	{
		ProjectInputs[] projects = [.. names.Select(name => new ProjectInputs { Project = _fake.File(name + ".csproj") })];
		BuildRequest request = new()
		{
			Projects = projects,
			Collector = new SarifCollector(_fake.File("records"), "Debug"),
			OutputFolder = _fake.File("out"),
		};
		return runner.BuildAsync(request, TestContext.Current.CancellationToken);
	}
}
