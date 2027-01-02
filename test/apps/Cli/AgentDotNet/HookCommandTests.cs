// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text.Json;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>hook stop</c> and <c>init</c> commands.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HookCommandTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-hook-").FullName;

	public void Dispose()
	{
		// Git marks its object files read-only, which stops the delete on Windows.
		foreach (string file in Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(_root, true);
	}

	[Fact]
	public async Task RunAsync_CompileError_BlocksOnceAndTheGuardLetsClaudeStop()
	{
		await CreateProjectAsync();
		await WriteAsync("Code.cs", "public static class LibType { public static int Broken() => missing; }\n");

		(int exitCode, string output) = await RunToolAsync(Input(false), "hook", "stop", "Sample.slnx", $"--state-folder={Path.Join(_root, "obj", "state")}");

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		using (JsonDocument block = JsonDocument.Parse(output))
		{
			Assert.Equal("block", block.RootElement.GetProperty("decision").GetString());
			Assert.Contains("CS0103", block.RootElement.GetProperty("reason").GetString(), StringComparison.Ordinal);
		}

		(exitCode, output) = await RunToolAsync(Input(true), "hook", "stop");

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		Assert.Empty(output);
	}

	[Fact]
	public async Task RunAsync_NothingChanged_IsSilent()
	{
		await CreateProjectAsync();

		(int exitCode, string output) = await RunToolAsync(Input(false), "hook", "stop");

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		Assert.Empty(output);
	}

	[Fact]
	public async Task RunAsync_WorkTreeInUse_ReportsThatNothingWasChecked()
	{
		await CreateProjectAsync();
		await WriteAsync("Code.cs", "public static class LibType { public static int Broken() => missing; }\n");
		string folder = Directory.CreateDirectory(Path.Join(_root, "obj", "agentdotnet")).FullName;
		string path = Path.Join(folder, "build.lock");

		// Named as held by the starting command, so that the hook does not wait.
		using FileStream held = new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
		string? before = Environment.GetEnvironmentVariable("AGENTDOTNET_HELD_LOCKS");
		Environment.SetEnvironmentVariable("AGENTDOTNET_HELD_LOCKS", path);
		try
		{
			(int exitCode, string output) = await RunToolAsync(Input(false), "hook", "stop", "Sample.slnx", $"--state-folder={Path.Join(_root, "obj", "state")}");

			Assert.Equal(ToolExitCodes.CLEAN, exitCode);
			using JsonDocument notice = JsonDocument.Parse(output);
			Assert.Contains("not run", notice.RootElement.GetProperty("systemMessage").GetString(), StringComparison.Ordinal);
		}
		finally
		{
			Environment.SetEnvironmentVariable("AGENTDOTNET_HELD_LOCKS", before);
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RunAsync_CheckThatCannotRunOrBadInput_ReportsAndDoesNotBlock(bool badInput)
	{
		(int exitCode, string output) = await RunToolAsync(badInput ? "nonsense" : Input(false), "hook", "stop");

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		using JsonDocument notice = JsonDocument.Parse(output);
		Assert.Contains("not run", notice.RootElement.GetProperty("systemMessage").GetString(), StringComparison.Ordinal);
		Assert.False(notice.RootElement.TryGetProperty("decision", out _));
	}

	[Fact]
	public async Task RunAsync_HookWithAWrongCommandLine_DoesNotEndWithTheBlockingCode()
	{
		(int exitCode, _) = await RunToolAsync(Input(false), "hook", "stop", "--no-such-option");

		Assert.Equal(ToolExitCodes.NOT_RUN, exitCode);
	}

	[Fact]
	public async Task RunAsync_InitWithoutAProject_ListsAndIsNotRun()
	{
		await CreateProjectAsync();

		(int exitCode, string output) = await RunToolAsync(string.Empty, "init", "--directory", _root);

		Assert.Equal(ToolExitCodes.NOT_RUN, exitCode);
		Assert.Contains("project: Lib.csproj", output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_InitWithAProject_PrintsEachChangedFile()
	{
		await CreateProjectAsync();

		(int exitCode, string output) = await RunToolAsync(string.Empty, "init", "--project", "Lib.csproj", "--claude-hooks", "--claude-skill", "--directory", _root);

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		Assert.Contains("changed: Lib.csproj", output, StringComparison.Ordinal);
		Assert.Contains("changed: .claude/settings.json", output, StringComparison.Ordinal);
		Assert.Contains("changed: .claude/skills/agentdotnet/SKILL.md", output, StringComparison.Ordinal);
	}

	private async Task CreateProjectAsync()
	{
		await GitAsync("init", "--quiet").ConfigureAwait(false);
		await WriteAsync(".gitignore", "bin/\nobj/\n").ConfigureAwait(false);
		await WriteAsync("Directory.Build.props", "<Project />").ConfigureAwait(false);
		await WriteAsync("Directory.Build.targets", "<Project />").ConfigureAwait(false);
		await WriteAsync("Lib.csproj", """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""").ConfigureAwait(false);
		await WriteAsync("Sample.slnx", """<Solution><Project Path="Lib.csproj" /></Solution>""").ConfigureAwait(false);
		await WriteAsync("Code.cs", "public static class LibType { }\n").ConfigureAwait(false);
		await GitAsync("add", "--all").ConfigureAwait(false);
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start").ConfigureAwait(false);
	}

	private string Input(bool active) => JsonSerializer.Serialize(new Dictionary<string, object> { ["cwd"] = _root, ["stop_hook_active"] = active });

	private Task WriteAsync(string name, string content) => File.WriteAllTextAsync(Path.Join(_root, name), content, TestContext.Current.CancellationToken);

	private static async Task<(int ExitCode, string Output)> RunToolAsync(string input, params string[] args)
	{
		using StringReader reader = new(input);
		using StringWriter output = new();
		using StringWriter error = new();
		int exitCode = await ToolApplication.RunAsync(args, reader, output, error, TestContext.Current.CancellationToken).ConfigureAwait(false);
		return (exitCode, output.ToString().Trim());
	}

	private async Task GitAsync(params string[] arguments)
	{
		ProcessStartInfo start = new("git", arguments) { WorkingDirectory = _root };
		using Process process = Process.Start(start)!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(0, process.ExitCode);
	}
}
