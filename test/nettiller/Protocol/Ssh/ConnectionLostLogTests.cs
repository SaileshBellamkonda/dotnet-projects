// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Models;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The log entry for a connection that failed after it was established: it names the type of the failure, once, and carries nothing of the message of the failure, which can hold text the device sent; a connection that is closed on purpose, or that the device
/// closed in an orderly way, logs nothing of the kind.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ConnectionLostLogTests
{
	private const int CONNECTION_LOST = 1106;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task DroppedConnection_WithAShell_LogsTheTypeOfTheFailure_Once()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		using DroppableProxy proxy = new(server.Port);
		CapturingLogger logger = new();
		SshOptions options = SshHarness.Pinned(CarrierServer.HOST, proxy.Port, server.FingerprintSha256);
		await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(options).CreateAsync(SshHarness.Request(CarrierServer.HOST, proxy.Port, logger: logger), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		// Act
		proxy.Drop();
		Assert.True(await StreamReading.PollAsync(() => logger.Entries(CONNECTION_LOST).Count > 0, TimeSpan.FromSeconds(10), Ct), "The loss of the connection was not logged.");
		await transport.DisposeAsync();

		// Assert
		AssertLoggedOnce(logger, proxy.Port);
	}

	[Fact]
	public async Task DroppedConnection_WithoutAShell_LogsTheTypeOfTheFailure_Once()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		using DroppableProxy proxy = new(server.Port);
		CapturingLogger logger = new();
		DeviceTransportRequest request = new()
		{
			Host = CarrierServer.HOST,
			Port = proxy.Port,
			DeviceType = "linux",
			Username = CarrierServerOptions.DEFAULT_USER,
			Password = CarrierServerOptions.DEFAULT_PASSWORD,
			ConnectionTimeout = TimeSpan.FromSeconds(20),
			SessionCloseTimeout = TimeSpan.FromSeconds(10),
			OpenShell = false,
			Logger = logger,
		};
		SshOptions options = SshHarness.Pinned(CarrierServer.HOST, proxy.Port, server.FingerprintSha256);
		await using SshChannelOnlyTransport transport = (SshChannelOnlyTransport)await SshHarness.Factory(options).CreateAsync(request, Ct);

		// Act
		proxy.Drop();
		Assert.True(await StreamReading.PollAsync(() => logger.Entries(CONNECTION_LOST).Count > 0, TimeSpan.FromSeconds(10), Ct), "The loss of the connection was not logged.");
		await transport.DisposeAsync();

		// Assert
		AssertLoggedOnce(logger, proxy.Port);
	}

	[Fact]
	public async Task ServerDisconnect_InAnOrderlyWay_LogsNoLoss()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		CapturingLogger logger = new();
		await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(CarrierServer.HOST, server.Port, logger: logger), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		// Act
		Assert.Equal(1, server.DisconnectAll());
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		await transport.DisposeAsync();

		// Assert
		Assert.Empty(logger.Entries(CONNECTION_LOST));
	}

	[Fact]
	public async Task Dispose_OfAHealthyConnection_LogsNoLoss()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		CapturingLogger logger = new();
		SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(CarrierServer.HOST, server.Port, logger: logger), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		// Act
		await transport.DisposeAsync();
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(15), Ct));

		// Assert
		Assert.Empty(logger.Entries(CONNECTION_LOST));
	}

	[Fact]
	public async Task Logout_AtTheRequestOfTheUser_LogsNoLoss()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		CapturingLogger logger = new();
		await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(CarrierServer.HOST, server.Port, logger: logger), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		// Act
		await transport.WriteAsync("exit\n", Ct);
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), Ct));
		await transport.ReaderTask.WaitAsync(TimeSpan.FromSeconds(10), Ct);
		await transport.DisposeAsync();

		// Assert
		Assert.Empty(logger.Entries(CONNECTION_LOST));
	}

	[Fact]
	public async Task FailureWithDeviceTextInItsMessage_LogsTheTypeOfTheFailureOnly()
	{
		// Arrange
		const string DEVICE_TEXT = "device-says-password-is-hunter2";
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		CapturingLogger logger = new();
		await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(CarrierServer.HOST, server.Port, logger: logger), Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		// Act
		transport.Connection.Abort(new SshDisconnectedException(DEVICE_TEXT) { DisconnectReason = SshDisconnectReason.ProtocolError });
		await transport.DisposeAsync();

		// Assert
		CapturedEntry entry = Assert.Single(logger.Entries(CONNECTION_LOST));
		Assert.Equal(nameof(SshDisconnectedException), entry.Properties["Reason"]);
		Assert.All(
			logger.Entries(),
			static logged =>
			{
				Assert.DoesNotContain(DEVICE_TEXT, logged.Message, StringComparison.Ordinal);
				Assert.All(logged.Properties.Values, static value => Assert.DoesNotContain(DEVICE_TEXT, $"{value}", StringComparison.Ordinal));
				Assert.DoesNotContain(DEVICE_TEXT, $"{logged.Failure}", StringComparison.Ordinal);
			});
	}

	private static void AssertLoggedOnce(CapturingLogger logger, int port)
	{
		CapturedEntry entry = Assert.Single(logger.Entries(CONNECTION_LOST));
		string reason = Assert.IsType<string>(entry.Properties["Reason"]);
		Assert.Equal(LogLevel.Debug, entry.Level);
		Assert.EndsWith("Exception", reason, StringComparison.Ordinal);
		Assert.DoesNotContain(' ', reason);
		Assert.Equal($"The SSH connection to {CarrierServer.HOST}:{port} failed and is being closed. Reason={reason}.", entry.Message);
	}

	/// <summary>A TCP relay between the client and the server that can cut every connection at once without an SSH disconnect, the way a network failure does.</summary>
	private sealed class DroppableProxy : IDisposable
	{
		private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

		private readonly CancellationTokenSource _stop = new();

		private readonly ConcurrentQueue<TcpClient> _sockets = new();

		private readonly int _targetPort;

		internal DroppableProxy(int targetPort)
		{
			_targetPort = targetPort;
			_listener.Start();
			_ = Task.Run(AcceptAsync, CancellationToken.None);
		}

		/// <summary>Gets the port the client connects to.</summary>
		/// <value>An ephemeral port.</value>
		internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

		/// <summary>Cuts every connection with a reset.</summary>
		internal void Drop()
		{
			while (_sockets.TryDequeue(out TcpClient? socket))
			{
				socket.LingerState = new LingerOption(true, 0);
				socket.Dispose();
			}
		}

		/// <inheritdoc/>
		public void Dispose()
		{
			_stop.Cancel();
			_listener.Dispose();
			Drop();
			_stop.Dispose();
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A relay that is cut or stopped ends its work whatever the socket throws.")]
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Every socket is queued the moment it exists and is disposed by Drop.")]
		private async Task AcceptAsync()
		{
			try
			{
				while (!_stop.IsCancellationRequested)
				{
					TcpClient inbound = await _listener.AcceptTcpClientAsync(_stop.Token);
					TcpClient outbound = new();
					_sockets.Enqueue(inbound);
					_sockets.Enqueue(outbound);
					await outbound.ConnectAsync(IPAddress.Loopback, _targetPort, _stop.Token);
					_ = Task.Run(() => RelayAsync(inbound, outbound), CancellationToken.None);
					_ = Task.Run(() => RelayAsync(outbound, inbound), CancellationToken.None);
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A relay that is cut or stopped ends its work whatever the socket throws.")]
		private async Task RelayAsync(TcpClient from, TcpClient to)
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

	/// <summary>One entry of the log.</summary>
	private sealed record CapturedEntry(LogLevel Level, EventId Id, string Message, IReadOnlyDictionary<string, object?> Properties, Exception? Failure);

	/// <summary>A logger that keeps what was logged, with the named values of each message.</summary>
	private sealed class CapturingLogger : ILogger
	{
		private readonly ConcurrentQueue<CapturedEntry> _entries = new();

		/// <summary>Gets every entry.</summary>
		/// <returns>The entries, in order.</returns>
		internal IReadOnlyList<CapturedEntry> Entries() => [.. _entries];

		/// <summary>Gets the entries of one event.</summary>
		/// <param name="eventId">The event id.</param>
		/// <returns>The entries, in order.</returns>
		internal IReadOnlyList<CapturedEntry> Entries(int eventId) => [.. _entries.Where(entry => entry.Id.Id == eventId)];

		/// <inheritdoc/>
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		/// <inheritdoc/>
		public bool IsEnabled(LogLevel logLevel) => true;

		/// <inheritdoc/>
		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			ArgumentNullException.ThrowIfNull(formatter);

			Dictionary<string, object?> properties = [];
			if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
			{
				foreach (KeyValuePair<string, object?> pair in pairs)
				{
					properties[pair.Key] = pair.Value;
				}
			}

			_entries.Enqueue(new CapturedEntry(logLevel, eventId, formatter(state, exception), properties, exception));
		}
	}
}
