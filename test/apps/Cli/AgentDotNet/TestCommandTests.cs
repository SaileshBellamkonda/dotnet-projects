// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>test</c> command on a small solution with real xUnit v3 projects.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestCommandTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-test-").FullName;
	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-state-").FullName;

	public void Dispose()
	{
		Delete(_root);
		Delete(_state);
	}

	[Fact]
	public async Task RunAsync_TestWithoutAffected_IsAUsageError()
	{
		(int exitCode, _) = await RunToolAsync("test", "--directory", _root);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	[Fact]
	public async Task RunAsync_TraitWithoutAValue_IsAUsageError()
	{
		(int exitCode, _) = await RunToolAsync("test", "--affected", "--exclude-trait", "Docker", "--directory", _root);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	[Theory]
	[InlineData("--affected", "--project", "A")]
	[InlineData("--affected", "--class", "N.C")]
	[InlineData("--affected", "--parallel-projects", "0")]
	[InlineData("--build-map", "--stop-at-first-failure", "--json")]
	public async Task RunAsync_OptionsThatDoNotFit_AreAUsageError(string first, string second, string third)
	{
		(int exitCode, _) = await RunToolAsync("test", first, second, third, "--directory", _root);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	[Fact]
	public async Task RunAsync_NamedProjectAndDeferredOne_RunOrNameThem()
	{
		await CreateSolutionAsync();

		(int exitCode, string output) = await RunToolAsync("test", "--project", "Other.Tests", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2");
		(int deferredCode, string deferred) = await RunToolAsync("test", "--project", "Other.Tests", "--defer-project", "Other.Tests", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2");

		Assert.True(exitCode == ToolExitCodes.CLEAN, output);
		Assert.Contains("clean Other.Tests/Other.Tests.csproj: passed 1", output, StringComparison.Ordinal);
		Assert.Contains("finished Other.Tests: clean", output, StringComparison.Ordinal);
		Assert.True(deferredCode == ToolExitCodes.NOT_RUN, deferred);
		Assert.Contains("Deferred, so not run: Other.Tests.", deferred, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_AffectedTests_RunsOnlyTheReachingProjectAndSaysWhy()
	{
		await CreateSolutionAsync();
		await File.WriteAllTextAsync(Path.Join(_root, "Lib", "Code.cs"), "public static class LibType { } // changed\n", TestContext.Current.CancellationToken);

		(int listCode, string list) = await RunToolAsync("test", "--affected", "--list", "--directory", _root, "--state-folder", _state);
		(int exitCode, string output) = await RunToolAsync("test", "--affected", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2");

		Assert.True(listCode == ToolExitCodes.CLEAN, list);
		Assert.StartsWith("selected ", list, StringComparison.Ordinal);
		Assert.Contains("no test was run", list, StringComparison.Ordinal);
		Assert.Contains("Lib.Tests/Lib.Tests.csproj", list, StringComparison.Ordinal);
		Assert.True(exitCode == ToolExitCodes.CLEAN, output);
		Assert.Contains("clean Lib.Tests/Lib.Tests.csproj: passed 1, failed 0, skipped 0", output, StringComparison.Ordinal);
		Assert.Contains("Lib/Code.cs changed in Lib/Lib.csproj: Lib/Lib.csproj -> Lib.Tests/Lib.Tests.csproj", output, StringComparison.Ordinal);
		Assert.DoesNotContain("Other.Tests", output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_BuildThatFails_IsAFindingWithTheError()
	{
		await CreateSolutionAsync();
		await File.WriteAllTextAsync(Path.Join(_root, "Lib", "Code.cs"), "public static class LibType { public static int B() => missing; }\n", TestContext.Current.CancellationToken);

		(int exitCode, string output) = await RunToolAsync("test", "--affected", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2");

		Assert.True(exitCode == ToolExitCodes.FINDINGS, output);
		Assert.Contains("CS0103", output, StringComparison.Ordinal);
		Assert.Contains("no test was run", output, StringComparison.Ordinal);
	}

	private static void Delete(string folder)
	{
		// Git marks its object files read-only, and a build server can still hold a file on Windows.
		try
		{
			foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
			{
				File.SetAttributes(file, FileAttributes.Normal);
			}

			Directory.Delete(folder, true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	private static async Task<(int ExitCode, string Output)> RunToolAsync(params string[] args)
	{
		StringWriter output = new();
		await using ConfiguredAsyncDisposable outputScope = output.ConfigureAwait(false);
		StringWriter error = new();
		await using ConfiguredAsyncDisposable errorScope = error.ConfigureAwait(false);

		int exitCode = await ToolApplication.RunAsync(args, output, error, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (exitCode, output.ToString() + error);
	}

	// Lib.Tests references Lib; Other.Tests references nothing. The folder takes nothing from above it.
	private async Task CreateSolutionAsync()
	{
		// The version of the package this test project runs on, which is the one the repository pins.
		string version = typeof(FactAttribute).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
		string tests = $"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>net10.0</TargetFramework>
					<OutputType>Exe</OutputType>
					<IsTestProject>true</IsTestProject>
					<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="xunit.v3.mtp-v2" Version="{version}" />
				</ItemGroup>
			""";
		const string PASSING = "public class SampleTests { [Xunit.Fact] public void Passes() { } }\n";
		await WriteAsync("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json").ConfigureAwait(false);
		await WriteAsync("bin/\nobj/\n", ".gitignore").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props").ConfigureAwait(false);
		await WriteAsync("<Project />", "Directory.Build.targets").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props").ConfigureAwait(false);
		await WriteAsync("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config").ConfigureAwait(false);
		await WriteAsync("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Lib.Tests/Lib.Tests.csproj" /><Project Path="Other.Tests/Other.Tests.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj").ConfigureAwait(false);
		await WriteAsync("public static class LibType { }\n", "Lib", "Code.cs").ConfigureAwait(false);
		await WriteAsync(tests + """<ItemGroup><ProjectReference Include="../Lib/Lib.csproj" /></ItemGroup></Project>""", "Lib.Tests", "Lib.Tests.csproj").ConfigureAwait(false);
		await WriteAsync(PASSING, "Lib.Tests", "Tests.cs").ConfigureAwait(false);
		await WriteAsync(tests + "</Project>", "Other.Tests", "Other.Tests.csproj").ConfigureAwait(false);
		await WriteAsync(PASSING, "Other.Tests", "Tests.cs").ConfigureAwait(false);
		await GitAsync("init", "--quiet").ConfigureAwait(false);
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);
	}

	private async Task WriteAsync(string content, params string[] segments)
	{
		string path = Path.Join([_root, .. segments]);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task GitAsync(params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = _root })!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}
}
