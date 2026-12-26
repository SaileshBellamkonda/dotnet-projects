// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>What the telemetry of a forwarding says.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[Collection(TelemetryGroup.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingTelemetryTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingTelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-FWD-001")]
	public async Task Forwarding_IsTracedAndMeasuredWithoutNamingAnyone()
	{
		using ForwardingTelemetry telemetry = new();
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await Sockets.AssertEchoAsync(local.GetStream(), Token);

		Assert.Contains("ssh.forwarding.connect", telemetry.Spans);
		Assert.Contains("ssh.forwarding.connections", telemetry.Instruments);
		Assert.Contains("ssh.forwarding.attempts", telemetry.Instruments);
		Assert.All(telemetry.Values, static value => Assert.True(value is "tcp" or "target" or "listener" || value.StartsWith("System.", StringComparison.Ordinal), value));
	}

	public void Dispose() => _timeout.Dispose();
}
