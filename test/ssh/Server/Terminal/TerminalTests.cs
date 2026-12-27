// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Recording;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Terminal.Doubles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>
/// The cases that hold on every system. A class for each system gives the commands and skips on the others.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public abstract partial class TerminalTests : IDisposable
{
	private const int LOCAL_MEMORY_BOUND = 64 * 1024 * 1024;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	/// <summary>Sets the time every test gets.</summary>
	/// <remarks>It bounds a test that hangs. A test that starts PowerShell on a hosted Windows runner takes 19 to 30 seconds when it passes.</remarks>
	protected TerminalTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(90));

	/// <summary>Gets the token of the test.</summary>
	/// <value>Cancelled after 30 seconds.</value>
	protected CancellationToken Token => _timeout.Token;

	/// <summary>Gets whether the running system is the one of the class.</summary>
	/// <value>The tests skip otherwise.</value>
	protected abstract bool Supported { get; }

	/// <summary>Gets the commands of the system.</summary>
	/// <value>Command lines of its shell.</value>
	private protected abstract Dialect Commands { get; }

	[Fact]
	[Trait("Case", "TC-TERMINAL-001")]
	public async Task Shell_RunsOnAPseudoTerminal()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram shell = await host.ShellAsync(Terminal(), Token);

		await WriteAsync(shell.Channel.Stream, Commands.TerminalCheck + Commands.Exit(7) + Commands.LineEnd);
		string output = await ReadToEndAsync(shell.Channel.Stream);

		Assert.Contains(Commands.TerminalCheckMarker, output, StringComparison.Ordinal);
		Assert.Equal(7u, (await shell.Completion.WaitAsync(Token)).ExitStatus);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-002")]
	public async Task Command_WithoutATerminal_KeepsTheStreamsApart()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.TwoStreams, null, Token);

		Task<string> errors = ReadToEndAsync(command.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR));
		string output = await ReadToEndAsync(command.Channel.Stream);

		Assert.Contains("out-2", output, StringComparison.Ordinal);
		Assert.DoesNotContain("err-4", output, StringComparison.Ordinal);
		Assert.Contains("err-4", await errors, StringComparison.Ordinal);
		Assert.DoesNotContain("out-2", await errors, StringComparison.Ordinal);
		Assert.Equal(3u, (await command.Completion.WaitAsync(Token)).ExitStatus);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-003")]
	public async Task Program_ReadsTheTerminalTypeAndSize()
	{
		await using TerminalHost host = await StartAsync();
		SshSessionRequest request = new() { Terminal = new SshTerminalRequest { Type = "vt220", Size = new SshTerminalSize(101, 37) } };
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.TypeAndSize, request, Token);

		string output = await ReadToEndAsync(command.Channel.Stream);

		Assert.Contains("vt220", output, StringComparison.Ordinal);
		Assert.Matches(Commands.SizePattern(101, 37), output);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-004")]
	public async Task WindowChange_IsSeenByTheProgram()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram shell = await host.ShellAsync(Terminal(), Token);

		await shell.ResizeAsync(new SshTerminalSize(120, 50), Token);
		await WriteAsync(shell.Channel.Stream, Commands.ShowSize + Commands.LineEnd + Commands.Exit(0) + Commands.LineEnd);

		// Not Assert.Matches, which cuts the output off in its message.
		string output = await ReadToEndAsync(shell.Channel.Stream);
		Assert.True(Regex.IsMatch(output, Commands.SizePattern(120, 50)), output);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-008")]
	public async Task Break_ReachesTheProgram()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.WaitsForAttention, Terminal(), Token);
		await ReadUntilAsync(command.Channel.Stream, Commands.ReadyMarker);

		Assert.True(await command.BreakAsync(TimeSpan.FromMilliseconds(500), Token));

		await ReadUntilAsync(command.Channel.Stream, Commands.AttentionMarker);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-009")]
	public async Task Programs_RunUnderTheServerAccount()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.ShowAccount, null, Token);

		string output = await ReadToEndAsync(command.Channel.Stream);

		Assert.Contains(Environment.UserName, output, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain(TerminalHost.USER, output, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-010")]
	public async Task Environment_HoldsOnlyWhatIsConfiguredAndAllowed()
	{
		string secret = "SSH_TEST_SECRET_" + Guid.NewGuid().ToString("N");
		string inherited = "SSH_TEST_INHERITED_" + Guid.NewGuid().ToString("N");
		Environment.SetEnvironmentVariable(secret, "secret-value");
		Environment.SetEnvironmentVariable(inherited, "inherited-value");

		try
		{
			await using TerminalHost host = await StartAsync(new TerminalSettings
			{
				Terminal = options =>
				{
					options.ShellPath = Commands.ShellPath;
					options.Environment["CONFIGURED"] = "configured-value";
					options.InheritedVariables.Add(inherited);
				},
				Server = server => server.AddSessionEnvironment(TerminalHost.OWNER, "agent", new AgentAddress()),
			});
			SshSessionRequest request = new() { Environment = new Dictionary<string, string> { ["CLIENT_SET"] = "client-value", ["SSH_AUTH_SOCK"] = "client-address" } };
			await using ISshRemoteProgram command = await host.CommandAsync(Commands.ShowEnvironment, request, Token);

			string output = await ReadToEndAsync(command.Channel.Stream);

			Assert.Contains("CONFIGURED=configured-value", output, StringComparison.Ordinal);
			Assert.Contains(inherited + "=inherited-value", output, StringComparison.Ordinal);
			Assert.Contains("CLIENT_SET=client-value", output, StringComparison.Ordinal);
			Assert.Contains("SSH_AUTH_SOCK=extension-address", output, StringComparison.Ordinal);
			Assert.DoesNotContain("client-address", output, StringComparison.Ordinal);
			Assert.DoesNotContain("secret-value", output, StringComparison.Ordinal);
		}
		finally
		{
			Environment.SetEnvironmentVariable(secret, null);
			Environment.SetEnvironmentVariable(inherited, null);
		}
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-011")]
	public async Task ClosedChannel_EndsTheProgramAndItsChildren()
	{
		await using TerminalHost host = await StartAsync(new TerminalSettings
		{
			Terminal = options =>
			{
				options.ShellPath = Commands.ShellPath;
				options.TerminationTimeout = TimeSpan.FromSeconds(2);
			},
		});
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.StartsAChildAndWaits, null, Token);
		int child = await ReadProcessIdAsync(command.Channel.Stream);
		Assert.True(IsRunning(child));

		await command.Channel.DisposeAsync();

		await UntilGoneAsync(child);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-TERMINAL-012")]
	public async Task ChildLeftBehind_EndsOrStaysAsConfigured(bool endChildren)
	{
		await using TerminalHost host = await StartAsync(new TerminalSettings
		{
			Terminal = options =>
			{
				options.ShellPath = Commands.ShellPath;
				options.EndChildProcesses = endChildren;
				options.TerminationTimeout = TimeSpan.FromSeconds(2);
			},
		});
		await using ISshRemoteProgram shell = await host.ShellAsync(Terminal(), Token);
		await WriteAsync(shell.Channel.Stream, Commands.LeavesAChild + Commands.LineEnd);
		int child = await ReadProcessIdAsync(shell.Channel.Stream);

		try
		{
			await WriteAsync(shell.Channel.Stream, Commands.Exit(0) + Commands.LineEnd);
			await shell.Completion.WaitAsync(TimeSpan.FromSeconds(10), Token);

			if (endChildren)
			{
				await UntilGoneAsync(child);
			}
			else
			{
				Assert.True(IsRunning(child));
			}
		}
		finally
		{
			Kill(child);
		}
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-013")]
	public async Task LostConnection_EndsTheProcessesAndFreesTheTerminal()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram shell = await host.ShellAsync(Terminal(), Token);
		await WriteAsync(shell.Channel.Stream, Commands.ShowShellProcessId + Commands.LineEnd);
		int process = await ReadProcessIdAsync(shell.Channel.Stream);
		Assert.NotEqual(0, OpenTerminals() ?? 1);

		host.Drop();

		await UntilGoneAsync(process);
		await UntilAsync(() => (OpenTerminals() ?? 0) == 0);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-014")]
	public async Task StoppedServer_EndsThePrograms()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram shell = await host.ShellAsync(Terminal(), Token);
		await WriteAsync(shell.Channel.Stream, Commands.ShowShellProcessId + Commands.LineEnd);
		int process = await ReadProcessIdAsync(shell.Channel.Stream);
		using CancellationTokenSource drain = new(TimeSpan.FromSeconds(1));

		await host.StopAsync(drain.Token);

		await UntilGoneAsync(process);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-015")]
	public async Task OutputNobodyReads_HoldsTheProgramBack()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.WritesForever, null, Token);
		int process = await ReadProcessIdAsync(command.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR));
		long before = GC.GetTotalMemory(forceFullCollection: true);

		await Task.Delay(TimeSpan.FromSeconds(1), Token);
		TimeSpan first = ProcessorTime(process);
		await Task.Delay(TimeSpan.FromSeconds(1), Token);

		Assert.InRange(ProcessorTime(process) - first, TimeSpan.Zero, TimeSpan.FromMilliseconds(200));
		Assert.InRange(GC.GetTotalMemory(forceFullCollection: true) - before, long.MinValue, LOCAL_MEMORY_BOUND);
		await command.Channel.Stream.ReadExactlyAsync(new byte[4 * 1024 * 1024], Token);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-016")]
	public async Task InputNobodyReads_HoldsTheClientBack()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.ReadsNothing, null, Token);
		byte[] data = new byte[32 * 1024 * 1024];
		long before = GC.GetTotalMemory(forceFullCollection: true);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task writing = command.Channel.Stream.WriteAsync(data, stop.Token).AsTask();
		Task first = await Task.WhenAny(writing, Task.Delay(TimeSpan.FromSeconds(2), Token));

		Assert.NotSame(writing, first);
		Assert.InRange(GC.GetTotalMemory(forceFullCollection: true) - before, long.MinValue, data.Length / 2);
		await stop.CancelAsync();
		await Task.WhenAny(writing).WaitAsync(Token);
		Assert.True(writing.IsCanceled);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-017")]
	public async Task MissingShell_FailsTheRequestAndIsLogged()
	{
		string missing = Commands.MissingShellPath;
		await using TerminalHost host = await StartAsync(new TerminalSettings { Terminal = options => options.ShellPath = missing });

		await Assert.ThrowsAsync<SshException>(async () => await host.ShellAsync(Terminal(), Token));

		Assert.Contains(missing, host.Log.Text, StringComparison.Ordinal);
		await UntilAsync(() => (OpenTerminals() ?? 0) == 0);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-018")]
	public async Task WithoutAHandler_EveryRequestFailsAndNothingStarts()
	{
		await using TerminalHost host = await StartAsync(new TerminalSettings { Install = false });
		ISshChannel channel = await host.OpenAsync(Token);
		IReadOnlyList<int>? before = ChildProcesses();

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "xterm" }), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command(Commands.ShowAccount), Token));

		Assert.Equal(before, ChildProcesses());
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-019")]
	public async Task BinaryOutput_ArrivesUnchanged()
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.WritesEveryByte, null, Token);
		using MemoryStream output = new();

		await command.Channel.Stream.CopyToAsync(output, Token);

		Assert.Equal(Enumerable.Range(0, 256).Select(static value => (byte)value).ToArray(), output.ToArray());
	}

	[Theory]
	[InlineData(0U)]
	[InlineData(255U)]
	[Trait("Case", "TC-TERMINAL-020")]
	public async Task ExitStatus_IsReported(uint status)
	{
		await using TerminalHost host = await StartAsync();
		await using ISshRemoteProgram command = await host.CommandAsync(Commands.Exit(status), null, Token);

		Assert.Equal(status, (await command.Completion.WaitAsync(Token)).ExitStatus);
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-021")]
	public async Task Recording_HoldsOutputAndResizeButNoPassword()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("terminal-");

		try
		{
			await using (TerminalHost host = await StartAsync(new TerminalSettings
			{
				Terminal = options => options.ShellPath = Commands.ShellPath,
				Server = server => server.ConfigureObservability(observability => observability.AddSessionRecording(
					TerminalHost.OWNER,
					recording =>
					{
						recording.Enabled = true;
						recording.Directory = folder.FullName;
					})),
			}))
			{
				await using ISshRemoteProgram command = await host.CommandAsync(Commands.AsksForAPassword, Terminal(), Token);
				await ReadUntilAsync(command.Channel.Stream, Commands.PromptMarker);
				await command.ResizeAsync(new SshTerminalSize(100, 40), Token);
				await WriteAsync(command.Channel.Stream, "hunter2" + Commands.LineEnd);
				await ReadUntilAsync(command.Channel.Stream, "done-2");
				await command.Completion.WaitAsync(Token);
			}

			List<Stream> parts = [.. folder.GetFiles("*", SearchOption.AllDirectories).OrderBy(static file => file.Name, StringComparer.Ordinal).Select(static file => file.OpenRead())];
			List<SshRecordingFrame> frames = [];

			await foreach (SshRecordingFrame frame in SshRecordingReader.ReadAsync(parts, Token))
			{
				frames.Add(frame);
			}

			foreach (Stream part in parts)
			{
				await part.DisposeAsync();
			}

			string output = string.Concat(frames.Where(static frame => frame.Kind == SshRecordingFrameKind.Output).Select(static frame => Encoding.UTF8.GetString(frame.Data.Span)));
			Assert.Contains("done-2", output, StringComparison.Ordinal);
			Assert.Contains(frames, static frame => frame.Kind == SshRecordingFrameKind.Resize && frame.Columns == 100);
			Assert.DoesNotContain("hunter2", output, StringComparison.Ordinal);
			Assert.DoesNotContain(frames, static frame => frame.Kind == SshRecordingFrameKind.Input);
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Fact]
	[Trait("Case", "TC-TERMINAL-022")]
	public async Task HostileTerminalType_IsRefused()
	{
		await using TerminalHost host = await StartAsync(new TerminalSettings
		{
			Server = server => server.UpdateSessionOptions(TerminalHost.OWNER, static options => options.MaximumTerminalTypeLength = 64),
		});
		ISshConnection connection = await host.ConnectAsync(Token);

		foreach (string type in (string[])["../../etc/passwd", "xterm\u0001", new string('x', 65)])
		{
			ISshChannel refused = await connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.False(await refused.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = type }), Token));
		}

		ISshChannel accepted = await connection.OpenChannelAsync("session", cancellationToken: Token);
		Assert.True(await accepted.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = new string('x', 64) }), Token));
	}

	/// <summary>Frees the token of the test.</summary>
	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}

	/// <summary>Frees the token of the test.</summary>
	/// <param name="disposing">Whether managed resources are freed.</param>
	protected virtual void Dispose(bool disposing)
	{
		if (disposing)
		{
			_timeout.Dispose();
		}
	}

	/// <summary>Gets the number of pseudo-terminals the process holds open.</summary>
	/// <returns>The number, or <see langword="null"/> when the system cannot tell.</returns>
	protected virtual int? OpenTerminals() => null;

	/// <summary>Gets the processes this process started that still exist.</summary>
	/// <returns>Their identifiers, or <see langword="null"/> when the system cannot tell.</returns>
	protected virtual IReadOnlyList<int>? ChildProcesses() => null;

	private async Task<TerminalHost> StartAsync(TerminalSettings? settings = null)
	{
		Assert.SkipUnless(Supported, "The case is for another system.");

		return await TerminalHost.StartAsync(
			settings ?? new TerminalSettings { Terminal = options => options.ShellPath = Commands.ShellPath },
			Token);
	}

	private static SshSessionRequest Terminal(params SshTerminalMode[] modes) =>
		new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24), Modes = modes } };

	private async Task WriteAsync(Stream stream, string text)
	{
		await stream.WriteAsync(Encoding.UTF8.GetBytes(text), Token);
		await stream.FlushAsync(Token);
	}

	private async Task<string> ReadToEndAsync(Stream stream)
	{
		using MemoryStream bytes = new();
		await stream.CopyToAsync(bytes, Token);

		return Encoding.UTF8.GetString(bytes.ToArray());
	}

	private async Task<string> ReadUntilAsync(Stream stream, string marker) =>
		await ReadUntilAsync(stream, text => text.Contains(marker, StringComparison.Ordinal));

	private async Task<string> ReadUntilAsync(Stream stream, Func<string, bool> done)
	{
		StringBuilder text = new();
		byte[] buffer = new byte[4096];

		while (!done(text.ToString()))
		{
			int read;

			try
			{
				read = await stream.ReadAsync(buffer, Token);
			}
			catch (OperationCanceledException exception)
			{
				// What had arrived tells a program that never wrote from one that stopped part way.
				throw new TimeoutException($"Time ran out waiting for the output, after: '{text}'", exception);
			}

			Assert.True(read > 0, $"The output ended after: {text}");
			text.Append(Encoding.UTF8.GetString(buffer, 0, read));
		}

		return text.ToString();
	}

	private async Task<int> ReadProcessIdAsync(Stream stream)
	{
		string text = await ReadUntilAsync(stream, static text => ProcessIdLine().IsMatch(text));

		return int.Parse(ProcessIdLine().Match(text).Groups[1].Value, CultureInfo.InvariantCulture);
	}

	private async Task UntilAsync(Func<bool> condition)
	{
		while (!condition())
		{
			await Task.Delay(20, Token);
		}
	}

	private Task UntilGoneAsync(int process) => UntilAsync(() => !IsRunning(process));

	private static bool IsRunning(int process)
	{
		try
		{
			using Process found = Process.GetProcessById(process);

			return !found.HasExited;
		}
		catch (ArgumentException)
		{
			return false;
		}
	}

	private static TimeSpan ProcessorTime(int process)
	{
		using Process found = Process.GetProcessById(process);

		return found.TotalProcessorTime;
	}

	private static void Kill(int process)
	{
		if (IsRunning(process))
		{
			using Process found = Process.GetProcessById(process);
			found.Kill();
		}
	}

	[GeneratedRegex(@"pid=(\d+)\r?\n")]
	private static partial Regex ProcessIdLine();

	private sealed class AgentAddress : ISshSessionEnvironmentSource
	{
		public ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string> { ["SSH_AUTH_SOCK"] = "extension-address" });
	}
}
