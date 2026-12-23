// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Recording.Doubles;

/// <summary>A client made from the protocol library alone, logged in and able to open shells with a terminal.</summary>
internal sealed class ShellClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshTransport _transport;
	private readonly SshConnection _connection;

	private ShellClient(ServiceProvider provider, SshTransport transport, SshConnection connection)
	{
		_provider = provider;
		_transport = transport;
		_connection = connection;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns and disposes them.")]
	public static async Task<ShellClient> LoginAsync(ISshCarrier carrier, CancellationToken cancellationToken, string user = "alice", ILogger? logger = null)
	{
		ServiceCollection services = new();
		services.AddSsh();
		ServiceProvider provider = services.BuildServiceProvider();
		SshClientTransportOptions options = new()
		{
			Registry = provider.GetRequiredService<ISshRegistry>(),
			HostName = "server.example",
			HostKeyVerifier = new TrustingVerifier(),
			Logger = logger,
		};
		SshTransport transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken);
		await transport.RequestServiceAsync("ssh-userauth", cancellationToken);
		SshAuthenticationRequest request = new()
		{
			UserName = user,
			ServiceName = "ssh-connection",
			MethodName = "password",
			MethodFields = new PeerDataWriter().WriteBoolean(false).WriteString(RecordedServer.PASSWORD).ToArray(),
		};
		await transport.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken);
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, (await transport.ReceiveAsync(cancellationToken)).Number);
		SshConnection connection = SshConnection.Start(transport, new SshConnectionOptions { UserName = user, Limits = new SshLimits() });

		return new ShellClient(provider, transport, connection);
	}

	/// <summary>Opens a shell with a terminal of 80 by 24 and returns its channel and whether the server started it.</summary>
	public async Task<(ISshChannel Channel, bool Started)> ShellAsync(CancellationToken cancellationToken)
	{
		ISshChannel channel = await _connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		_ = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
		await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24) }), cancellationToken);

		return (channel, await channel.SendRequestAsync(SshSessionRequests.Shell(), cancellationToken));
	}

	/// <summary>Runs a command without a terminal and returns its channel and whether the server started it.</summary>
	public async Task<(ISshChannel Channel, bool Started)> ExecuteAsync(string command, CancellationToken cancellationToken)
	{
		ISshChannel channel = await _connection.OpenChannelAsync("session", cancellationToken: cancellationToken);

		return (channel, await channel.SendRequestAsync(SshSessionRequests.Command(command), cancellationToken));
	}

	public async ValueTask DisposeAsync()
	{
		await _connection.DisposeAsync();
		await _transport.DisposeAsync();
		await _provider.DisposeAsync();
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}
}
