// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Features;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Builds the requests, options and factories of the scenarios and reads from a transport the way the session engine does.
/// </summary>
internal static class SshHarness
{
	/// <summary>Gets the SSH client of the default credential domain, which the factories of the tests share.</summary>
	/// <value>A client with the algorithms of the package as shipped.</value>
	internal static SshClientStack Stack { get; } = CreateStack();

	/// <summary>Builds an SSH client the way the registration of the protocol does.</summary>
	/// <param name="configure">Adds to the client, or <see langword="null"/>.</param>
	/// <returns>The services of the client.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client lives as long as the test process.")]
	internal static SshClientStack CreateStack(Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = SshClientStack.Register(services, domain: null);
		configure?.Invoke(builder);
		return SshClientStack.Resolve(services.BuildServiceProvider(), domain: null);
	}

	/// <summary>Creates strict options that pin one endpoint.</summary>
	/// <param name="host">The host of the endpoint.</param>
	/// <param name="port">The port of the endpoint.</param>
	/// <param name="fingerprint">The fingerprint to pin: unpadded base64 SHA-256, or several separated by commas.</param>
	/// <returns>The options.</returns>
	internal static SshOptions Pinned(string host, int port, string fingerprint)
	{
		SshOptions options = new();
		options.HostKeyFingerprints[HostKeyPins.EndpointKey(host, port)] = fingerprint;
		return options;
	}

	/// <summary>Creates strict options that pin the host key of an in-process server.</summary>
	/// <param name="server">The server.</param>
	/// <returns>The options.</returns>
	internal static SshOptions Pinned(CarrierServer server) => Pinned(CarrierServer.HOST, server.Port, server.FingerprintSha256);

	/// <summary>Creates a request; the defaults are a password login of the default user with generous timeouts.</summary>
	/// <param name="host">The device host.</param>
	/// <param name="port">The device port.</param>
	/// <param name="username">The user name, or <see langword="null"/> for none.</param>
	/// <param name="password">The password, or <see langword="null"/> for none.</param>
	/// <param name="privateKey">The private key text, or <see langword="null"/> for none.</param>
	/// <param name="passphrase">The passphrase of the private key, or <see langword="null"/> for none.</param>
	/// <param name="connectionTimeout">The connection timeout; <see langword="null"/> for 20 seconds.</param>
	/// <param name="closeTimeout">The close limit; <see langword="null"/> for 10 seconds.</param>
	/// <param name="maxBufferedOutputLength">The limit on text that waits to be read; <see langword="null"/> for the default.</param>
	/// <param name="onAbandoned">The callback for an abandoned close, or <see langword="null"/>.</param>
	/// <param name="logger">The logger, or <see langword="null"/>.</param>
	/// <param name="encoding">The text encoding of the connection; <see langword="null"/> for UTF-8.</param>
	/// <param name="time">The clock of the connection; <see langword="null"/> for the system clock.</param>
	/// <param name="privateKeyPath">The private key file, or <see langword="null"/> for none.</param>
	/// <param name="openShell">Whether the connect opens the interactive shell.</param>
	/// <returns>The request.</returns>
	internal static DeviceTransportRequest Request(
		string host,
		int port,
		string? username = CarrierServerOptions.DEFAULT_USER,
		string? password = CarrierServerOptions.DEFAULT_PASSWORD,
		string? privateKey = null,
		string? passphrase = null,
		TimeSpan? connectionTimeout = null,
		TimeSpan? closeTimeout = null,
		int? maxBufferedOutputLength = null,
		Action<string>? onAbandoned = null,
		ILogger? logger = null,
		Encoding? encoding = null,
		TimeProvider? time = null,
		string? privateKeyPath = null,
		bool openShell = true) =>
		new()
		{
			Host = host,
			Port = port,
			DeviceType = "linux",
			Username = username,
			Password = password,
			PrivateKey = privateKey,
			PrivateKeyPassphrase = passphrase,
			PrivateKeyPath = privateKeyPath,
			OpenShell = openShell,
			ConnectionTimeout = connectionTimeout ?? TimeSpan.FromSeconds(20),
			SessionCloseTimeout = closeTimeout ?? TimeSpan.FromSeconds(10),
			MaxBufferedOutputLength = maxBufferedOutputLength ?? new NetTillerOptions().MaxBufferedOutputLength,
			OnSessionCloseAbandoned = onAbandoned,
			Logger = logger,
			Encoding = encoding ?? Encoding.UTF8,
			TimeProvider = time ?? TimeProvider.System,
		};

