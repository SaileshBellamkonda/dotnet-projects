// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>The recording of a session whose program runs as the account, and what that process says of its echo.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(nameof(KeyHomes))]
public sealed class RecordingTests
{
	private const string SECRET = "correct-horse-battery";

	/// <summary>TC-OPERATIONS-003: what is typed while the account's terminal does not echo is not recorded.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-OPERATIONS-003")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server completes the recording and owns the client.")]
	public async Task Recording_TerminalWithEchoOff_LeavesTheAnswerOut()
	{
		KeyHomes.SkipUnlessContainer();
		CancellationToken token = TestContext.Current.CancellationToken;
		Recorder recorder = new();
		await using LoginServer server = await LoginServer.StartAsync(more: builder =>
		{
			_ = builder.UseTerminalHandler("test");
			builder.ConfigureObservability(observability => observability.UseSessionRecorder("test", recorder));
		});
		ISshConnection connection = await UserSessions.LoginAsync(server);
		ISshChannel channel = await connection.OpenChannelAsync("session", cancellationToken: token);
		SshSessionRequest terminal = new() { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0) } };
		await using ISshRemoteProgram shell = await new SshSessionClient().StartShellAsync(channel, terminal, token);
		StringBuilder output = new();

		// The quotes keep the words out of the line that the terminal echoes.
		await TypeAsync(shell, "stty -echo; echo rea''dy; read answer; stty echo; echo do''ne\n");
		await UntilAsync(shell, output, "ready");
		await TypeAsync(shell, SECRET + "\n");
		await UntilAsync(shell, output, "done");
		(_, _, SshSessionExit exit) = await UserSessions.FinishAsync(shell, "exit 0\n");
		await recorder.Completed.WaitAsync(token);

		Assert.Equal(0u, exit.ExitStatus);
		Assert.Contains("read answer", recorder.Input, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, recorder.Input, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, recorder.Output, StringComparison.Ordinal);
		Assert.Contains("done", recorder.Output, StringComparison.Ordinal);
	}

	private static async Task TypeAsync(ISshRemoteProgram program, string line)
	{
		await program.Channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(line), TestContext.Current.CancellationToken);
		await program.Channel.Stream.FlushAsync(TestContext.Current.CancellationToken);
	}

	private static async Task UntilAsync(ISshRemoteProgram program, StringBuilder seen, string text)
	{
		byte[] block = new byte[1024];

		while (!seen.ToString().Contains(text, StringComparison.Ordinal))
		{
			int read = await program.Channel.Stream.ReadAsync(block, TestContext.Current.CancellationToken)
				.AsTask().WaitAsync(TimeSpan.FromSeconds(60));
			Assert.NotEqual(0, read);
			_ = seen.Append(Encoding.UTF8.GetString(block, 0, read));
		}
	}

	private sealed class Recorder : ISshSessionRecorder, ISshSessionRecording
	{
		private readonly ConcurrentQueue<byte[]> _input = new();
		private readonly ConcurrentQueue<byte[]> _output = new();
		private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Input => string.Concat(_input.Select(Encoding.UTF8.GetString));

		public string Output => string.Concat(_output.Select(Encoding.UTF8.GetString));

		public Task Completed => _completed.Task;

		public bool RecordsInput => true;

		public bool RecordsUnechoedInput => false;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshSessionRecording?>(this);

		public ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			_output.Enqueue(data.ToArray());

			return ValueTask.CompletedTask;
		}

		public ValueTask WriteInputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			_input.Enqueue(data.ToArray());

			return ValueTask.CompletedTask;
		}

		public ValueTask WriteResizeAsync(uint columns, uint rows, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitStatusAsync(uint exitStatus, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask WriteExitSignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask DisposeAsync()
		{
			_ = _completed.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}
}
