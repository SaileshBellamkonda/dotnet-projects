// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// Tests for the exit codes of <see cref="ToolApplication"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ToolApplicationTests
{
	[Theory]
	[InlineData("--help")]
	[InlineData("-h")]
	[InlineData("--version")]
	public async Task RunAsync_HelpOrVersion_Succeeds(string option)
	{
		(int exitCode, _, string error) = await RunToolAsync(option);

		Assert.Equal(ToolExitCodes.CLEAN, exitCode);
		Assert.Empty(error);
	}

	[Theory]
	[InlineData("--no-such-option")]
	[InlineData("no-such-command")]
	public async Task RunAsync_UnknownInput_IsAUsageError(string argument)
	{
		(int exitCode, string output, string error) = await RunToolAsync(argument);

		Assert.Equal(ToolExitCodes.USAGE_ERROR, exitCode);
		Assert.NotEmpty(error);
		Assert.Empty(output);
	}

	// An option that a command would ignore is not accepted, so that help lists only what has an effect.
	[Theory]
	[InlineData("verify --max-diagnostics 5", ToolExitCodes.USAGE_ERROR)]
	[InlineData("mcp --base main", ToolExitCodes.USAGE_ERROR)]
	[InlineData("mcp --json", ToolExitCodes.USAGE_ERROR)]
	[InlineData("hook stop --json", ToolExitCodes.NOT_RUN)]
	public async Task RunAsync_OptionThatTheCommandDoesNotUse_IsRefused(string commandLine, int expected)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		(int exitCode, string output, string error) = await RunToolAsync(commandLine.Split(' '));

		Assert.Equal(expected, exitCode);
		Assert.NotEmpty(error);
		Assert.Empty(output);
	}

	[Theory]
	[InlineData(typeof(OperationCanceledException), 130)]
	[InlineData(typeof(InvalidOperationException), 4)]
	[InlineData(typeof(IOException), 4)]
	public void HandleFailure_Exception_GivesTheExitCode(Type exceptionType, int expected)
	{
		using StringWriter error = new();
		Exception exception = (Exception)Activator.CreateInstance(exceptionType)!;

		int exitCode = ToolApplication.HandleFailure(exception, new CommandOutput(TextWriter.Null, error));

		Assert.Equal(expected, exitCode);
	}

	[Fact]
	public void HandleFailure_MessageWithASecret_IsRedacted()
	{
		using StringWriter error = new();

		_ = ToolApplication.HandleFailure(new InvalidOperationException("Password=Zx9-invented"), new CommandOutput(TextWriter.Null, error));

		Assert.DoesNotContain("Zx9-invented", error.ToString(), StringComparison.Ordinal);
	}

	private static async Task<(int ExitCode, string Output, string Error)> RunToolAsync(params string[] arguments)
	{
		StringWriter output = new();
		await using ConfiguredAsyncDisposable outputScope = output.ConfigureAwait(false);
		StringWriter error = new();
		await using ConfiguredAsyncDisposable errorScope = error.ConfigureAwait(false);

		int exitCode = await ToolApplication.RunAsync(arguments, output, error, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return (exitCode, output.ToString(), error.ToString());
	}
}
