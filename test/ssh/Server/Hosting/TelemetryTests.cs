// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
[Trait("Category", "Pending")]
public sealed class TelemetryTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task Connection_WithACommand_IsReportedUnderTheServerName()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);

		await using (ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token))
		{
			await client.RunAsync("ok", Token);
			await client.Connection.DisconnectAsync(cancellationToken: Token);
		}

		await Waiting.UntilAsync(() => !telemetry.Activities.IsEmpty && !telemetry.Measurements.IsEmpty, Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-004")]
	public async Task Metrics_PeerSuppliedNames_AreNeverTagsAndUnknownOnesAreOther()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		IPEndPoint from = new(IPAddress.Parse("192.0.2.77"), 50077);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(from), Token);
		byte[] query = new PeerDataWriter().WriteBoolean(false).WriteString("made-up-algorithm@example.com").WriteString("made-up-key").ToArray();

		await client.AuthenticateAsync("canary-user", "publickey", query, Token);
		await client.AuthenticateAsync("canary-user", "made-up-method@example.com", [], Token);
		Assert.True(await client.TryPasswordAsync("canary-user", ServerHost.PASSWORD, Token));
		client.StartConnection("canary-user");
		await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("made-up-channel@example.com", cancellationToken: Token));
		await client.Connection.SendGlobalRequestAsync(new SshRequest("made-up-request@example.com", default, WantReply: true), Token);
		await client.RunAsync("canary-command /canary/path", Token);
		await client.Connection.DisconnectAsync(cancellationToken: Token);

		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
		string[] peerSupplied = ["canary-user", "canary-command", "/canary/path", "192.0.2.77", "made-up"];
		Assert.DoesNotContain(telemetry.MeasurementTagValues, value => peerSupplied.Any(text => value.Contains(text, StringComparison.Ordinal)));
		Assert.Contains("other", telemetry.MeasurementTagValues);
	}
}
