// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>A filter of peer text registered on a client.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PeerTextFilterTests
{
	private const string CANARY = "canary-27b4f0";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// A filter of a client of another name is not this client's.
	[Theory]
	[InlineData("client", false)]
	[InlineData("factory", false)]
	[InlineData("other client", true)]
	[InlineData("removed", true)]
	[Trait("Case", "TC-LOGGING-005")]
	public async Task RegisteredFilter_AppliesToTheClientItIsAddedTo(string kind, bool logged)
	{
		using RecordingLoggerFactory log = new();
		await using TestServer server = new();
		Dropping filter = new();
		await using TestClient client = new(server.Connector, builder => Register(builder, kind, filter), services => services.AddSingleton<ILoggerFactory>(log));
		Task<SshConnection> accepted = server.AcceptAsync(Token);
		ISshConnection connection = await client.ConnectAsync(TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD)), Token);

		await (await accepted).DisconnectAsync(SshDisconnectReason.ByApplication, CANARY, Token);
		await connection.Closed.WaitAsync(Token);

		Assert.Contains(log.Entries, static entry => entry.Message.Contains("reason ByApplication", StringComparison.Ordinal));
		Assert.Equal(logged, log.Entries.Any(static entry => entry.Message.Contains(CANARY, StringComparison.Ordinal)));
	}

	private static void Register(ISshClientBuilder builder, string kind, ISshPeerTextFilter filter)
	{
		ISshClientBuilder target = kind == "other client" ? builder.Services.AddSshClient("other") : builder;
		_ = target.ConfigureObservability(observability =>
		{
			_ = kind == "factory"
				? observability.AddPeerTextFilter(TestClient.OWNER, "drop", _ => filter)
				: observability.AddPeerTextFilter(TestClient.OWNER, "drop", filter);

			if (kind == "removed")
			{
				_ = observability.RemovePeerTextFilter(TestClient.OWNER, "drop");
			}
		});
	}

	private sealed class Dropping : ISshPeerTextFilter
	{
		public string? Filter(SshPeerTextKind kind, string text) => kind == SshPeerTextKind.DisconnectDescription ? null : text;
	}
}
