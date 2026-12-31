using System.ComponentModel;

using System.Diagnostics.Tracing;

namespace GoldBull.ContainerRuntimes.Cli;

/// <summary>
/// Covers the process runner with a shell as the child process: a POSIX shell, or Windows PowerShell on Windows. The script
/// is the child's own argument or file; the runner itself never starts a shell.
/// </summary>
public sealed class CliRunnerTest : IDisposable
{
	// The runs of the tests keep their files here, and none may be left in the end.
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("berth-test-");

	private readonly CliRunner _runner;

	private readonly List<string> _scripts = [];

	public CliRunnerTest() => _runner = new CliRunner(_folder.FullName);

	/// <summary>
	/// Gets the ways a child gets its standard input: written into a pipe, and, on Windows, from a file.
	/// </summary>
	public static TheoryData<bool> InputModes => OperatingSystem.IsWindows() ? new(false, true) : new(false);

	/// <inheritdoc />
	public void Dispose()
	{
		_scripts.ForEach(File.Delete);
		string left = FilesLeft();

		if (left.Length > 0)
		{
			// The wait only tells a holder that ends soon from one that stays; the test fails either way.
			Stopwatch waited = Stopwatch.StartNew();

			while (FilesLeft().Length > 0 && waited.Elapsed < TimeSpan.FromSeconds(30))
			{
				Thread.Sleep(50);
			}

			string later = FilesLeft();
			Assert.Fail($"A run left {left}; {(later.Length == 0 ? $"gone after {waited.ElapsedMilliseconds} ms" : $"still there after 30 s: {later}")}.");
		}

		_folder.Delete();
	}

	/// <summary>
	/// Arguments reach the child unchanged, whatever a shell would make of them.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	public async Task ArgumentsAreNotInterpreted(bool fromFile)
	{
		string[] arguments = ["a b", "$HOME", ";rm x", "quote\"d", "back\\slash", "two\nlines", "", "*"];

		CliCommand command = Shell("printf '%s\\0' \"$@\"", "foreach ($a in $args) { [Console]::Out.Write($a + [char]0) }", arguments) with { InputFromFile = fromFile };

		CliResult result = await _runner.CaptureAsync(command, TestContext.Current.CancellationToken);

		Assert.Equal(arguments, result.OutputText.Split('\0')[..^1]);
	}

	/// <summary>
	/// Output and error are kept apart and the exit code is returned.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	public async Task OutputErrorAndExitCodeAreSeparate(bool fromFile)
	{
		CliResult result = await _runner.CaptureAsync(Shell("echo out; echo err >&2; exit 7", "[Console]::Out.Write(\"out`n\"); [Console]::Error.Write(\"err`n\"); exit 7") with { InputFromFile = fromFile }, TestContext.Current.CancellationToken);

		Assert.Equal(7, result.ExitCode);
		Assert.Equal("out\n", result.OutputText);
		Assert.Equal("err\n", result.ErrorText);
	}

	/// <summary>
	/// Bytes pass from standard input to standard output without being decoded.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	public async Task BinaryDataPassesUnchanged(bool fromFile)
	{
		byte[] data = [.. Enumerable.Range(0, 1_000_000).Select(index => (byte)index)];
		MemoryStream input = new(data);
		await using (input.ConfigureAwait(true))
		{
			CliResult result = await _runner.CaptureAsync(Shell("cat", "[Console]::OpenStandardInput().CopyTo([Console]::OpenStandardOutput())") with { StandardInput = input, InputFromFile = fromFile }, TestContext.Current.CancellationToken);

			Assert.Equal(data, result.Output.ToArray());
		}
	}

	/// <summary>
	/// A child without input sees the end of its standard input.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	public async Task StandardInputIsClosedWithoutInput(bool fromFile)
	{
		CliResult result = await _runner.CaptureAsync(Shell("cat; echo done", "$null = [Console]::In.ReadToEnd(); [Console]::Out.Write(\"done`n\")") with { InputFromFile = fromFile }, TestContext.Current.CancellationToken);

		Assert.Equal("done\n", result.OutputText);
	}