	/// <summary>Creates a request for a password login to an in-process server.</summary>
	/// <param name="server">The server.</param>
	/// <param name="maxBufferedOutputLength">The limit on text that waits to be read; <see langword="null"/> for the default.</param>
	/// <param name="onAbandoned">The callback for an abandoned close, or <see langword="null"/>.</param>
	/// <param name="closeTimeout">The close limit; <see langword="null"/> for 10 seconds.</param>
	/// <returns>The request.</returns>
	internal static DeviceTransportRequest Request(CarrierServer server, int? maxBufferedOutputLength = null, Action<string>? onAbandoned = null, TimeSpan? closeTimeout = null) =>
		Request(CarrierServer.HOST, server.Port, maxBufferedOutputLength: maxBufferedOutputLength, onAbandoned: onAbandoned, closeTimeout: closeTimeout);

	/// <summary>Creates a factory over fixed options.</summary>
	/// <param name="options">The options.</param>
	/// <returns>The factory.</returns>
	internal static SshTransportFactory Factory(SshOptions options) => new(() => options, Stack);

	/// <summary>Connects to an in-process server with a password and a pinned host key.</summary>
	/// <param name="server">The server.</param>
	/// <param name="cancellationToken">A token that abandons the connect.</param>
	/// <param name="configure">Adjusts the options before the connect; <see langword="null"/> for none.</param>
	/// <param name="encoding">The text encoding of the connection; <see langword="null"/> for UTF-8.</param>
	/// <returns>The open shell transport.</returns>
	internal static async Task<SshShellTransport> ConnectAsync(CarrierServer server, CancellationToken cancellationToken, Action<SshOptions>? configure = null, Encoding? encoding = null)
	{
		SshOptions options = Pinned(server);
		configure?.Invoke(options);
		IDeviceTransport transport = await Factory(options).CreateAsync(Request(CarrierServer.HOST, server.Port, encoding: encoding), cancellationToken);
		return (SshShellTransport)transport;
	}

	/// <summary>Reads from a transport until the text received so far contains a marker.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="marker">The text to wait for.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>Everything received so far, up to the end of the read that completed the marker.</returns>
	/// <exception cref="TimeoutException">The marker did not arrive in time.</exception>
	/// <remarks>Only the new text and the overlap with the old are searched, so the cost of a read does not grow with the size of the output: a slow test reader would otherwise be the thing that overflows the buffer of the transport.</remarks>
	internal static async Task<string> ReadUntilAsync(IDeviceTransport transport, string marker, TimeSpan timeout, CancellationToken cancellationToken)
	{
		StringBuilder received = new();
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		try
		{
			while (true)
			{
				if (Append(transport.ReadAvailable(), received, marker))
				{
					return received.ToString();
				}

				if (!await transport.WaitForDataAsync(timeout, deadline.Token))
				{
					return Append(transport.ReadAvailable(), received, marker)
						? received.ToString()
						: throw new TimeoutException($"The transport closed before '{marker}' arrived. Received: {Truncate(received.ToString())}");
				}
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"'{marker}' did not arrive within {timeout.TotalSeconds:0.#} s. Received: {Truncate(received.ToString())}");
		}
	}

	/// <summary>Waits a bounded time for a task, such as the reader or the teardown of a connection.</summary>
	/// <param name="task">The task.</param>
	/// <param name="limit">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the task ended in time.</returns>
	internal static async Task<bool> EndsWithinAsync(Task task, TimeSpan limit, CancellationToken cancellationToken) =>
		await Task.WhenAny(task, Task.Delay(limit, cancellationToken)) == task;

	private static bool Append(string chunk, StringBuilder received, string marker)
	{
		if (chunk.Length > 0)
		{
			_ = received.Append(chunk);
		}

		if (marker.Length == 0)
		{
			return true;
		}

		int start = Math.Max(0, received.Length - chunk.Length - (marker.Length - 1));
		return chunk.Length > 0 && received.ToString(start, received.Length - start).Contains(marker, StringComparison.Ordinal);
	}

	private static string Truncate(string text) => text.Length <= 200 ? text : string.Concat(text.AsSpan(0, 200), "...");
}
