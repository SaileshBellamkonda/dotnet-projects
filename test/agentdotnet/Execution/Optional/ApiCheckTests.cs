// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Processes;

namespace GoldBull.AgentDotNet.Execution.Optional;

/// <summary>
/// Runs <see cref="ApiCheck"/> with the real <c>dotnet</c> and <c>apicompat</c> on a small library in a temporary
/// repository.
/// </summary>
/// <remarks>The tool is restored from the package cache or from nuget.org.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ApiCheckTests : IAsyncLifetime
{
	private const string LIBRARY = "namespace Lib; public class Type { public void Kept() { } public void Removed() { } }";

	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-api-").FullName;
	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);

		// The folder takes nothing from above it: its own build files, SDK choice and package source.
		_repository.WriteFile("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" } }""", "global.json");
		_repository.WriteFile("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props");
		_repository.WriteFile("<Project />", "Directory.Build.targets");
		_repository.WriteFile("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props");
		_repository.WriteFile("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config");
		_repository.WriteFile(
			"""{ "version": 1, "isRoot": true, "tools": { "microsoft.dotnet.apicompat.tool": { "version": "10.0.405", "commands": [ "apicompat" ] } } }""",
			".config",
			"dotnet-tools.json");
		_repository.WriteFile("bin/\nobj/\n", ".gitignore");
		_repository.WriteFile("""<Solution><Project Path="Lib/Lib.csproj" /></Solution>""", "Sample.slnx");
		_repository.WriteFile("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj");
		_repository.WriteFile(LIBRARY, "Lib", "Type.cs");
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
	public async Task RunAsync_RemovedAndAddedPublicMember_ReportsTheRemovedOne()
	{
		ProcessResult restore = await new ProcessRunner(new ExecutionSettings())
			.RunDotnetAsync(["tool", "restore"], _repository.Root, Path.Join(_state, "restore.log"), cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(0, restore.ExitCode);
		_repository.WriteFile("namespace Lib; public class Type { public void Kept() { } public void Added() { } }", "Lib", "Type.cs");

		ApiCheckReport report = await RunAsync();

		ApiProjectResult project = Assert.Single(report.Projects);
		string log = project.LogPath is null ? string.Empty : await File.ReadAllTextAsync(project.LogPath, TestContext.Current.CancellationToken);
		Assert.True(report.Outcome == CheckOutcome.Findings, $"{report.Detail} {project.Detail}\n{log}");
		string change = Assert.Single(project.Breaks);
		Assert.Contains("Removed", change, StringComparison.Ordinal);
		Assert.StartsWith("CP0002: ", change, StringComparison.Ordinal);
		Assert.DoesNotContain(Directory.EnumerateFileSystemEntries(Path.Join(_state, "api")), static entry => Path.GetFileName(entry) != "logs");
	}

	[Theory]
	[InlineData("<OutputType>Exe</OutputType>")]
	[InlineData("<IsTestProject>true</IsTestProject>")]
	public async Task RunAsync_LibraryThatIsNoneAnyMore_IsABreak(string property)
	{
		_repository.WriteFile($"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework>{property}</PropertyGroup></Project>""", "Lib", "Lib.csproj");

		ApiCheckReport report = await RunAsync();

		Assert.Equal(CheckOutcome.Findings, report.Outcome);
		Assert.Contains("no library any more", Assert.Single(report.Projects).Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_NoChange_ComparesNothing()
	{
		ApiCheckReport report = await RunAsync();

		Assert.Equal(CheckOutcome.Clean, report.Outcome);
		Assert.Empty(report.Projects);
	}

	[Fact]
	public async Task RunAsync_UnknownBaseline_IsNotRun()
	{
		ApiCheckReport report = await new ApiCheck().RunAsync(
			new ApiCheckRequest { Directory = _repository.Root, BaselineRef = "no-such-ref", StateFolder = _state },
			TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, report.Outcome);
	}

	private Task<ApiCheckReport> RunAsync()
		=> new ApiCheck().RunAsync(
			new ApiCheckRequest
			{
				Directory = _repository.Root,
				BaselineRef = "HEAD",
				StateFolder = _state,
				Settings = new ExecutionSettings { MaxParallelism = 2 },
			},
			TestContext.Current.CancellationToken);
}
