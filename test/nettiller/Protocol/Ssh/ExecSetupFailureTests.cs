// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// An exec channel whose setup fails before the command is sent: the failure is the connection failure the channel provider documents, and the reserved slot is given back.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ExecSetupFailureTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task OpenExec_OnAClientThatWasDisconnected_IsAConnectionFailure_AndGivesTheSlotBack()
	{
		// Arrange
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await transport.Connection.Client.DisconnectAsync(cancellationToken: Ct);

		// A disconnect that the caller asked for raises nothing the transport reacts to. If the connection were closing by now, the provider would refuse the open before the exec setup ran and
		// this test would prove nothing.
		await Task.Delay(200, Ct);
		Assert.False(transport.Connection.IsClosing);
		int before = transport.Connection.OpenChannels;

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.Channels.OpenExecAsync("echo late", cancellationToken: Ct));

		// Assert
		Assert.Equal(before, transport.Connection.OpenChannels);
	}
}
