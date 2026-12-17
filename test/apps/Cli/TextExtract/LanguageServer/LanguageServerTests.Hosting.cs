// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GoldBull.Apps.Cli.TextExtract.Harness;
using GoldBull.Apps.Cli.TextExtract.Lint;
using GoldBull.TextExtract;
using Message = byte[];

namespace GoldBull.Apps.Cli.TextExtract.LanguageServer;

public sealed partial class LanguageServerTests
{
	/// <summary>The token cancels a session that waits for a message that does not come.</summary>
	[Fact]
	public void Run_CancelledWhileWaitingForAMessage_Throws()
	{
		// Arrange
		using BlockedStream input = new();
		using MemoryStream output = new();
		using CancellationTokenSource cancellation = new(TimeSpan.FromMilliseconds(200));

		// Act
		Exception? failure = Record.Exception(() => LspServer.Run(input, output, cancellation.Token));
		input.Release();

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(failure);
		Assert.Empty(output.ToArray());
	}

	/// <summary>A cancelled <c>lsp</c> run ends like the other commands: one line on standard error and exit code 130.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	[Theory]
	[InlineData("lsp")]
	[InlineData("lsp --stdio")]
	public void Application_CancelledToken_ExitsWithTheCancelledCode(string commandLine)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(commandLine.Split(' '), standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(130, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal("error: cancelled\n", Texts.StrictUtf8(standardError.ToArray()));
	}

	/// <summary><c>lsp</c> accepts <c>--stdio</c> once and nothing else.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	/// <param name="error">The one line of standard error.</param>
	[Theory]
	[InlineData("lsp --bogus", "error: unknown option '--bogus'\n")]
	[InlineData("lsp --STDIO", "error: unknown option '--STDIO'\n")]
	[InlineData("lsp --stdio --bogus", "error: unknown option '--bogus'\n")]
	[InlineData("lsp --stdio --stdio", "error: option '--stdio' is given more than once\n")]
	[InlineData("lsp extra", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	[InlineData("lsp -", "error: surplus argument '-'; usage: lsp [--stdio]\n")]
	[InlineData("lsp extra --stdio", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	[InlineData("lsp --stdio extra", "error: surplus argument 'extra'; usage: lsp [--stdio]\n")]
	public void Application_LspWithAnyOtherArgument_IsAUsageError(string commandLine, string error)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange: the token is cancelled, so that a command that took the arguments would end at once and not read the standard
		// input of the test run.
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(commandLine.Split(' '), standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(2, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal(error, Texts.StrictUtf8(standardError.ToArray()));
	}

	/// <summary>The program serves a session on its standard streams, writes nothing else and ends at <c>exit</c> while its input is still open.</summary>
	/// <param name="commandLine">The command and its arguments, separated by blanks.</param>
	[Theory]
	[InlineData("lsp")]
	[InlineData("lsp --stdio")]
	public void Program_Session_IsServedOnTheStandardStreams(string commandLine)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		// Arrange
		byte[] session = Join(Request("1", "initialize"), Notification("initialized"), DidOpen(TEMPLATE_URI, LintSamples.DUPLICATE_RULE), Request("2", "shutdown"), Notification("exit"));

		// Act
		ProbeResult result = RunWithOpenInput(commandLine.Split(' '), session);

		// Assert
		result.AssertExitCode(0);
		Assert.Empty(result.StandardErrorBytes);
		List<JsonElement> messages = Frames(result.StandardOutputBytes);
		Assert.Equal(3, messages.Count);
		(_, _, string[] findings) = Published(messages[1]);
		Assert.Equal(["4:0-4:25 2 TX0603 textextract"], findings);
	}

	/// <summary>A program whose standard input is closed at once ends with 1 and writes nothing.</summary>
	[Fact]
	public void Program_ClosedInput_ExitsOneWithoutOutput()
	{
		// Act
		ProbeResult result = ConverterProbe.Run(["lsp"]);

		// Assert
		result.AssertExitCode(1);
		Assert.Empty(result.StandardOutputBytes);
		Assert.Empty(result.StandardErrorBytes);
	}

	// Starts the program, writes the bytes to its standard input and leaves it open until the program has ended.
	private static ProbeResult RunWithOpenInput(string[] arguments, byte[] input)
	{
		string host = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
		ProcessStartInfo startInfo = new()
		{
			FileName = File.Exists(host) ? host : "dotnet",
			UseShellExecute = false,
			CreateNoWindow = true,
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = AppContext.BaseDirectory,
		};
		startInfo.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "GoldBull.Apps.Cli.TextExtract.dll"));
		foreach (string argument in arguments)
		{
			startInfo.ArgumentList.Add(argument);
		}

		using Process process = new() { StartInfo = startInfo };
		using MemoryStream output = new();
		using MemoryStream error = new();
		process.Start();
		Thread outputReader = new(() => process.StandardOutput.BaseStream.CopyTo(output)) { IsBackground = true };
		Thread errorReader = new(() => process.StandardError.BaseStream.CopyTo(error)) { IsBackground = true };
		outputReader.Start();
		errorReader.Start();
		process.StandardInput.BaseStream.Write(input);
		process.StandardInput.BaseStream.Flush();
		bool exited = process.WaitForExit(TimeSpan.FromMinutes(1));
		if (!exited)
		{
			process.Kill(entireProcessTree: true);
		}

		process.StandardInput.Close();
		outputReader.Join();
		errorReader.Join();
		Assert.True(exited, "The server did not end at 'exit' while its input was open.");
		return new ProbeResult(process.ExitCode, output.ToArray(), error.ToArray());
	}
}