	/// <summary>
	/// A child that exits before it has read its input reports its exit code, not a broken pipe.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	public async Task UnreadInputIsNotAFailure(bool fromFile)
	{
		MemoryStream input = new(new byte[8_000_000]);
		await using (input.ConfigureAwait(true))
		{
			CliResult result = await _runner.CaptureAsync(Shell("exit 3", "exit 3") with { StandardInput = input, InputFromFile = fromFile }, TestContext.Current.CancellationToken);

			Assert.Equal(3, result.ExitCode);
		}
	}

	/// <summary>
	/// Variables of the command are added to the environment of the child only.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task EnvironmentIsAddedForTheChild()
	{
		CliCommand command = Shell("printf %s \"$GB_BERTH_RUNNER_TEST\"", "[Console]::Out.Write($env:GB_BERTH_RUNNER_TEST)") with
		{
			Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["GB_BERTH_RUNNER_TEST"] = "first\nsecond" },
		};

		CliResult result = await _runner.CaptureAsync(command, TestContext.Current.CancellationToken);

		Assert.Equal("first\nsecond", result.OutputText);
		Assert.Null(Environment.GetEnvironmentVariable("GB_BERTH_RUNNER_TEST"));
	}

	/// <summary>
	/// The child gets a prefixed Docker variable of this process under the name Docker reads.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task PrefixedDockerVariableReachesTheChild()
	{
		Environment.SetEnvironmentVariable("GB_BERTH_DOCKER_RUNNER_TEST", "value");

		try
		{
			CliCommand command = Shell("printf %s \"$DOCKER_RUNNER_TEST\"", "[Console]::Out.Write($env:DOCKER_RUNNER_TEST)");

			CliResult result = await _runner.CaptureAsync(command, TestContext.Current.CancellationToken);

			Assert.Equal("value", result.OutputText);
		}
		finally
		{
			Environment.SetEnvironmentVariable("GB_BERTH_DOCKER_RUNNER_TEST", null);
		}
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
		FirstWriteStream output = new();
		await using (output.ConfigureAwait(true))
		{
			Task<int> run = _runner.RunAsync(Shell("echo $$; sleep 60", "[Console]::Out.Write(\"$PID`n\"); Start-Sleep -Seconds 60"), output, Stream.Null, cancellation.Token);
			string firstWrite = await output.FirstWrite.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
			await cancellation.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
			AssertExited(int.Parse(firstWrite.Trim(), System.Globalization.CultureInfo.InvariantCulture));
		}
	}

	/// <summary>
	/// A destination that fails stops the child and passes the failure on.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FailingDestinationStopsTheChild()
	{
		MemoryStream output = new(new byte[1]);
		await using (output.ConfigureAwait(true))
		{
			await Assert.ThrowsAsync<NotSupportedException>(() => _runner.RunAsync(Shell("yes", "while ($true) { [Console]::Out.Write(\"y`n\") }"), output, Stream.Null, TestContext.Current.CancellationToken));
		}
	}

	/// <summary>
	/// Cancelling stops a child that reads its input from a file, and the files are deleted.
	/// </summary>
	/// <param name="fromFile">How the child gets its input.</param>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Theory]
	[MemberData(nameof(InputModes))]
	[SuppressMessage("Reliability", "CA2025", Justification = "The run is awaited before the streams go out of scope.")]
	public async Task CancellationKillsTheChild(bool fromFile)
	{
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		string marker = Path.Combine(Path.GetTempPath(), "berth-" + Path.GetRandomFileName());
		_scripts.Add(marker);
		CliCommand command = Shell("echo $$ > \"$1\"; sleep 60", "Set-Content -LiteralPath $args[0] -Value $PID; Start-Sleep -Seconds 60", marker) with { InputFromFile = fromFile };

		Task<int> run = _runner.RunAsync(command, Stream.Null, Stream.Null, cancellation.Token);
		int processId = await ReadProcessIdAsync(marker);
		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
		AssertExited(processId);
	}

	/// <summary>
	/// A process that the child leaves behind holds the output open; a run with its input from a file returns all the same.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FileInputRunDoesNotWaitForAProcessLeftBehind()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows runs a command with its input from a file.");

		// The process left behind writes nothing, so the output is its identifier only.
		CliCommand command = Shell(string.Empty, "(Start-Process powershell.exe -ArgumentList '-NoProfile','-Command','Start-Sleep -Seconds 90' -NoNewWindow -PassThru).Id; exit 0") with { InputFromFile = true };
		MemoryStream output = new();
		await using (output.ConfigureAwait(true))
		{
			int exitCode = await _runner.RunAsync(command, output, Stream.Null, TestContext.Current.CancellationToken)
				.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);

			using Process left = Process.GetProcessById(int.Parse(Encoding.ASCII.GetString(output.ToArray()).Trim(), System.Globalization.CultureInfo.InvariantCulture));
			bool running = !left.HasExited;

			// It holds the files until it has ended.
			left.Kill();
			WaitUntilGone(left);

			Assert.Equal(0, exitCode);
			Assert.True(running, "The process that held the output had already ended.");
		}
	}

	/// <summary>
	/// The files of a run are readable by their owner only, and nobody else can open them on Windows.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FilesOfAFileInputRunArePrivate()
	{
		ObservedStream input = new(_folder.FullName);
		await using (input.ConfigureAwait(true))
		{
			CliCommand command = Shell("exit 0", "exit 0") with { StandardInput = input, InputFromFile = true };

			Exception? failure = await Record.ExceptionAsync(() => _runner.CaptureAsync(command, TestContext.Current.CancellationToken));

			Assert.Equal(OperatingSystem.IsWindows() ? null : typeof(PlatformNotSupportedException), failure?.GetType());
			Assert.Equal(3, input.Files);
			Assert.Equal(0, input.OpenToOthers);
		}
	}

	/// <summary>
	/// An input that is shorter than it says it is fails the run before the program starts.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task ShortInputFileRunsNothing()
	{
		ObservedStream input = new(_folder.FullName) { Missing = 1 };
		await using (input.ConfigureAwait(true))
		{
			CliCommand command = new("berth-no-such-executable", []) { StandardInput = input, InputFromFile = true };

			IOException failure = await Assert.ThrowsAsync<IOException>(() => _runner.CaptureAsync(command, TestContext.Current.CancellationToken));

			Assert.Contains("was not run", failure.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// A command with its input from a file takes no variables, because its process gets the environment of this one.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FileInputTakesNoEnvironment()
	{
		CliCommand command = new("berth-no-such-executable", [])
		{
			Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["GB_BERTH_RUNNER_TEST"] = "value" },
			InputFromFile = true,
		};

		await Assert.ThrowsAsync<NotSupportedException>(() => _runner.CaptureAsync(command, TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Only Windows takes the input from a file: elsewhere the command is refused, and there a missing executable fails the
	/// start.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task FileInputNeedsWindows()
	{
		CliCommand command = new("berth-no-such-executable", []) { InputFromFile = true };

		Exception? failure = await Record.ExceptionAsync(() => _runner.CaptureAsync(command, TestContext.Current.CancellationToken));

		Assert.IsType(OperatingSystem.IsWindows() ? typeof(Win32Exception) : typeof(PlatformNotSupportedException), failure);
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

	/// <summary>
	/// On Windows, where a read of a child's output blocks its thread, no thread of the pool reads it, so that commands
	/// that run long leave the pool to the rest of the process.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task NoPoolThreadOfWindowsReadsTheOutput()
	{
		ThreadStream output = new();
		await using (output.ConfigureAwait(true))
		{
			int exitCode = await _runner.RunAsync(Shell("echo out", "[Console]::Out.Write('out')"), output, Stream.Null, TestContext.Current.CancellationToken);

			Assert.Equal(0, exitCode);
			Assert.NotEmpty(output.WrittenOnPoolThread);

			if (OperatingSystem.IsWindows())
			{
				Assert.DoesNotContain(true, output.WrittenOnPoolThread);
			}
		}
	}

	/// <summary>
	/// A run writes the events that trace a hung run, and names no more of the command than its first arguments.
	/// </summary>
	/// <returns>A task that represents the asynchronous test.</returns>
	[Fact]
	public async Task RunWritesItsEventsWithoutTheLaterArguments()
	{
		string marker = Guid.NewGuid().ToString("N");
		CliCommand command = OperatingSystem.IsWindows()
			? new CliCommand("cmd.exe", ["/c", "rem", marker, "secret"])
			: new CliCommand("/bin/sh", ["-c", ":", marker, "secret"]);
		using CommandEvents events = new();

		CliResult result = await _runner.CaptureAsync(command, TestContext.Current.CancellationToken);

		(string Name, long Command, string Text) = Assert.Single(events.Written, written => written.Text.Contains(marker, StringComparison.Ordinal));
		Assert.Equal(0, result.ExitCode);
		Assert.DoesNotContain("secret", Text, StringComparison.Ordinal);
		Assert.Equal(["Starting", "Exited", "Completed"], events.Written.Where(written => written.Command == Command).Select(static written => written.Name));
	}

	private CliCommand Shell(string posixScript, string powerShellScript, params string[] arguments)
	{
		if (!OperatingSystem.IsWindows())
		{
			return new CliCommand("/bin/sh", ["-c", posixScript, "sh", .. arguments]);
		}

		// A script file takes its arguments as they are, which -Command does not.
		string script = Path.Combine(Path.GetTempPath(), "berth-" + Path.GetRandomFileName() + ".ps1");
		File.WriteAllText(script, powerShellScript);
		_scripts.Add(script);

		return new CliCommand("powershell.exe", ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script, .. arguments]);
	}

	// The child writes the file while the test waits, so an incomplete one is read again.
	private static async Task<int> ReadProcessIdAsync(string path)
	{
		Stopwatch waited = Stopwatch.StartNew();

		while (true)
		{
			try
			{
				string text = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);

				if (text.EndsWith('\n'))
				{
					return int.Parse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture);
				}
			}
			catch (IOException) when (waited.Elapsed < TimeSpan.FromSeconds(30))
			{
				// Not there yet, or still open for writing.
			}

			Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "The child did not write its identifier.");
			await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken).ConfigureAwait(true);
		}
	}

	// WaitForExitAsync returns as soon as the exit code is set, which is before the process has closed its handles.
	private static void WaitUntilGone(Process process)
		=> Assert.True(process.WaitForExit(TimeSpan.FromSeconds(30)), "The process is still running.");

	private string FilesLeft() => string.Join(", ", _folder.EnumerateFiles().Select(static file => file.Name));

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

	// Notes for each write whether a thread of the pool made it.
	private sealed class ThreadStream : MemoryStream
	{
		public ConcurrentQueue<bool> WrittenOnPoolThread { get; } = new();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			WrittenOnPoolThread.Enqueue(Thread.CurrentThread.IsThreadPoolThread);
			return base.WriteAsync(buffer, cancellationToken);
		}
	}

	// The events of the runners of the whole process, those of other tests included.
	private sealed class CommandEvents : EventListener
	{
		private readonly ConcurrentQueue<(string Name, long Command, string Text)> _written = new();

		public IEnumerable<(string Name, long Command, string Text)> Written => _written;

		protected override void OnEventSourceCreated(EventSource eventSource)
		{
			if (CliEventSource.SOURCE_NAME.Equals(eventSource.Name, StringComparison.Ordinal))
			{
				EnableEvents(eventSource, EventLevel.Informational);
			}
		}

		protected override void OnEventWritten(EventWrittenEventArgs eventData)
		{
			if (eventData.EventId != 0 && eventData.Payload is { Count: > 0 } payload)
			{
				_written.Enqueue((eventData.EventName!, (long)payload[0]!, payload.Count > 1 ? $"{payload[1]}" : string.Empty));
			}
		}
	}

	// Looks at the files of the run while the runner reads this input.
	private sealed class ObservedStream(string folder) : MemoryStream([1, 2, 3])
	{
		public int Files { get; private set; }

		public int OpenToOthers { get; private set; }

		public int Missing { get; init; }

		public override long Length => base.Length + Missing;

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			string[] files = Directory.GetFiles(folder);
			Files = files.Length;
			OpenToOthers = files.Count(IsOpenToOthers);
			return base.ReadAsync(buffer, cancellationToken);
		}

		private static bool IsOpenToOthers(string path)
		{
			if (!OperatingSystem.IsWindows())
			{
				return File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite);
			}

			try
			{
				using FileStream other = File.OpenRead(path);
				return true;
			}
			catch (IOException)
			{
				return false;
			}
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
