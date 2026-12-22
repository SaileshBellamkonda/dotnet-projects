// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
[Trait("Category", "Pending")]
public sealed class TelemetryCoverageTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TelemetryCoverageTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVTEL-002")]
	public async Task ChannelAndKeyReExchange_EachAddToTheTelemetry()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await client.Connection.SendGlobalRequestAsync(new SshRequest("ready@tests.invalid", default, WantReply: true), Token);

		int authenticated = telemetry.Count;
		await client.RunAsync("ok", Token);
		await Waiting.UntilAsync(() => telemetry.Count > authenticated, Token);

		await Waiting.UntilAsync(() => Assert.Single(host.Connections.List()).Channels.Count == 0, Token);
		int served = await Waiting.UntilQuietAsync(() => telemetry.Count, Token);
		await client.Connection.RequestKeyExchangeAsync(Token);
		await Waiting.UntilAsync(() => telemetry.Count > served, Token);
	}
}
