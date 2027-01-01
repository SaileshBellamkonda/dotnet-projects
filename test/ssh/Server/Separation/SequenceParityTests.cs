// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Security.Cryptography;

using GoldBull.Ssh.Resume.Server;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// That a server with a network process asks its policies and records its events as one that runs in one process does.
/// The network process admits the connection a second time, with no address policy and no audit of its own, so what
/// judges an address is asked once.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SequenceParityTests : IDisposable
{
	private const string PING = "ping@tests.invalid";
	private const string SUBSYSTEM = "echo@tests.invalid";
	private const int REPLAY = 1024 * 1024;

	private static readonly string[] _compared = ["asked ", "policy-decision", "channel", "command", "subsystem", "forwarding/", "session-"];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public SequenceParityTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(60));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWPIN-034")]
	public async Task SeparatedServer_AsksAndRecordsAsOneProcessDoes()
	{
		Assert.SkipWhen(SeparatedTestServers.Asked, "The test runs both modes itself.");

		IReadOnlyList<string> one = await RunAsync(separated: false, cancellationToken: Token);
		IReadOnlyList<string> two = await RunAsync(separated: true, cancellationToken: Token);

		Assert.Equal(one, two);
		// So that two empty or cut trails do not agree.
		Assert.Contains("policy-decision/exec rm Denied", one);
		Assert.Contains($"policy-decision/{PING}", one);
		Assert.Contains($"subsystem {SUBSYSTEM}", one);
		Assert.Contains("forwarding/connect 192.0.2.80:8080", one);
		Assert.Contains("forwarding/listen 192.0.2.80:8022", one);
		Assert.Contains("session-attached", one);
	}

	[Fact]
	[Trait("Case", "TC-MWPIN-035")]
	public async Task SeparatedServer_JudgesAnAddressOnce()
	{
		Trail? trail = null;
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			SeparatedTestServers.Separate(builder.Services);
			builder.AddAddressPolicy(ServerHost.OWNER, "noted", new NotedAddresses(() => trail!.Note("asked address")));
		}, cancellationToken: Token);
		trail = server.Trail;

		await using ClientPeer client = await ClientPeer.LoginAsync(server.Host.Listener.Connect(PinnedServer.Source), Token);
		// A session answers once the network process serves the connection, and so once it has admitted it too.
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.Single(server.Trail.All, static text => text == "asked address");
		Assert.Single(server.Trail.Events, static text => text.StartsWith("connection", StringComparison.Ordinal));
	}

	// The questions to the policies and the events of the requests, without what a connection itself leaves.
	private static List<string> Compared(Trail trail) =>
	[
		.. trail.All.Where(static text => _compared
			.Any(prefix => text.StartsWith(prefix, StringComparison.Ordinal))),
	];

	private static async Task<IReadOnlyList<string>> RunAsync(bool separated, CancellationToken cancellationToken = default)
	{
		await using PinnedServer server = await PinnedServer.StartAsync(builder =>
		{
			builder.AddSessionResumeServer(ServerHost.OWNER);
			builder.Services.AddSingleton<ISshGlobalRequestHandler>(new Granting());
			builder.Services.AddSingleton<ISshSubsystem>(new Accepting());

			if (separated)
			{
				SeparatedTestServers.Separate(builder.Services);
			}
		}, cancellationToken: cancellationToken);
		server.Trail.Decides = static request => request.Target == "rm" ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow;
		(ISshConnection connection, InMemoryCarrier _) = await server.ResumingAsync(cancellationToken: cancellationToken);
		server.Trail.Clear();

		await using ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), cancellationToken));
		await using ISshChannel denied = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.False(await denied.SendRequestAsync(SshSessionRequests.Command("rm"), cancellationToken));
		Assert.True((await connection.SendGlobalRequestAsync(new SshRequest(PING, default, WantReply: true), cancellationToken)).Succeeded);
		await using ISshChannel subsystem = await connection.OpenChannelAsync("session", cancellationToken: cancellationToken);
		Assert.True(await subsystem.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), cancellationToken));
		await using ISshChannel forwarded = await Forward.ConnectAsync(connection, cancellationToken: cancellationToken);
		Assert.True(await Forward.ListenAsync(connection, cancellationToken: cancellationToken));

		(ISshConnection held, InMemoryCarrier carrier) = await server.ResumingAsync(cancellationToken: cancellationToken);
		ISshChannel resumable = await ResumeAsync(held, new PeerDataWriter().WriteByte(0).WriteUInt32(REPLAY).ToArray(), cancellationToken);
		byte[] secret = new PeerDataReader(resumable.PeerData).ReadString().ToArray();
		Assert.True(await resumable.SendRequestAsync(SshSessionRequests.Command("sleep"), cancellationToken));
		carrier.Abort();
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-held"), cancellationToken);

		(ISshConnection attaching, InMemoryCarrier _) = await server.ResumingAsync(cancellationToken: cancellationToken);
		await using ISshChannel attached = await ResumeAsync(
			attaching,
			new PeerDataWriter().WriteByte(1).WriteUInt32(1).WriteString(secret).WriteString(RandomNumberGenerator.GetBytes(32)).WriteUInt64(0).ToArray(), cancellationToken);
		await Waiting.UntilAsync(() => server.Trail.Events.Contains("session-attached"), cancellationToken);

		return Compared(server.Trail);
	}

	private static async Task<ISshChannel> ResumeAsync(ISshConnection connection, byte[] data, CancellationToken cancellationToken = default) => await connection.OpenChannelAsync(
		SshResumeNames.EXTENSION,
		new SshChannelOptions { Data = data, WindowSize = REPLAY, IsSession = true },
		cancellationToken);

	private sealed class NotedAddresses(Action asked) : ISshAddressPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default)
		{
			asked();

			return ValueTask.FromResult(SshAuthorizationDecision.Allow);
		}
	}

	private sealed class Granting : ISshGlobalRequestHandler
	{
		public string RequestName => PING;

		public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
	}

	private sealed class Accepting : ISshSubsystem
	{
		public string Name => SUBSYSTEM;

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}
}
