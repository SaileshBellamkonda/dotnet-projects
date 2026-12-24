// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBSSH010 // The hooks are what these test.

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Doubles;
using GoldBull.Ssh.Protocol.Negotiation;

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// What an extension may change about the identification exchange and the order of algorithms, and what stays without
/// one (draft-gutmann-ssh-preauth-06 section 3; draft-bider-ssh-server-algs-00 section 4).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportHookTests
{
	private const string PEER_LINE = "SSH-2.0-Peer";

	[Theory]
	[InlineData(false, "c")]
	[InlineData(true, "s")]
	[Trait("Case", "TC-EXT-031")]
	public async Task WithoutAHook_TheLineGoesFirstAndNothingIsAdded(bool sutIsServer, string side)
	{
		await using PeerSession session = new();
		SshTransportOptions options = sutIsServer ? PeerSession.ServerOptions() : PeerSession.ClientOptions();
		options.Extensions = [new FakeExtension("other@example.com")];
		Task<SshTransport> transport = Start(session, options);

		// The peer has not sent a byte yet.
		string line = await ReadLineAsync(session);
		await session.Peer.SendLineAsync(PEER_LINE, session.Token);
		SshKeyExchangeInit offer = SshKeyExchangeInit.Parse(await session.ReadAsync());

		Assert.Matches("^SSH-2\\.0-GoldBull_[0-9]+\\.[0-9]+$", line);
		Assert.Equal(
			[.. options.Registry.KeyExchanges.Names, $"ext-info-{side}", $"kex-strict-{side}", $"kex-strict-{side}-v00@openssh.com"],
			offer.KeyExchangeAlgorithms);
		await session.Peer.DisposeAsync();
		await Assert.ThrowsAnyAsync<SshException>(() => transport);
	}

	[Theory]
	[InlineData("refuses", true)]
	[InlineData("throws-create", false)]
	[InlineData("throws-comment", false)]
	[InlineData("throws-accepts", false)]
	[InlineData("never-answers", false)]
	[InlineData("blocks", false)]
	[InlineData("too-long", false)]
	[InlineData("line-break", false)]
	[Trait("Case", "TC-EXT-032")]
	public async Task ServerWhoseHookDoesNotLetThePeerIn_SendsNoSshMessage(string fault, bool refused)
	{
		using ManualResetEventSlim release = new();
		TaskCompletionSource<bool> never = new();
		FakeIdentification hook = new()
		{
			Create = () => Throw(fault == "throws-create"),
			Comment = _ =>
			{
				Throw(fault == "throws-comment");

				return ValueTask.FromResult<string?>(fault switch
				{
					"too-long" => new string('a', 250),
					"line-break" => "a\r\nSSH-2.0-Other",
					_ => "probe",
				});
			},
			Accepts = _ =>
			{
				Throw(fault == "throws-accepts");

				if (fault == "blocks")
				{
					release.Wait(TimeSpan.FromSeconds(15));
				}

				return fault == "never-answers" ? new ValueTask<bool>(never.Task) : ValueTask.FromResult(fault != "refuses");
			},
		};
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Extensions = [hook];
		options.Limits.HandshakeTimeout = TimeSpan.FromSeconds(2);
		Task<SshTransport> transport = session.StartServer(options);

		await session.Peer.SendLineAsync(PEER_LINE, session.Token);
		byte[] sent = await session.Peer.ReadToEndAsync(session.Token);

		release.Set();
		SshDisconnectedException ended = await Assert.ThrowsAnyAsync<SshDisconnectedException>(() => transport);
		Assert.Equal(refused, ended is SshIdentificationRefusedException);
		int end = Array.IndexOf(sent, (byte)'\n');
		Assert.Equal(sent.Length, end + 1);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-033")]
	public async Task ClientWithAHook_SendsNothingBeforeItHasAcceptedTheServer(bool accepted)
	{
		TaskCompletionSource<SshIdentification> seen = new();
		FakeIdentification hook = new()
		{
			Comment = peer => ValueTask.FromResult<string?>($"saw={peer!.SoftwareVersion}"),
			Accepts = peer =>
			{
				seen.TrySetResult(peer);

				return ValueTask.FromResult(accepted);
			},
		};
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Extensions = [hook];
		options.Identification = new SshIdentification("Own_1", "kept");
		Task<SshTransport> transport = session.StartClient(options);
		Task<byte[]> first = session.Peer.ReadLineAsync(session.Token).AsTask();

		Task early = await Task.WhenAny(first, Task.Delay(TimeSpan.FromMilliseconds(300), session.Token));
		Assert.NotSame(first, early);
		await session.Peer.SendLineAsync(PEER_LINE, session.Token);

		if (accepted)
		{
			Assert.Equal("SSH-2.0-Own_1 saw=Peer,kept", Encoding.ASCII.GetString(await first).TrimEnd('\r', '\n'));
			await session.Peer.DisposeAsync();
			await Assert.ThrowsAnyAsync<SshException>(() => transport);
		}
		else
		{
			await Assert.ThrowsAsync<SshIdentificationRefusedException>(() => transport);
			await Assert.ThrowsAnyAsync<IOException>(() => first);
		}
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-034")]
	public async Task TwoHooksOfAKind_DoNotStart(bool identification)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Extensions = identification
			? [new FakeIdentification("one"), new FakeIdentification("two")]
			: [new FakePreference("one"), new FakePreference("two")];

		await Assert.ThrowsAsync<ArgumentException>(() => session.StartServer(options));
	}

	[Theory]
	[InlineData("ext-info-s")]
	[InlineData("kex-strict-s")]
	[InlineData("kex-strict-s-v00@openssh.com")]
	[InlineData(TestRegistry.KEY_EXCHANGE)]
	[InlineData("a,b")]
	[InlineData("")]
	[Trait("Case", "TC-EXT-035")]
	public async Task IndicatorThatMeansSomethingElse_EndsTheHandshake(string indicator)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Extensions = [new FakePreference { Indicator = indicator }];
		Task<SshTransport> transport = session.StartServer(options);

		await session.Peer.SendLineAsync(PEER_LINE, session.Token);

		await Assert.ThrowsAnyAsync<SshException>(() => transport);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-EXT-036")]
	public async Task RefusedPeer_IsSentNothingWhereAHookIsRegistered(bool hook)
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Extensions = hook ? [new FakeIdentification()] : [];
		Task refusing = SshTransport.RefuseAsync(session.SutEnd, options, SshDisconnectReason.TooManyConnections, cancellationToken: session.Token).AsTask();

		byte[] sent = await session.Peer.ReadToEndAsync(session.Token);

		await refusing;
		Assert.Equal(hook, sent.Length == 0);
	}

	private static Task<SshTransport> Start(PeerSession session, SshTransportOptions options) =>
		options is SshServerTransportOptions server ? session.StartServer(server) : session.StartClient((SshClientTransportOptions)options);

	private static async Task<string> ReadLineAsync(PeerSession session) =>
		Encoding.ASCII.GetString(await session.Peer.ReadLineAsync(session.Token)).TrimEnd('\r', '\n');

	private static void Throw(bool now)
	{
		if (now)
		{
			throw new InvalidOperationException("The extension failed.");
		}
	}
}
