// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>verify</c> command on a small solution with a failing CsCheck property.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VerifyCommandTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-verify-").FullName;
	private readonly string _state = Directory.CreateTempSubdirectory("agentdotnet-state-").FullName;

	public void Dispose()
	{
		Delete(_root);
		Delete(_state);
	}

	[Theory]
	[InlineData("--seed", "abc")]
	[InlineData("--trace", "a.coyote-trace")]
	public async Task RunAsync_ReplayWithoutProjectAndTest_IsAUsageError(string option, string value)
	{
		(int exitCode, _) = await RunToolAsync("verify", option, value, "--directory", _root);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	[Fact]
	public async Task RunAsync_FailingProperty_IsReportedAndItsReplayFailsTheSameWay()
	{
		await CreateSolutionAsync();
		await File.WriteAllTextAsync(Path.Join(_root, "Lib", "Code.cs"), "public static class LibType { } // changed\n", TestContext.Current.CancellationToken);

		(int exitCode, string output) = await RunToolAsync("verify", "--json", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2");

		Assert.True(exitCode == ToolExitCodes.FINDINGS, output);
		string replay = Replay(output);

		// The arguments of the printed command, without the program name; a quoted path is one argument.
		string[] arguments = [.. Regex.Matches(replay, "\"[^\"]*\"|[^ ]+", RegexOptions.None, TimeSpan.FromSeconds(1)).Skip(1).Select(static match => match.Value.Trim('"'))];
		(int replayCode, string replayed) = await RunToolAsync([.. arguments, "--json", "--directory", _root, "--state-folder", _state, "--max-parallelism", "2"]);

		Assert.True(replayCode == ToolExitCodes.FINDINGS, replayed);
		Assert.Contains("SampleTests.Even", Replay(replayed), StringComparison.Ordinal);
		Assert.Contains("\"failed\":1", replayed.Replace(" ", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
	}

	private static string Replay(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		return document.RootElement.GetProperty("projects")[0].GetProperty("properties")[0].GetProperty("replay").GetProperty("verify").GetString()!;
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

	// The folder takes nothing from above it. The property fails for every odd number, so a run always finds one.
	private async Task CreateSolutionAsync()
	{
		string tests = $"""
			<Project Sdk="Microsoft.NET.Sdk">
				<PropertyGroup>
					<TargetFramework>net10.0</TargetFramework>
					<OutputType>Exe</OutputType>
					<IsTestProject>true</IsTestProject>
					<UseMicrosoftTestingPlatformRunner>true</UseMicrosoftTestingPlatformRunner>
				</PropertyGroup>
				<ItemGroup>
					<PackageReference Include="xunit.v3.mtp-v2" Version="{Version(typeof(FactAttribute))}" />
					<PackageReference Include="CsCheck" Version="{Version(typeof(CsCheck.Gen))}" />
					<ProjectReference Include="../Lib/Lib.csproj" />
				</ItemGroup>
			</Project>
			""";
		const string PROPERTY = """
			using CsCheck;

			public class SampleTests
			{
				[Xunit.Fact]
				public void Even() => Gen.Int.Sample(number => number % 2 == 0);
			}

			""";
		await WriteAsync("""{ "sdk": { "version": "10.0.100", "rollForward": "latestFeature" }, "test": { "runner": "Microsoft.Testing.Platform" } }""", "global.json").ConfigureAwait(false);
		await WriteAsync("bin/\nobj/\n", ".gitignore").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><UseSharedCompilation>false</UseSharedCompilation></PropertyGroup></Project>", "Directory.Build.props").ConfigureAwait(false);
		await WriteAsync("<Project />", "Directory.Build.targets").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props").ConfigureAwait(false);
		await WriteAsync("""<configuration><packageSources><clear /><add key="nuget.org" value="https://api.nuget.org/v3/index.json" /></packageSources></configuration>""", "nuget.config").ConfigureAwait(false);
		await WriteAsync("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Lib.Tests/Lib.Tests.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj").ConfigureAwait(false);
		await WriteAsync("public static class LibType { }\n", "Lib", "Code.cs").ConfigureAwait(false);
		await WriteAsync(tests, "Lib.Tests", "Lib.Tests.csproj").ConfigureAwait(false);
		await WriteAsync(PROPERTY, "Lib.Tests", "Tests.cs").ConfigureAwait(false);
		await GitAsync("init", "--quiet").ConfigureAwait(false);
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);
	}

	// The version of the package this test project runs on, which is the one the repository pins.
	private static string Version(Type type)
		=> type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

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
