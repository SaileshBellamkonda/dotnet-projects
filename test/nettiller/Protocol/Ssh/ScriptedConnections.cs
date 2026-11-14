// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Opens connections of the SSH transport to a <see cref="ScriptedSshServer"/>: the account and the pinned host key of the server, and the reading of a transport to its end.
/// </summary>
internal static class ScriptedConnections
{
	/// <summary>Creates strict options that pin the host key of a scripted server.</summary>
	/// <param name="server">The server.</param>
	/// <returns>The options.</returns>
	internal static SshOptions Pinned(ScriptedSshServer server)
	{
		ArgumentNullException.ThrowIfNull(server);

		return SshHarness.Pinned(ScriptedSshServer.Host, server.Port, ScriptedSshServer.HostKeyFingerprintSha256);
	}

	/// <summary>Creates the request of a password login to a scripted server.</summary>
	/// <param name="server">The server.</param>
	/// <param name="maxBufferedOutputLength">The limit on text that waits to be read; <see langword="null"/> for the default.</param>
	/// <param name="onAbandoned">The callback for an abandoned close, or <see langword="null"/>.</param>
	/// <param name="closeTimeout">The close limit; <see langword="null"/> for 10 seconds.</param>
	/// <param name="encoding">The text encoding of the connection; <see langword="null"/> for UTF-8.</param>
	/// <returns>The request.</returns>
	internal static DeviceTransportRequest Request(ScriptedSshServer server, int? maxBufferedOutputLength = null, Action<string>? onAbandoned = null, TimeSpan? closeTimeout = null, Encoding? encoding = null)
	{
		ArgumentNullException.ThrowIfNull(server);

		return SshHarness.Request(
			ScriptedSshServer.Host,
			server.Port,
			ScriptedCredentials.USER,
			ScriptedCredentials.PASSWORD,
			closeTimeout: closeTimeout,
			maxBufferedOutputLength: maxBufferedOutputLength,
			onAbandoned: onAbandoned,
			encoding: encoding);
	}

	/// <summary>Connects to a scripted server with its account and a pinned host key and opens the interactive shell.</summary>
	/// <param name="server">The server.</param>
	/// <param name="cancellationToken">A token that abandons the connect.</param>
	/// <param name="configure">Adjusts the options before the connect; <see langword="null"/> for none.</param>
	/// <param name="request">The request; <see langword="null"/> for the default request of the server.</param>
	/// <returns>The open shell transport.</returns>
	internal static async Task<SshShellTransport> ConnectAsync(ScriptedSshServer server, CancellationToken cancellationToken, Action<SshOptions>? configure = null, DeviceTransportRequest? request = null)
	{
		ArgumentNullException.ThrowIfNull(server);

		SshOptions options = Pinned(server);
		configure?.Invoke(options);
		IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(request ?? Request(server), cancellationToken);
		return (SshShellTransport)transport;
	}

	/// <summary>
	/// Connects a plain client of the SSH library (no NetTiller code in between) to a scripted server and returns the text of the failure the library reports: the control that shows what the library is told
	/// by a server that injects a fault, so that a failure of NetTiller that does not repeat that text is not a fault that sent none.
	/// </summary>
	/// <param name="server">The server.</param>
	/// <param name="cancellationToken">A token that abandons the connect and the wait.</param>
	/// <returns>The message of the first connection failure the library reported, or an empty text when it reported none within the bound.</returns>
	internal static async Task<string> LibraryFailureTextAsync(ScriptedSshServer server, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(server);

		TaskCompletionSource<string> told = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using SshClient client = new(ScriptedSshServer.Host, server.Port, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD);
		client.ErrorOccurred += (_, error) => told.TrySetResult(error.Exception.Message);
		try
		{
			await client.ConnectAsync(cancellationToken);
		}
		catch (SshConnectionException failure)
		{
			_ = told.TrySetResult(failure.Message);
		}

		try
		{
			return await told.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
		}
		catch (TimeoutException)
		{
			return string.Empty;
		}
	}

	/// <summary>Reads a transport until it reports that nothing more will come, and returns everything it delivered.</summary>
	/// <param name="transport">The transport.</param>
	/// <param name="timeout">The longest time to wait for text at each step; a transport that goes silent without closing ends the read after it.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The text, in order.</returns>
	internal static async Task<string> ReadToEndAsync(IDeviceTransport transport, TimeSpan timeout, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(transport);

		StringBuilder received = new();
		do
		{
			_ = received.Append(transport.ReadAvailable());
		}
		while (await transport.WaitForDataAsync(timeout, cancellationToken));

		_ = received.Append(transport.ReadAvailable());
		return received.ToString();
	}
}
