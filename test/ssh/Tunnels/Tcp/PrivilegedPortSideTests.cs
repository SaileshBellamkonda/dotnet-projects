// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 section 7.1.

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>Whom a server lets listen on a privileged port is not the business of a client of its name.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PrivilegedPortSideTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PrivilegedPortSideTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-FWD-040")]
	public async Task GrantOfTheClient_DoesNotReachTheServerOfItsName(bool clientFirst)
	{
		static void Client(IServiceCollection services) => services.AddSshClient().ConfigureForwarding(static forwarding =>
			forwarding.AddTcpForwarding(ForwardingClient.OWNER, Grant));

		Assert.False(await ListensOnPort80Async(clientFirst ? Client : null, clientFirst ? null : Client));
	}

	[Fact]
	[Trait("Case", "TC-FWD-041")]
	public async Task GrantOfBothSides_ReachesTheServer() => Assert.True(await ListensOnPort80Async(
		before: static services => services.AddSsh().ConfigureForwarding(static forwarding =>
			forwarding.AddTcpForwarding(ForwardingClient.OWNER, Grant)),
		after: null));

	private static void Grant(SshTcpForwardingOptions options) => options.PrivilegedPortUsers.Add(ForwardingClient.USER);

	// The listener is a double, so the test needs no right to bind the port.
	private async Task<bool> ListensOnPort80Async(Action<IServiceCollection>? before, Action<IServiceCollection>? after)
	{
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.With(new RecordingListenerFactory()),
			configure: builder => after?.Invoke(builder.Services),
			before: before);
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		return (await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", 80), Token)).Succeeded;
	}
}
