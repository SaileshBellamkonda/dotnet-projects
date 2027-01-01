// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the <c>check</c> command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckCommandTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("agentdotnet-check-").FullName;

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
	public async Task RunAsync_CheckOfACleanRepository_WritesCleanAsJson()
	{
		await GitAsync("init", "--quiet");
		await File.WriteAllTextAsync(
			Path.Join(_root, "Lib.csproj"),
			"""<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""",
			TestContext.Current.CancellationToken);
		await File.WriteAllTextAsync(Path.Join(_root, "Sample.slnx"), """<Solution><Project Path="Lib.csproj" /></Solution>""", TestContext.Current.CancellationToken);
		await GitAsync("add", "--all");
		await GitAsync("-c", "user.name=Test", "-c", "user.email=test@example.invalid", "-c", "commit.gpgsign=false", "commit", "--quiet", "-m", "start");

		(int exitCode, string output) = await RunToolAsync("check", "--json", "--directory", _root);

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		using JsonDocument report = JsonDocument.Parse(output);
		Assert.Equal("Clean", report.RootElement.GetProperty("diagnostics").GetProperty("outcome").GetString());
	}

	[Fact]
	public async Task RunAsync_CheckOutsideARepository_IsNotRun()
	{
		(int exitCode, string output) = await RunToolAsync("check", "--directory", _root);

		Assert.Equal(ToolExitCodes.NOT_RUN, exitCode);
		Assert.StartsWith("not run", output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task RunAsync_CheckWithACountBelowOne_IsAUsageError()
	{
		(int exitCode, _) = await RunToolAsync("check", "--max-diagnostics", "0");

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
	}

	private static async Task<(int ExitCode, string Output)> RunToolAsync(params string[] args)
	{
		StringWriter output = new();
		await using ConfiguredAsyncDisposable outputScope = output.ConfigureAwait(false);
		StringWriter error = new();
		await using ConfiguredAsyncDisposable errorScope = error.ConfigureAwait(false);

		int exitCode = await ToolApplication.RunAsync(args, output, error, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (exitCode, output.ToString());
	}

	private async Task GitAsync(params string[] arguments)
	{
		using Process process = Process.Start(new ProcessStartInfo("git", arguments) { WorkingDirectory = _root })!;
		await process.WaitForExitAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);

		Assert.Equal(0, process.ExitCode);
	}
}
