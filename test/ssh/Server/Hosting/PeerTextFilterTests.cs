// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>A filter of peer text registered on a server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PeerTextFilterTests
{
	private const string CANARY = "canary-d90a17";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	[Trait("Case", "TC-LOGGING-006")]
	public async Task RegisteredFilter_AppliesToTheConnectionsOfTheServer()
	{
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			log: log,
			configure: static builder => builder.ConfigureObservability(observability => observability.AddPeerTextFilter(ServerHost.OWNER, "drop", new Dropping())));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		await client.Connection.DisconnectAsync(SshDisconnectReason.ByApplication, CANARY, Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		Assert.Contains(log.Entries, static entry => entry.Message.Contains("reason ByApplication", StringComparison.Ordinal));
		Assert.DoesNotContain(log.Entries, static entry => entry.Message.Contains(CANARY, StringComparison.Ordinal));
	}

	private sealed class Dropping : ISshPeerTextFilter
	{
		public string? Filter(SshPeerTextKind kind, string text) => null;
	}
}
