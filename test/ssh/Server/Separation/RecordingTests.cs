// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.TestKit;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>Recording and output observers of a separated server, which work on the bytes its own process moves.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordingTests
{
	private const string SECRET = "correct-horse-battery";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-OPERATIONS-001: a separated server records a session, and not what is typed without echo.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host and the client own them.")]
	[Fact]
	[Trait("Case", "TC-OPERATIONS-001")]
	public async Task SeparatedShell_PasswordTypedWithEchoOff_IsNotRecorded()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		Recorder recorder = new();
		SessionHandlers handlers = new();
		await using ServerHost host = await HandlerHost.StartAsync(Token, handlers, configure: builder =>
		{
			SeparatedTestServers.Separate(builder.Services);
			builder.ConfigureObservability(observability => observability.UseSessionRecorder(ServerHost.OWNER, recorder));
		});
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.True(handlers.Started.TryPeek(out ProgramDouble? program));
		bool echoes = true;
		program.Session.ReportEcho(() => Volatile.Read(ref echoes));
		ISshChannel served = program.Session.Channel;

		await TypeAsync(channel, served, "before");
		Volatile.Write(ref echoes, false);
		await served.Stream.WriteAsync("Password: "u8.ToArray(), Token);
		await ExpectAsync(channel.Stream, "Password: ");
		await TypeAsync(channel, served, SECRET);
		Volatile.Write(ref echoes, true);
		await TypeAsync(channel, served, "after");
		program.End(new SshSessionExit { ExitStatus = 0 });
		await channel.Stream.CopyToAsync(Stream.Null, Token);
		await recorder.Completed.WaitAsync(Token);

		Assert.Equal("beforeafter", recorder.Input);
		Assert.Equal("Password: ", recorder.Output);
		// The server's process has no connection of its own that says more than the network process reports.
		Assert.Equal(ClientPeer.USER, recorder.User);
	}

	/// <summary>TC-OPERATIONS-002: an observer in the server's process sees the output of a separated session.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host and the client own them.")]
	[Fact]
	[Trait("Case", "TC-OPERATIONS-002")]
	public async Task SeparatedShell_OutputObserver_SeesTheOutput()
	{
		if (!OperatingSystem.IsLinux())
		{
			Assert.Skip("Linux only.");
			return;
		}

		SessionHandlers handlers = new();
		await using ServerHost host = await HandlerHost.StartAsync(Token, handlers, configure: builder => SeparatedTestServers.Separate(builder.Services));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.True(handlers.Started.TryPeek(out ProgramDouble? program));
		Observer observer = new();
		ISshServerSessionOutput output = (ISshServerSessionOutput)host.Connections;
		using IDisposable? observation = output.Observe(Assert.Single(host.Connections.List()).ConnectionId, observer, default);
		Assert.NotNull(observation);

		await program.Session.Channel.Stream.WriteAsync("watched"u8.ToArray(), Token);
		await ExpectAsync(channel.Stream, "watched");

		Assert.Equal("watched", observer.Output);
		program.End(new SshSessionExit { ExitStatus = 0 });
	}

	// What the client types reaches the program, which is when it is recorded.
	private static async Task TypeAsync(ISshChannel client, ISshChannel served, string text)
	{
		await client.Stream.WriteAsync(Encoding.UTF8.GetBytes(text), Token);
		await ExpectAsync(served.Stream, text);
	}

	private static async Task ExpectAsync(Stream stream, string text)
	{
		byte[] read = new byte[Encoding.UTF8.GetByteCount(text)];
		await stream.ReadExactlyAsync(read, Token);
		Assert.Equal(text, Encoding.UTF8.GetString(read));
	}

	private sealed class Observer : ISshSessionOutputObserver
	{
		private readonly ConcurrentQueue<byte[]> _seen = new();

		public string Output => string.Concat(_seen.Select(Encoding.UTF8.GetString));

		public void OnOutput(ReadOnlySpan<byte> data) => _seen.Enqueue(data.ToArray());

		public void OnEnded()
		{
		}
	}

	private sealed class Recorder : ISshSessionRecorder, ISshSessionRecording
	{
		private readonly ConcurrentQueue<byte[]> _input = new();
		private readonly ConcurrentQueue<byte[]> _output = new();
		private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public string Input => string.Concat(_input.Select(Encoding.UTF8.GetString));

		public string Output => string.Concat(_output.Select(Encoding.UTF8.GetString));

		public string? User { get; private set; }

		public Task Completed => _completed.Task;

		public bool RecordsInput => true;

		public bool RecordsUnechoedInput => false;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default)
		{
			User = context.UserName;

			return ValueTask.FromResult<ISshSessionRecording?>(this);
		}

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
