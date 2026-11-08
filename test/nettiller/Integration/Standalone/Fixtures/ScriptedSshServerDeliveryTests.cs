// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using Renci.SshNet;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1 fixture: the scripted SSH server keeps what a client sent even when the client disconnects at once, which is how every NetTiller session ends (the connection is closed client
/// first, without the channel close handshake). It also pins how the server classifies a lost connection (a client whose stream ends is counted, not recorded as an error of the server) and that a real failure of the server is still an error.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedSshServerDeliveryTests
{
	private const int TIMEOUT_MILLISECONDS = 60_000;

	// The failed device is reported by a pump that first waits the session-end grace of the server (2 s) on the thread pool, so on a loaded machine the case gets bounds of its own, nested: the wait for the error
	// (fifteen times the grace) ends inside the token limit, which ends inside the timeout of the case. A wait ends as soon as the effect is there, so a fast machine pays nothing.
	private const int DEVICE_FAILURE_TIMEOUT_MILLISECONDS = 120_000;

	private static readonly TimeSpan _deviceFailureLimit = TimeSpan.FromSeconds(100);

	private static readonly TimeSpan _deviceFailureErrorWait = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Verifies that the end of the last line of a client that disconnects right after it is recorded for the golden trace and reaches the simulated device, although FxSsh's own
	/// message loop is still busy with the previous message when the disconnect arrives (FxSsh drops the messages that are still queued when the session ends).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Server_WhenTheClientDisconnectsRightAfterItsLastLine_RecordsTheLineAndPlaysItToTheDevice()
	{
		// Arrange
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		using ScriptedSshServer server = DeviceScenarios.For("linux").StartServer();
		ScriptedSshServer.ReceivedLog log = server.StartRecording();
		using ManualResetEventSlim loopIsHeld = new(false);
		using ManualResetEventSlim release = new(false);

		// The handler runs on the message loop of FxSsh and holds it inside the first message, so that the second one is still queued when the client disconnects.
		server.ShellOpened = (channel, _) => channel.DataReceived += (_, _) =>
		{
			loopIsHeld.Set();
			Assert.True(release.Wait(TestTime.Soon), "The test did not release the message loop.");
		};

		using SshClient client = await ConnectAsync(server, limit.Token);
		using ShellStream shell = client.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
		Assert.NotNull(shell.Expect("$ ", TestTime.Soon));
		shell.Write("ex");
		await shell.FlushAsync(limit.Token);
		Assert.True(loopIsHeld.Wait(TestTime.Soon, limit.Token), "The server did not deliver the first message to the message loop.");

		// Act
		shell.Write("it\n");
		await shell.FlushAsync(limit.Token);
		client.Disconnect();
		bool idle = await server.WaitUntilIdleAsync(TestTime.Soon, limit.Token);

		// FxSsh raises Disconnected and then, on the same thread, cancels its message loop and drops what is queued; the delay lets that happen before the loop is released.
		await Task.Delay(TimeSpan.FromMilliseconds(250), limit.Token);
		release.Set();

		// Assert
		Assert.True(idle, "The server did not notice the disconnect.");
		ScriptedSshServer.ReceivedChannel channel = Assert.Single(log.Snapshot().Channels);
		Assert.Equal("exit\n", Encoding.UTF8.GetString(channel.Data.Span));
		ScriptedDevice device = Assert.Single(server.Devices);
		Assert.True(await Eventually.TrueAsync(() => device.LoggedOut, TestTime.Soon, limit.Token), "The device never saw the logout.");
	}

	/// <summary>
	/// Verifies that the answer of the simulated device to the last line of a client that is already gone is not recorded as a failure of the server: the client closes its connection
	/// client first and does not wait for that answer.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Server_WhenTheDeviceAnswersAfterTheClientDisconnected_RecordsNoError()
	{
		// Arrange
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		using ManualResetEventSlim lineIsStalled = new(false);
		using ManualResetEventSlim release = new(false);

		// The pump is held inside the predicate with the last line of the client, so that its answer (the echo of a stalled line) is sent after the session ended.
		ScriptedServerOptions options = new()
		{
			Stall = line =>
			{
				if (!line.StartsWith("exit", StringComparison.Ordinal))
				{
					return false;
				}

				lineIsStalled.Set();
				Assert.True(release.Wait(TestTime.Soon), "The test did not release the pump.");
				return true;
			},
		};
		ScriptedSshServer server = DeviceScenarios.For("linux").StartServer(options);
		try
		{
			using SshClient client = await ConnectAsync(server, limit.Token);
			using ShellStream shell = client.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
			Assert.NotNull(shell.Expect("$ ", TestTime.Soon));
			shell.Write("exit\n");
			await shell.FlushAsync(limit.Token);
			Assert.True(lineIsStalled.Wait(TestTime.Soon, limit.Token), "The pump did not receive the line.");
			client.Disconnect();
			Assert.True(await server.WaitUntilIdleAsync(TestTime.Soon, limit.Token), "The server did not notice the disconnect.");

			// Act
			release.Set();
		}
		finally
		{
			// Disposing the server waits for the pump, so the errors are final afterwards.
			server.Dispose();
		}

		// Assert
		Assert.Equal(["exit"], server.StalledLines);
		Assert.Empty(server.Errors);
	}

	/// <summary>
	/// Verifies that disposing the server does not cut a connection whose client has already left but whose last bytes the session thread of the server has not read yet: the dispose
	/// waits for the session, so the last line is recorded.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Dispose_WhenTheSessionThreadHasNotReadTheLastLine_WaitsForItBeforeItStopsTheServer()
	{
		// Arrange
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		using ManualResetEventSlim sessionThreadIsHeld = new(false);
		using ManualResetEventSlim release = new(false);
		ScriptedSshServer server = DeviceScenarios.For("linux").StartServer();
		try
		{
			ScriptedSshServer.ReceivedLog log = server.StartRecording();

			// The subscriber runs on the session thread, after the recorder, and holds it inside the first message: the rest of the line and the disconnect stay unread in the socket.
			server.ShellOpened = (channel, tap) => tap.Subscribe(channel.ServerChannelId, _ =>
			{
				sessionThreadIsHeld.Set();
				Assert.True(release.Wait(TestTime.Soon), "The test did not release the session thread.");
			});

			using SshClient client = await ConnectAsync(server, limit.Token);
			using ShellStream shell = client.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
			Assert.NotNull(shell.Expect("$ ", TestTime.Soon));
			shell.Write("ex");
			await shell.FlushAsync(limit.Token);
			Assert.True(sessionThreadIsHeld.Wait(TestTime.Soon, limit.Token), "The server did not deliver the first message.");
			shell.Write("it\n");
			await shell.FlushAsync(limit.Token);
			client.Disconnect();

			// Act
			Task dispose = Task.Run(server.Dispose, limit.Token);
			Task first = await Task.WhenAny(dispose, Task.Delay(TimeSpan.FromMilliseconds(300), limit.Token));
			bool waited = !ReferenceEquals(first, dispose);
			release.Set();
			await dispose.WaitAsync(TestTime.Soon, limit.Token);

			// Assert
			Assert.True(waited, "Dispose did not wait for the session thread to read the rest of the line.");
			ScriptedSshServer.ReceivedChannel channel = Assert.Single(log.Snapshot().Channels);
			Assert.Equal("exit\n", Encoding.UTF8.GetString(channel.Data.Span));
		}
		finally
		{
			server.Dispose();
		}
	}

	/// <summary>
	/// Verifies that a client that closes its TCP stream under FxSsh, without the SSH disconnect, is not an error of the server: FxSsh reports it as a lost connection, which the server counts and does not record in its errors. This is the client
	/// that leaves inside the window in which the message loop of FxSsh has not read the SSH disconnect (or never gets one).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Server_WhenTheClientEndsItsTcpStreamWithoutAnSshDisconnect_CountsALostConnectionAndRecordsNoError()
	{
		// Arrange
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken);
		using ScriptedSshServer server = DeviceScenarios.For("linux").StartServer();
		using Relay relay = new(server.Port);
		using SshClient client = await ConnectAsync(server, limit.Token, relay.Port);
		using ShellStream shell = client.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
		Assert.NotNull(shell.Expect("$ ", TestTime.Soon));

		// Act: the stream of the client ends at the TCP level while the SSH session is open.
		await relay.EndStreamToTheServerAsync(limit.Token);
		bool idle = await server.WaitUntilIdleAsync(TestTime.Soon, limit.Token);
		bool reported = await Eventually.TrueAsync(() => server.LostConnections > 0 || server.Errors.Count > 0, TestTime.Soon, limit.Token);

		// Assert
		Assert.True(idle, "The server did not notice that the client was gone.");
		Assert.True(reported, "FxSsh reported neither a lost connection nor an error for a client whose stream ended.");
		Assert.Empty(server.Errors);
		Assert.True(server.LostConnections >= 1, "The server did not count the lost connection (FxSsh may raise it more than once).");
	}

	/// <summary>
	/// Verifies that a real failure of the server is still an error: a device that fails while its client is connected (the stall predicate stands for a command of a lab that throws on the pump of the shell) is recorded in the errors of the server and
	/// is not taken for a client that left.
	/// </summary>
	[Fact(Timeout = DEVICE_FAILURE_TIMEOUT_MILLISECONDS)]
	public async Task Server_WhenTheDeviceFailsWhileTheClientIsConnected_RecordsTheErrorAndNoLostConnection()
	{
		// Arrange
		using CancellationTokenSource limit = TestTime.Bound(TestContext.Current.CancellationToken, _deviceFailureLimit);
		ScriptedServerOptions options = new() { Stall = static _ => throw new InvalidOperationException("The lab failed on a command.") };
		using ScriptedSshServer server = DeviceScenarios.For("linux").StartServer(options);

		// Each step is timed and written to the test output, so a run that fails or passes slowly under load says which wait was slow.
		StepTimings timings = new();
		using SshClient client = await timings.RunAsync("connect", () => ConnectAsync(server, limit.Token));
		using ShellStream shell = client.CreateShellStream("xterm", 80, 24, 0, 0, 1024);
		string? prompt = timings.Run("prompt", () => shell.Expect("$ ", TestTime.Soon));
		Assert.True(prompt is not null, $"The shell showed no prompt within {TestTime.Soon.TotalSeconds:F0} s. Steps: {timings.Summary}.");

		// Act
		shell.Write("hostname\n");
		await timings.RunAsync("flush", () => shell.FlushAsync(limit.Token));
		bool recorded = await timings.RunAsync("error wait", () => Eventually.TrueAsync(() => server.Errors.Count > 0, _deviceFailureErrorWait, limit.Token));

		// Assert
		Assert.True(recorded, $"The server recorded no error for a device that failed within {_deviceFailureErrorWait.TotalSeconds:F0} s. Steps: {timings.Summary}.");
		Assert.Contains("Shell pump failed: InvalidOperationException: The lab failed on a command.", Assert.Single(server.Errors), StringComparison.Ordinal);
		Assert.Equal(0, server.LostConnections);
	}

	/// <summary>
	/// Verifies which exceptions of FxSsh are a client that left: only the loss of the connection (the reason <c>ConnectionLost</c>), whatever the text, and no other reason and no other kind of exception.
	/// </summary>
	[Fact]
	public void IsClientLeaving_ForEachKindOfException_IsTrueOnlyForTheLossOfTheConnection()
	{
		// Arrange
		FxSsh.SshConnectionException lost = new("Connection lost", FxSsh.DisconnectReason.ConnectionLost);
		FxSsh.SshConnectionException lostWithOtherText = new("The peer is gone.", FxSsh.DisconnectReason.ConnectionLost);
		FxSsh.SshConnectionException byApplication = new("Connection lost", FxSsh.DisconnectReason.ByApplication);
		FxSsh.SshConnectionException withoutReason = new("Connection lost");
		IOException io = new("Connection lost");
		Exception[] exceptions = [lost, lostWithOtherText, byApplication, withoutReason, io];

		// Act
		bool[] verdicts = [.. exceptions.Select(ScriptedSshServer.IsClientLeaving)];

		// Assert
		Assert.Equal([true, true, false, false, false], verdicts);
	}

	private static async Task<SshClient> ConnectAsync(ScriptedSshServer server, CancellationToken cancellationToken, int? port = null)
	{
		SshClient client = new(new ConnectionInfo(ScriptedSshServer.Host, port ?? server.Port, ScriptedCredentials.USER, new PasswordAuthenticationMethod(ScriptedCredentials.USER, ScriptedCredentials.PASSWORD)));
		client.HostKeyReceived += (_, e) => e.CanTrust = true;
		await client.ConnectAsync(cancellationToken);
		return client;
	}

	/// <summary>Times the steps of a test with a <see cref="Stopwatch"/>, writes one line per step to the test output (also for a step that throws) and sums them up for an assertion message.</summary>
	private sealed class StepTimings
	{
		private readonly List<string> _steps = [];

		/// <summary>Gets the steps that ran so far with the time each took, as one line of text.</summary>
		/// <value>The steps in order, such as <c>connect 0.12 s, prompt 0.30 s</c>; <c>none</c> before the first.</value>
		public string Summary => _steps.Count == 0 ? "none" : string.Join(", ", _steps);

		public T Run<T>(string step, Func<T> action)
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			bool completed = false;
			try
			{
				T result = action();
				completed = true;
				return result;
			}
			finally
			{
				Record(step, stopwatch, completed);
			}
		}

		public async Task<T> RunAsync<T>(string step, Func<Task<T>> action)
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			bool completed = false;
			try
			{
				T result = await action().ConfigureAwait(true);
				completed = true;
				return result;
			}
			finally
			{
				Record(step, stopwatch, completed);
			}
		}

		public async Task RunAsync(string step, Func<Task> action) => _ = await RunAsync(step, async () =>
		{
			await action().ConfigureAwait(true);
			return true;
		}).ConfigureAwait(true);

		private void Record(string step, Stopwatch stopwatch, bool completed)
		{
			string line = $"{step} {stopwatch.Elapsed.TotalSeconds:F3} s{(completed ? string.Empty : " (did not complete)")}";
			_steps.Add(line);
			TestContext.Current.TestOutputHelper?.WriteLine("Step: " + line);
		}
	}

	/// <summary>A TCP relay between a client and the server that can end the stream to the server on its own, with a plain close (a FIN, no SSH disconnect), the way a client that closes inside the window does.</summary>
	private sealed class Relay : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly CancellationTokenSource _stop = new();

		private readonly TaskCompletionSource<TcpClient> _toServer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly ConcurrentQueue<TcpClient> _sockets = new();

		internal Relay(int serverPort)
		{
			_listener.Start();
			_ = Task.Run(() => RunAsync(serverPort), CancellationToken.None);
		}

		/// <summary>Gets the port the client connects to.</summary>
		/// <value>An ephemeral loopback port.</value>
		internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

		/// <summary>Ends the stream from the client to the server (the server reads the end of the stream), and leaves the other direction and the sockets open.</summary>
		/// <param name="cancellationToken">A token that aborts the wait for the connection.</param>
		/// <returns>A task that completes when the stream has ended.</returns>
		internal async Task EndStreamToTheServerAsync(CancellationToken cancellationToken)
		{
			TcpClient toServer = await _toServer.Task.WaitAsync(cancellationToken);
			toServer.Client.Shutdown(SocketShutdown.Send);
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			_stop.Cancel();
			_listener.Dispose();
			while (_sockets.TryDequeue(out TcpClient? socket))
			{
				socket.Dispose();
			}

			_stop.Dispose();
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A relay that is stopped ends its work whatever the socket throws.")]
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Every socket is queued the moment it exists and is disposed by Dispose.")]
		private async Task RunAsync(int serverPort)
		{
			try
			{
				TcpClient fromClient = await _listener.AcceptTcpClientAsync(_stop.Token);
				TcpClient toServer = new();
				_sockets.Enqueue(fromClient);
				_sockets.Enqueue(toServer);
				await toServer.ConnectAsync(IPAddress.Loopback, serverPort, _stop.Token);
				_toServer.SetResult(toServer);
				_ = Task.Run(() => CopyAsync(fromClient, toServer), CancellationToken.None);
				_ = Task.Run(() => CopyAsync(toServer, fromClient), CancellationToken.None);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = _toServer.TrySetException(ex);
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A relay that is stopped ends its work whatever the socket throws.")]
		private async Task CopyAsync(TcpClient from, TcpClient to)
		{
			try
			{
				await from.GetStream().CopyToAsync(to.GetStream(), _stop.Token);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}
	}
}
