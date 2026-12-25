#nullable enable

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using GoldBull.Berth.Runtimes.Cli;

using Xunit;

namespace GoldBull.Berth.Tests.Runtimes.Cli;

/// <summary>
/// Covers the process runner with a POSIX shell as the child process. The script is the child's own argument; the runner
/// itself never starts a shell.
/// </summary>
public sealed class CliRunnerTest
{
	private readonly CliRunner _runner = new();

	/// <summary>
	/// Arguments reach the child unchanged, whatever a shell would make of them.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ArgumentsAreNotInterpreted()
	{
		string[] arguments = ["a b", "$HOME", ";rm x", "quote\"d", "back\\slash", "two\nlines", "", "*"];

		CliResult result = await _runner.CaptureAsync(Shell("printf '%s\\0' \"$@\"", arguments), TestContext.Current.CancellationToken);

		Assert.Equal(arguments, result.OutputText.Split('\0')[..^1]);
	}

	/// <summary>
	/// Output and error are kept apart and the exit code is returned.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task OutputErrorAndExitCodeAreSeparate()
	{
		CliResult result = await _runner.CaptureAsync(Shell("echo out; echo err >&2; exit 7"), TestContext.Current.CancellationToken);

		Assert.Equal(7, result.ExitCode);
		Assert.Equal("out\n", result.OutputText);
		Assert.Equal("err\n", result.ErrorText);
	}

	/// <summary>
	/// Bytes pass from standard input to standard output without being decoded.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task BinaryDataPassesUnchanged()
	{
		byte[] data = [.. Enumerable.Range(0, 1_000_000).Select(index => (byte)index)];
		using MemoryStream input = new(data);

		CliResult result = await _runner.CaptureAsync(Shell("cat") with { StandardInput = input }, TestContext.Current.CancellationToken);

		Assert.Equal(data, result.Output.ToArray());
	}

	/// <summary>
	/// A child without input sees the end of its standard input.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task StandardInputIsClosedWithoutInput()
	{
		CliResult result = await _runner.CaptureAsync(Shell("cat; echo done"), TestContext.Current.CancellationToken);

		Assert.Equal("done\n", result.OutputText);
	}

	/// <summary>
	/// A child that exits before it has read its input reports its exit code, not a broken pipe.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task UnreadInputIsNotAFailure()
	{
		using MemoryStream input = new(new byte[8_000_000]);

		CliResult result = await _runner.CaptureAsync(Shell("exit 3") with { StandardInput = input }, TestContext.Current.CancellationToken);

		Assert.Equal(3, result.ExitCode);
	}

	/// <summary>
	/// Variables of the command are added to the environment of the child only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EnvironmentIsAddedForTheChild()
	{
		CliCommand command = Shell("printf %s \"$BERTH_RUNNER_TEST\"") with
		{
			Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["BERTH_RUNNER_TEST"] = "first\nsecond" },
		};

		CliResult result = await _runner.CaptureAsync(command, TestContext.Current.CancellationToken);

		Assert.Equal("first\nsecond", result.OutputText);
		Assert.Null(Environment.GetEnvironmentVariable("BERTH_RUNNER_TEST"));
	}

	/// <summary>
	/// Output arrives while the child is still running, and cancelling stops the child.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2025", Justification = "The run is awaited before the streams go out of scope.")]
	public async Task CancellationStopsTheRunningChild()
	{
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using FirstWriteStream output = new();

		Task<int> run = _runner.RunAsync(Shell("echo $$; sleep 60"), output, Stream.Null, cancellation.Token);
		string firstWrite = await output.FirstWrite.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
		AssertExited(int.Parse(firstWrite.Trim(), System.Globalization.CultureInfo.InvariantCulture));
	}

	/// <summary>
	/// A destination that fails stops the child and passes the failure on.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FailingDestinationStopsTheChild()
	{
		using MemoryStream output = new(new byte[1]);

		await Assert.ThrowsAsync<NotSupportedException>(() => _runner.RunAsync(Shell("yes"), output, Stream.Null, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// An executable that does not exist fails the start.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task MissingExecutableThrows()
	{
		CliCommand command = new("berth-no-such-executable", []);

		await Assert.ThrowsAsync<Win32Exception>(() => _runner.CaptureAsync(command, TestContext.Current.CancellationToken));
	}

	private static CliCommand Shell(string script, params string[] arguments)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The child process of this test is a POSIX shell.");

		return new CliCommand("/bin/sh", ["-c", script, "sh", .. arguments]);
	}

	private static void AssertExited(int processId)
	{
		try
		{
			using Process process = Process.GetProcessById(processId);
			Assert.True(process.WaitForExit(TimeSpan.FromSeconds(30)), "The child is still running.");
		}
		catch (ArgumentException)
		{
			// The process is gone.
		}
	}

	private sealed class FirstWriteStream : MemoryStream
	{
		private readonly TaskCompletionSource<string> _firstWrite = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<string> FirstWrite => _firstWrite.Task;

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			_firstWrite.TrySetResult(Encoding.UTF8.GetString(buffer.Span));
			return ValueTask.CompletedTask;
		}
	}
}
