// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Diagnostics;

/// <summary>
/// Builds a small project in a temporary folder with the arguments of <see cref="SarifCollector"/>.
/// </summary>
/// <remarks>
/// The folder holds its own <c>Directory.Build</c> files, package settings, <c>global.json</c> and <c>nuget.config</c>, so
/// that nothing above it applies and the restore needs no package source.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SarifCollectorBuildTests : IDisposable
{
	private const string WARNING_SOURCE = "namespace Sample;\n\npublic static class Greeter\n{\n#warning first\n}\n";
	private const string CLEAN_SOURCE = "namespace Sample;\n\npublic static class Greeter\n{\n}\n";
	private const string ERROR_SOURCE = "namespace Sample;\n\npublic static class Greeter\n{\n\tpublic static int Fail() => \"text\";\n}\n";

	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-").FullName;
	private readonly string _project;
	private readonly string _source;

	/// <summary>
	/// Initializes a new instance of the <see cref="SarifCollectorBuildTests"/> class with the sample project.
	/// </summary>
	public SarifCollectorBuildTests()
	{
		// A space and a quote, as a real folder may have them. The SDK itself is never up to date below a ';'.
		string folder = Path.Combine(_root, "it's a folder", "Sample");
		Directory.CreateDirectory(folder);
		_project = Path.Combine(folder, "Sample.csproj");
		_source = Path.Combine(folder, "Greeter.cs");

		Write("Directory.Build.props", "<Project />");
		Write("Directory.Build.targets", "<Project />");
		Write("Directory.Packages.props", "<Project />");
		Write("global.json", """{"sdk":{"version":"10.0.100","rollForward":"latestMinor"}}""");
		Write("nuget.config", "<configuration><packageSources><clear /></packageSources></configuration>");
		File.WriteAllText(_project, "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>");
		File.WriteAllText(_source, WARNING_SOURCE);
	}

	private string LogPath => Path.Combine(Path.GetDirectoryName(_project)!, "obj", "Debug", "net10.0", "agentdotnet.sarif");

	/// <inheritdoc/>
	public void Dispose() => Directory.Delete(_root, recursive: true);

	[Fact]
	public async Task Build_ChangesBetweenRuns_AreReportedFromCurrentLogs()
	{
		SarifCollector collector = new(Path.Combine(_root, "rec;o,r%ds"), "Debug");

		await BuildAsync(collector.Prepare([Inputs()]), expectSuccess: true);
		await AssertWarningAsync(collector);

		DateTime written = File.GetLastWriteTimeUtc(LogPath);
		await BuildAsync(collector.Prepare([Inputs()]), expectSuccess: true);
		Assert.Equal(written, File.GetLastWriteTimeUtc(LogPath));
		await AssertWarningAsync(collector);

		// A change that is no input of the compile: only deleting the log makes the project compile again.
		string buildWide = Path.Combine(_root, "notes.txt");
		await File.WriteAllTextAsync(buildWide, "changed", TestContext.Current.CancellationToken);
		Assert.Equal(CheckOutcome.Unknown, (await CollectAsync(collector, buildWide)).Outcome);
		await BuildAsync(collector.Prepare([Inputs(buildWide)]), expectSuccess: true);
		Assert.Equal(CheckOutcome.Findings, (await CollectAsync(collector, buildWide)).Outcome);

		await File.WriteAllTextAsync(_source, CLEAN_SOURCE, TestContext.Current.CancellationToken);
		await BuildAsync([], expectSuccess: true);
		Assert.Equal(CheckOutcome.Unknown, (await CollectAsync(collector, _source)).Outcome);
		await BuildAsync(collector.Prepare([Inputs(_source)]), expectSuccess: true);
		Assert.Equal(CheckOutcome.Clean, (await CollectAsync(collector, _source)).Outcome);

		await File.WriteAllTextAsync(_source, ERROR_SOURCE, TestContext.Current.CancellationToken);
		await BuildAsync(collector.Prepare([Inputs(_source)]), expectSuccess: false);
		ProjectDiagnostics failed = await CollectAsync(collector, _source);
		Assert.Equal("CS0029", Assert.Single(failed.Diagnostics, d => d.Severity != BuildSeverity.Info).Id);
	}

	private static async Task<ProjectDiagnostics> SingleAsync(Task<IReadOnlyList<ProjectDiagnostics>> results) => Assert.Single(await results.ConfigureAwait(false));

	private async Task AssertWarningAsync(SarifCollector collector)
	{
		ProjectDiagnostics result = await CollectAsync(collector).ConfigureAwait(false);

		// The log also holds the notes of the SDK analyzers, which are not findings.
		Assert.Equal("CS1030", Assert.Single(result.Diagnostics, d => d.Severity != BuildSeverity.Info).Id);
		Assert.Equal("net10.0", result.TargetFramework);
	}

	private Task<ProjectDiagnostics> CollectAsync(SarifCollector collector, params string[] changed) =>
		SingleAsync(collector.CollectAsync([Inputs(changed)], TestContext.Current.CancellationToken));

	private ProjectInputs Inputs(params string[] changed) => new() { Project = _project, ChangedFiles = changed };

	private void Write(string name, string content) => File.WriteAllText(Path.Combine(_root, name), content);

	private async Task BuildAsync(IReadOnlyList<string> arguments, bool expectSuccess)
	{
		ProcessStartInfo start = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			WorkingDirectory = _root,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
		};
		// No node or compiler server may outlive the build: it would keep the redirected output open.
		foreach (string argument in (string[])["build", _project, "-maxcpucount:2", "-nodeReuse:false", "-p:UseSharedCompilation=false", .. arguments])
		{
			start.ArgumentList.Add(argument);
		}

		start.Environment["MSBUILDDISABLENODEREUSE"] = "1";
		start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";

		using Process process = Process.Start(start)!;
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
		Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
		try
		{
			await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
			}
		}

		Assert.True(expectSuccess == (process.ExitCode == 0), await output.ConfigureAwait(false) + await error.ConfigureAwait(false));
	}
}
