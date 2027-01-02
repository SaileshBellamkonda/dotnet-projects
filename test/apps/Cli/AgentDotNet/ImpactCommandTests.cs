// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>impact</c> command on a small solution with a library and a test project.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ImpactCommandTests : IDisposable
{
	private const string CODE = """
		public static class LibType
		{
			public static void Run() { }

			public static void Twice(int value) { }

			public static void Twice(string value) { }
		}

		""";

	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-impact-").FullName;

	public void Dispose()
	{
		// Git marks its object files read-only, and a build server can still hold a file on Windows.
		try
		{
			foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
			{
				File.SetAttributes(file, FileAttributes.Normal);
			}

			Directory.Delete(_root, true);
		}
		catch (IOException)
		{
		}
		catch (UnauthorizedAccessException)
		{
		}
	}

	[Theory]
	[InlineData("--max-results", "0")]
	[InlineData("--id", "no-separator")]
	public async Task RunAsync_BadOption_IsAUsageError(string option, string value)
	{
		(int exitCode, _) = await RunToolAsync("impact", "LibType", option, value, "--directory", _root);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	[Fact]
	public async Task RunAsync_UsedMethod_ListsTheMemberAndTheTestProject()
	{
		await CreateSolutionAsync(restore: true);

		(int exitCode, string output) = await RunToolAsync("impact", "LibType.Run", "--directory", _root);

		Assert.True(exitCode == ToolExitCodes.CLEAN, output);
		Assert.Contains("SampleTests.Uses()", output, StringComparison.Ordinal);
		Assert.Contains("Lib.Tests.csproj: uses the symbol", output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_Overloads_ListsTheIdsAndOneIdPicks()
	{
		await CreateSolutionAsync(restore: true);

		(int exitCode, string output) = await RunToolAsync("impact", "Twice", "--json", "--directory", _root);

		Assert.True(exitCode == ToolExitCodes.USAGE_ERROR, output);
		using JsonDocument document = JsonDocument.Parse(output);
		JsonElement candidates = document.RootElement.GetProperty("candidates");
		Assert.Equal(2, candidates.GetArrayLength());

		string id = candidates[0].GetProperty("id").GetString()!;
		(int pickedCode, string picked) = await RunToolAsync("impact", "Twice", "--id", id, "--directory", _root);

		Assert.True(pickedCode == ToolExitCodes.CLEAN, picked);
		Assert.Contains("impact of " + id, picked, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_UnknownName_IsAUsageError()
	{
		await CreateSolutionAsync(restore: true);

		(int exitCode, string output) = await RunToolAsync("impact", "Nothing", "--directory", _root);

		Assert.True(exitCode == ToolExitCodes.USAGE_ERROR, output);
		Assert.Contains("not found", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Lib", "LibType.Run")]
	[InlineData("Lib.Tests", "LibType.Run")]
	[InlineData("Lib", "Nothing")]
	public async Task RunAsync_CompileError_IsUnknownAndNamesTheProject(string project, string symbol)
	{
		await CreateSolutionAsync(restore: true);
		await WriteAsync("public class Broken { public void Run() => Missing.Call(); }\n", project, "Broken.cs").ConfigureAwait(true);

		(int exitCode, string output) = await RunToolAsync("impact", symbol, "--directory", _root);

		Assert.True(exitCode == ToolExitCodes.UNKNOWN, output);
		Assert.Contains(project + ".csproj: The project has compile errors", output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_UnrestoredPackage_IsUnknown()
	{
		await CreateSolutionAsync(restore: false);

		// A package that no restore has resolved: the project loads without it and nothing says so.
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup><ItemGroup><PackageReference Include="CsCheck" Version="4.0.0" /><ProjectReference Include="../Lib/Lib.csproj" /></ItemGroup></Project>""", "Lib.Tests", "Lib.Tests.csproj").ConfigureAwait(true);

		(int exitCode, string output) = await RunToolAsync("impact", "LibType.Run", "--directory", _root);

		Assert.True(exitCode == ToolExitCodes.UNKNOWN, output);
		Assert.Contains("partial", output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("rename", "Execute", "Execute()")]
	[InlineData("change-signature", "int times = 2", "Run(2)")]
	public async Task RunAsync_Refactoring_WritesOnlyWithApply(string command, string argument, string expected)
	{
		await CreateSolutionAsync(restore: true);
		string file = Path.Join(_root, "Lib.Tests", "Tests.cs");

		(int previewCode, string preview) = await RunToolAsync(command, "LibType.Run", argument, "--directory", _root);

		// A public symbol can be used outside the solution, so the answer is not complete.
		Assert.True(previewCode == ToolExitCodes.UNKNOWN, preview);
		Assert.Contains("nothing was written", preview, StringComparison.Ordinal);
		Assert.Contains("LibType.Run()", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);

		(int applyCode, string applied) = await RunToolAsync(command, "LibType.Run", argument, "--apply", "--directory", _root);

		Assert.True(applyCode == ToolExitCodes.UNKNOWN, applied);
		Assert.Contains("applied", applied, StringComparison.Ordinal);
		Assert.Contains(expected, await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken), StringComparison.Ordinal);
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

	// The folder takes nothing from above it, and the projects need no package.
	private async Task CreateSolutionAsync(bool restore)
	{
		await WriteAsync("bin/\nobj/\n", ".gitignore").ConfigureAwait(false);
		await WriteAsync("<Project />", "Directory.Build.props").ConfigureAwait(false);
		await WriteAsync("<Project />", "Directory.Build.targets").ConfigureAwait(false);
		await WriteAsync("<Project><PropertyGroup><ManagePackageVersionsCentrally>false</ManagePackageVersionsCentrally></PropertyGroup></Project>", "Directory.Packages.props").ConfigureAwait(false);
		await WriteAsync("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Lib.Tests/Lib.Tests.csproj" /></Solution>""", "Sample.slnx").ConfigureAwait(false);
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""", "Lib", "Lib.csproj").ConfigureAwait(false);
		await WriteAsync(CODE, "Lib", "Code.cs").ConfigureAwait(false);
		await WriteAsync("""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><IsTestProject>true</IsTestProject></PropertyGroup><ItemGroup><ProjectReference Include="../Lib/Lib.csproj" /></ItemGroup></Project>""", "Lib.Tests", "Lib.Tests.csproj").ConfigureAwait(false);
		await WriteAsync("public class SampleTests { public void Uses() => LibType.Run(); }\n", "Lib.Tests", "Tests.cs").ConfigureAwait(false);
		await RunAsync("git", "init", "--quiet").ConfigureAwait(false);
		if (restore)
		{
			// A project, not the solution: it also restores the library it references.
			await RunAsync("dotnet", "restore", "Lib.Tests/Lib.Tests.csproj").ConfigureAwait(false);
		}
	}

	private async Task WriteAsync(string content, params string[] segments)
	{
		string path = Path.Join([_root, .. segments]);
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	private async Task RunAsync(string program, params string[] arguments)
	{
		ProcessStartInfo start = new(program, arguments) { WorkingDirectory = _root };

		// An earlier run of the tool in this process registered MSBuild, which sets these.
		start.Environment.Remove("MSBUILD_EXE_PATH");
		start.Environment.Remove("MSBuildExtensionsPath");
		start.Environment.Remove("MSBuildSDKsPath");
		using Process process = Process.Start(start)!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}
}
