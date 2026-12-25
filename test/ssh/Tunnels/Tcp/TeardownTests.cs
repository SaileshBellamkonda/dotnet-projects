// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>That the listeners of a server connection close with it, whatever fails while one of them is torn down.</summary>
/// <remarks>Specification: RFC 4254 section 7.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeardownTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TeardownTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task ListenerWhoseCancellationThrows_LeavesNoOtherListenerOpen()
	{
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(new ThrowingOnCancel()));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector, tcpForwarding: false);
		ISshConnection connection = await client.ConnectAsync(Token);
		int[] ports = [Sockets.FreePort(), Sockets.FreePort()];

		foreach (int port in ports)
		{
			Assert.True((await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", port), Token)).Succeeded);
		}

		await connection.DisposeAsync();

		foreach (int port in ports)
		{
			await UntilClosedAsync(port);
		}
	}

	public void Dispose() => _timeout.Dispose();

	private async Task UntilClosedAsync(int port)
	{
		while (await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}
	}

	/// <summary>A factory of TCP listeners that leave something on the accept's token that fails when it is cancelled.</summary>
	private sealed class ThrowingOnCancel : ISshForwardingListenerFactory
	{
		private readonly SshTcpForwardingListenerFactory _inner = new();

		public string ProtocolName => _inner.ProtocolName;

		public async ValueTask<ISshForwardingListener> ListenAsync(SshForwardingEndpoint binding, CancellationToken cancellationToken = default) =>
			new Listener(await _inner.ListenAsync(binding, cancellationToken));

		private sealed class Listener(ISshForwardingListener inner) : ISshForwardingListener
		{
			public SshForwardingEndpoint Binding => inner.Binding;

			public ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
			{
				_ = cancellationToken.Register(static () => throw new InvalidOperationException("The double fails."));

				return inner.AcceptAsync(cancellationToken);
			}

			public ValueTask DisposeAsync() => inner.DisposeAsync();
		}
	}
}
