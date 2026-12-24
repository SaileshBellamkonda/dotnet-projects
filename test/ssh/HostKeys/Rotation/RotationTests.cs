// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.HostKeys.Rotation.Doubles;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Logging;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>Host key rotation (draft-ietf-sshm-hostkey-update-02).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RotationTests : IDisposable
{
	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly List<TestKey> _keys = [];

	public RotationTests() => _cts.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_keys.ForEach(key => key.Dispose());
		_cts.Dispose();
	}

	public static TheoryData<string> Stages => ["attach", "handlers", "duplicate", "started"];

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[Trait("Case", "TC-ROTATE-001")]
	public async Task OneSideWithoutThePackage_ChangesNothing(bool client, bool server)
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RotationServer host = await RotationServer.StartAsync(connector, [current.Key, other.Key], Token, rotation: server);
		await using RotationClient consumer = new(connector, store, rotation: client);
		await using ISshConnection connection = await consumer.ConnectAsync(Token);

		await RotationHost.SettleAsync(connection, Token);

		Assert.False(store.Added.TryRead(out _));
		Assert.False(connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-002")]
	public async Task Server_AdvertisesEachKeyOnce()
	{
		(TestKey first, TestKey second, TestKey third) = (Ecdsa(), Rsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		await using RotationServer host = await RotationServer.StartAsync(connector, [first.Key, second.Key, third.Key, first.Key], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);

		SshRequest advertisement = await client.Advertisements.ReadAsync(Token);
		await client.Connection.RequestKeyExchangeAsync(Token);
		await RotationHost.SettleAsync(client.Connection, Token);

		Assert.Equal(RotationWire.ADVERTISEMENT, advertisement.Name);
		Assert.False(advertisement.WantReply);
		Assert.Equal(
			new[] { first, second, third }.Select(key => Convert.ToHexString(key.Blob)).Order(),
			RotationWire.ParseStrings(advertisement.Data).Select(Convert.ToHexString).Order());
		Assert.False(client.Advertisements.TryRead(out _));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-003")]
	public async Task AdvertisementBeforeAuthentication_EndsTheConnection()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		Task<ISshConnection> connecting = client.ConnectAsync(Token);
		SshTransport transport = await server.AcceptRequestAsync(connector, Token);
		byte[] body = new PeerDataWriter().WriteString(RotationWire.ADVERTISEMENT).WriteBoolean(false).WriteString(other.Blob).ToArray();

		await transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, body), Token);

		SshDisconnectedException seen = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.ProtocolError, seen.Disconnect?.Reason);
		await Assert.ThrowsAnyAsync<SshException>(() => connecting);
		Assert.False(store.Added.TryRead(out _));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-004")]
	public async Task UnknownKey_IsProvenAndThenStored()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async request => new SshRequestReply(
			true,
			RotationWire.Strings(await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, [other], Token)));

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);

		SshRequest proof = await server.Requests.ReadAsync(Token);
		Assert.Equal(RotationWire.PROOF, proof.Name);
		Assert.True(proof.WantReply);
		Assert.Equal(other.Blob, Assert.Single(RotationWire.ParseStrings(proof.Data)));
		SshKnownHost added = await store.Added.ReadAsync(Token);
		Assert.Equal(other.Blob, added.Key.Blob.ToArray());
		Assert.Equal((RotationHost.HOST, 22), (added.HostName, added.Port));
		Assert.True(serving.PeerExtensions.ContainsKey("hostkeys"));
		await connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-004")]
	public async Task LibraryServer_GetsItsNewKeyStored()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, other.Key], Token);
		await using RotationClient client = new(connector, store);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshKnownHost added = await store.Added.ReadAsync(Token);

		Assert.Equal(other.Blob, added.Key.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-005")]
	public async Task KnownKeys_AreNotProven()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current), RotationHost.Known(other));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await RotationHost.SettleAsync(serving, Token);

		Assert.False(server.Requests.TryRead(out _));
		Assert.False(store.Added.TryRead(out _));
		Assert.False(store.Removed.TryRead(out _));
		await connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-006")]
	public async Task Server_SignsEachKeyOverTheSessionInTheOrderAsked()
	{
		(TestKey current, TestKey first, TestKey second) = (Ecdsa(), Rsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, first.Key, second.Key], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);

		SshRequestReply reply = await client.ProveAsync(Token, second.Blob, first.Blob);

		Assert.True(reply.Succeeded);
		List<byte[]> signatures = RotationWire.ParseStrings(reply.Data);
		Assert.Equal(2, signatures.Count);
		Assert.True(second.Verify(RotationWire.Preimage(RotationWire.PROOF_SIGNED, client.Connection.SessionId, second.Blob), signatures[0], out _));
		Assert.True(first.Verify(RotationWire.Preimage(RotationWire.PROOF_SIGNED, client.Connection.SessionId, first.Blob), signatures[1], out _));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-007")]
	public async Task ProofOfAnEarlierSession_AddsNothing()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		await using RawServer server = new(current);
		List<byte[]> captured = [];
		RotationStore first = new(RotationHost.Known(current));
		await using RotationClient earlier = new(connector, first);
		(ISshConnection earlierConnection, SshConnection earlierServing) = await ConnectAsync(earlier, server, connector);
		server.Prove = async _ =>
		{
			captured = await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, earlierServing.SessionId, [other], Token);

			return new SshRequestReply(true, RotationWire.Strings(captured));
		};
		await RawServer.AdvertiseAsync(earlierServing, Token, current.Blob, other.Blob);
		await first.Added.ReadAsync(Token);
		await server.Requests.ReadAsync(Token);
		await earlierConnection.DisposeAsync();
		RotationStore store = new(RotationHost.Known(current));
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = _ => ValueTask.FromResult(new SshRequestReply(true, RotationWire.Strings(captured)));

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await server.Requests.ReadAsync(Token);
		await RotationHost.SettleAsync(serving, Token);

		Assert.False(store.Holds(other.Blob));
		Assert.True(store.Holds(current.Blob));
		await connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-008")]
	public async Task OneBadSignature_AddsNeitherKey()
	{
		(TestKey current, TestKey first, TestKey second) = (Ecdsa(), Rsa(), Ecdsa(384));

		await AssertNothingAddedAsync(current, [first, second], async serving =>
		{
			List<byte[]> signatures = await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, [first, second], Token);
			signatures[1][^1] ^= 1;

			return new SshRequestReply(true, RotationWire.Strings(signatures));
		});
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-009")]
	public async Task RefusedProof_AddsNothing()
	{
		(TestKey current, TestKey unheld) = (Ecdsa(), Rsa());

		await AssertNothingAddedAsync(current, [unheld], _ => Task.FromResult(new SshRequestReply(false, default)));
	}

	[Theory]
	[InlineData(1)]
	[InlineData(3)]
	[Trait("Case", "TC-ROTATE-010")]
	public async Task WrongNumberOfSignatures_AddsNothing(int count)
	{
		(TestKey current, TestKey first, TestKey second) = (Ecdsa(), Rsa(), Ecdsa(384));

		await AssertNothingAddedAsync(current, [first, second], async serving =>
		{
			List<byte[]> signatures = await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, [first, second], Token);
			signatures.Add(signatures[0]);

			return new SshRequestReply(true, RotationWire.Strings(signatures.Take(count)));
		});
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-ROTATE-011")]
	public async Task Server_RefusesAnUnknownOrRepeatedKey_AndSignsNothing(bool repeated)
	{
		(TestKey current, TestKey other, TestKey unknown) = (Ecdsa(), Rsa(), Ecdsa(384));
		CountingSigner held = new(other.Key);
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, held], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);
		int before = held.Signatures;

		SshRequestReply reply = await client.ProveAsync(Token, other.Blob, repeated ? other.Blob : unknown.Blob);

		Assert.False(reply.Succeeded);
		Assert.Equal(before, held.Signatures);
		Assert.True((await client.ProveAsync(Token, other.Blob)).Succeeded);
		Assert.Equal(before + 1, held.Signatures);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-012")]
	public async Task Server_AnswersProofOfAKeyItListed()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, other.Key], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);
		SshRequest advertisement = await client.Advertisements.ReadAsync(Token);
		byte[] listed = RotationWire.ParseStrings(advertisement.Data).Single(blob => blob.AsSpan().SequenceEqual(other.Blob));

		SshRequestReply reply = await client.ProveAsync(Token, listed);

		Assert.True(reply.Succeeded);
		Assert.True(other.Verify(
			RotationWire.Preimage(RotationWire.PROOF_SIGNED, client.Connection.SessionId, listed),
			Assert.Single(RotationWire.ParseStrings(reply.Data)),
			out _));
	}

	[Theory]
	[InlineData("rsa-sha2-256", "rsa-sha2-256")]
	[InlineData("ssh-rsa", null)]
	[InlineData("ecdsa-sha2-nistp256", "rsa-sha2-512")]
	[Trait("Case", "TC-ROTATE-013")]
	public async Task RsaProof_FollowsTheKeyExchange(string negotiated, string? expected)
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		ISshSigner rsa = negotiated == "ssh-rsa" ? other.WithSha1() : other.Key;
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, rsa], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token, algorithms: algorithms => Offer(algorithms, negotiated));
		Assert.Equal(negotiated, client.Connection.Algorithms.HostKey);

		SshRequestReply reply = await client.ProveAsync(Token, other.Blob);

		Assert.Equal(expected is not null, reply.Succeeded);

		if (expected is not null)
		{
			Assert.True(other.Verify(
				RotationWire.Preimage(RotationWire.PROOF_SIGNED, client.Connection.SessionId, other.Blob),
				Assert.Single(RotationWire.ParseStrings(reply.Data)),
				out string algorithm));
			Assert.Equal(expected, algorithm);
		}
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-014")]
	public async Task VendorAdvertisement_IsProvenByTheVendorName()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async _ => new SshRequestReply(
			true,
			RotationWire.Strings(await RotationWire.SignAsync(RotationWire.VENDOR_PROOF, serving.SessionId, [other], Token)));

		await RawServer.AdvertiseAsync(serving, RotationWire.VENDOR_ADVERTISEMENT, Token, current.Blob, other.Blob);

		Assert.Equal(RotationWire.VENDOR_PROOF, (await server.Requests.ReadAsync(Token)).Name);
		Assert.Equal(other.Blob, (await store.Added.ReadAsync(Token)).Key.Blob.ToArray());
		await connection.DisposeAsync();
	}

	[Theory]
	[InlineData(true, RotationWire.ADVERTISEMENT)]
	[InlineData(false, RotationWire.VENDOR_ADVERTISEMENT)]
	[Trait("Case", "TC-ROTATE-015")]
	public async Task Client_IsAddressedByTheNamesItAnnounced(bool announce, string name)
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, other.Key], Token);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token, announce: announce);

		SshRequest advertisement = await client.Advertisements.ReadAsync(Token);
		await RotationHost.SettleAsync(client.Connection, Token);

		Assert.Equal(name, advertisement.Name);
		Assert.False(client.Advertisements.TryRead(out _));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-ROTATE-016")]
	public async Task UnlistedKey_IsRemovedOnlyWhenAsked(bool remove)
	{
		(TestKey current, TestKey gone) = (Ecdsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current), RotationHost.Known(gone));
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key], Token);
		await using RotationClient client = new(connector, store, options: options => options.RemoveUnlistedKeys = remove);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		if (remove)
		{
			Assert.Equal(gone.Blob, (await store.Removed.ReadAsync(Token)).Key.Blob.ToArray());
		}

		await RotationHost.SettleAsync(connection, Token);

		Assert.Equal(!remove, store.Holds(gone.Blob));
		Assert.True(store.Holds(current.Blob));
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-017")]
	public async Task KeyOfTheConnection_IsKeptWhenTheServerLeavesItOut()
	{
		(TestKey current, TestKey listed, TestKey gone) = (Ecdsa(), Rsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current), RotationHost.Known(listed), RotationHost.Known(gone));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store, options: options => options.RemoveUnlistedKeys = true);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);

		await RawServer.AdvertiseAsync(serving, Token, listed.Blob);
		Assert.Equal(gone.Blob, (await store.Removed.ReadAsync(Token)).Key.Blob.ToArray());
		await RotationHost.SettleAsync(serving, Token);

		Assert.True(store.Holds(current.Blob));
		Assert.True(store.Holds(listed.Blob));
		await connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-018")]
	public async Task Certificate_AndASecondAdvertisement_AreIgnored()
	{
		(TestKey current, TestKey other, TestKey later) = (Ecdsa(), Rsa(), Ecdsa(384));
		byte[] certificate = new PeerDataWriter().WriteString("ecdsa-sha2-nistp256-cert-v01@openssh.com").WriteString(new byte[64]).ToArray();
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async _ => new SshRequestReply(
			true,
			RotationWire.Strings(await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, [other], Token)));

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, certificate, other.Blob);
		SshRequest proof = await server.Requests.ReadAsync(Token);
		await store.Added.ReadAsync(Token);
		await RawServer.AdvertiseAsync(serving, Token, current.Blob, later.Blob);
		await RotationHost.SettleAsync(serving, Token);

		Assert.Equal(other.Blob, Assert.Single(RotationWire.ParseStrings(proof.Data)));
		Assert.False(server.Requests.TryRead(out _));
		Assert.False(store.Holds(later.Blob));
		await connection.DisposeAsync();
	}

	[Theory]
	[InlineData(8, 8, true)]
	[InlineData(8, 9, false)]
	[InlineData(null, 16, true)]
	[InlineData(null, 17, false)]
	[Trait("Case", "TC-ROTATE-019")]
	[Trait("Case", "TC-ROTATE-021")]
	public async Task Client_IgnoresAnAdvertisementOfTooManyKeys(int? maximum, int count, bool processed)
	{
		TestKey current = Ecdsa();
		List<TestKey> others = [.. Enumerable.Range(1, count - 1).Select(_ => Ecdsa())];
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store, options: options => options.MaximumAdvertisedKeys = maximum ?? options.MaximumAdvertisedKeys);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async _ => new SshRequestReply(
			true,
			RotationWire.Strings(await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, others, Token)));

		await RawServer.AdvertiseAsync(serving, Token, [current.Blob, .. others.Select(key => key.Blob)]);

		if (processed)
		{
			Assert.Equal(count - 1, RotationWire.ParseStrings((await server.Requests.ReadAsync(Token)).Data).Count);
		}
		else
		{
			await RotationHost.SettleAsync(serving, Token);
			Assert.False(server.Requests.TryRead(out _));
		}

		await connection.DisposeAsync();
	}

	[Theory]
	[InlineData(8, 8, true)]
	[InlineData(8, 9, false)]
	[InlineData(null, 16, true)]
	[InlineData(null, 17, false)]
	[Trait("Case", "TC-ROTATE-019")]
	[Trait("Case", "TC-ROTATE-021")]
	public async Task Server_RefusesAProofRequestOfTooManyKeys(int? maximum, int count, bool processed)
	{
		List<TestKey> keys = [.. Enumerable.Range(0, count).Select(_ => Ecdsa())];
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(
			connector,
			[.. keys.Select(key => key.Key)],
			Token,
			options: options => options.MaximumAdvertisedKeys = maximum ?? options.MaximumAdvertisedKeys);
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);

		SshRequestReply reply = await client.ProveAsync(Token, keys.Select(key => key.Blob));

		Assert.Equal(processed, reply.Succeeded);
		Assert.Equal(processed ? count : 0, RotationWire.ParseStrings(reply.Data).Count);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-020")]
	public async Task StoreThatCannotBeWritten_IsLoggedAndTheConnectionGoesOn()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RecordingLogger log = new();
		RotationStore store = new(RotationHost.Known(current)) { FailsToAdd = true };
		await using RotationServer server = await RotationServer.StartAsync(connector, [current.Key, other.Key], Token);
		await using RotationClient client = new(connector, store, log: log);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await store.Added.ReadAsync(Token);
		await RotationHost.SettleAsync(connection, Token);

		Assert.False(connection.Closed.IsCompleted);
		// The type of the failure is logged; its message is not, since it could hold anything.
		Assert.Contains(nameof(IOException), log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-022")]
	public async Task KeyAcceptedByThePolicy_TeachesNothing()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new();
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store, also: builder => builder.UseUnknownHostKeyPolicy(RotationHost.OWNER, new TrustOnFirstUse(store)));
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await RotationHost.SettleAsync(serving, Token);

		Assert.False(server.Requests.TryRead(out _));
		Assert.False(store.Holds(other.Blob));
		await connection.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-023")]
	public async Task KeyTheStoreDoesNotVouchFor_TeachesNothing()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new();
		await using RawServer server = new(current);
		await using RotationClient client = new(
			connector,
			store,
			also: builder => builder.ConfigureAuthentication(authentication => authentication.UseHostKeyVerifier(RotationHost.OWNER, new TrustingVerifier())));
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await RotationHost.SettleAsync(serving, Token);

		Assert.False(server.Requests.TryRead(out _));
		Assert.False(store.Holds(other.Blob));
		await connection.DisposeAsync();
	}

	[Theory]
	[InlineData("ssh-ed25519", true, true)]
	[InlineData("ssh-ed25519-cert-v01@openssh.com", true, false)]
	[InlineData("x509v3-ssh-ed25519", true, false)]
	[InlineData("ssh-ed25519", false, false)]
	[Trait("Case", "TC-ROTATE-023")]
	public async Task Hook_TakesPartOnlyWherePlainTrustStands(string keyType, bool trusted, bool takesPart)
	{
		await using RotationClient client = new(new InMemoryCarrierConnector(), new RotationStore());
		SshClientConnectionSetup setup = new()
		{
			HostName = RotationHost.HOST,
			Port = 22,
			HostKey = new SshPublicKey { KeyType = keyType, Blob = new byte[] { 1 } },
			IsHostKeyTrustedByVerifier = trusted,
		};

		Assert.Equal(takesPart, Assert.Single(client.Hooks).Attach(setup) is not null);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-024")]
	public async Task RevokedKey_IsNeitherAskedForNorAdded()
	{
		(TestKey current, TestKey revoked, TestKey other) = (Ecdsa(), Rsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		SshKnownHost revocation = new() { HostName = RotationHost.HOST, Port = 22, Key = revoked.Key.PublicKey, Kind = SshKnownHostKind.Revoked };
		RotationStore store = new(RotationHost.Known(current), revocation);
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async _ => new SshRequestReply(
			true,
			RotationWire.Strings(await RotationWire.SignAsync(RotationWire.PROOF_SIGNED, serving.SessionId, [other], Token)));

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, revoked.Blob, other.Blob);

		Assert.Equal(other.Blob, Assert.Single(RotationWire.ParseStrings((await server.Requests.ReadAsync(Token)).Data)));
		Assert.Equal(other.Blob, (await store.Added.ReadAsync(Token)).Key.Blob.ToArray());
		await RotationHost.SettleAsync(serving, Token);
		Assert.False(store.Added.TryRead(out _));
		await connection.DisposeAsync();
	}

	[Theory]
	[InlineData("rsa-sha2-512", true)]
	[InlineData("rsa-sha2-256", false)]
	[Trait("Case", "TC-ROTATE-025")]
	public async Task Client_TakesAnRsaProofOfTheNegotiatedHashOnly(string algorithm, bool added)
	{
		(TestKey current, TestKey other) = (Rsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		Assert.Equal("rsa-sha2-512", connection.Algorithms.HostKey);
		server.Prove = async _ => new SshRequestReply(
			true,
			RotationWire.Strings((await other.Key.SignAsync(algorithm, RotationWire.Preimage(RotationWire.PROOF_SIGNED, serving.SessionId, other.Blob), Token)).ToArray()));

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await server.Requests.ReadAsync(Token);
		await RotationHost.SettleAsync(serving, Token);

		Assert.Equal(added, store.Holds(other.Blob));
		await connection.DisposeAsync();
	}

	[Theory]
	[MemberData(nameof(Stages))]
	[Trait("Case", "TC-ROTATE-026")]
	public async Task HookThatFails_TakesNoPartAndTheOthersDo(string stage)
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		InMemoryCarrierConnector connector = new();
		RecordingLogger log = new();
		RotationStore store = new(RotationHost.Known(current));
		(FailingHook serverHook, FailingHook clientHook) = (new(stage), new(stage));
		await using RotationServer server = await RotationServer.StartAsync(
			connector,
			[current.Key, other.Key],
			Token,
			also: builder => builder.Services.AddSingleton<ISshServerConnectionHook>(serverHook));
		await using RotationClient client = new(
			connector,
			store,
			log: log,
			also: builder => builder.Services.AddSingleton<ISshClientConnectionHook>(clientHook));
		await using ISshConnection connection = await client.ConnectAsync(Token);

		Assert.Equal(other.Blob, (await store.Added.ReadAsync(Token)).Key.Blob.ToArray());
		await RotationHost.SettleAsync(connection, Token);

		Assert.Equal((1, 1), (serverHook.Asked, clientHook.Asked));
		Assert.False(connection.Closed.IsCompleted);
		Assert.Contains("A connection hook failed", log.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-027")]
	public async Task ProofTheAuthorizationPolicyDenies_IsRefused()
	{
		(TestKey current, TestKey other) = (Ecdsa(), Rsa());
		CountingSigner held = new(other.Key);
		InMemoryCarrierConnector connector = new();
		await using RotationServer server = await RotationServer.StartAsync(
			connector,
			[current.Key, held],
			Token,
			also: builder => builder.AddAuthorizationPolicy(RotationHost.OWNER, "no-proofs", new DenyProofs()));
		await using RawClient client = await RawClient.ConnectAsync(connector, Token);
		int before = held.Signatures;

		SshRequestReply reply = await client.ProveAsync(Token, other.Blob);

		Assert.False(reply.Succeeded);
		Assert.Equal(before, held.Signatures);
	}

	[Fact]
	[Trait("Case", "TC-ROTATE-028")]
	public async Task FailedProof_RemovesNothing()
	{
		(TestKey current, TestKey other, TestKey gone) = (Ecdsa(), Rsa(), Ecdsa(384));
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current), RotationHost.Known(gone));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store, options: options => options.RemoveUnlistedKeys = true);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);

		await RawServer.AdvertiseAsync(serving, Token, current.Blob, other.Blob);
		await server.Requests.ReadAsync(Token);
		await RotationHost.SettleAsync(serving, Token);

		Assert.True(store.Holds(gone.Blob));
		Assert.False(store.Removed.TryRead(out _));
		await connection.DisposeAsync();
	}

	private static void Offer(ISshAlgorithmsBuilder algorithms, string only)
	{
		if (only == "ecdsa-sha2-nistp256")
		{
			return;
		}

		if (only == "ssh-rsa")
		{
			algorithms.AddLegacyAlgorithms(RotationHost.OWNER);
		}

		algorithms.RemovePublicKeyAlgorithm(RotationHost.OWNER, "ecdsa-sha2-nistp256");

		foreach (string name in (string[])["rsa-sha2-512", "rsa-sha2-256"])
		{
			if (name != only)
			{
				algorithms.RemovePublicKeyAlgorithm(RotationHost.OWNER, name);
			}
		}
	}

	private async Task AssertNothingAddedAsync(TestKey current, TestKey[] offered, Func<SshConnection, Task<SshRequestReply>> answer)
	{
		InMemoryCarrierConnector connector = new();
		RotationStore store = new(RotationHost.Known(current));
		await using RawServer server = new(current);
		await using RotationClient client = new(connector, store);
		(ISshConnection connection, SshConnection serving) = await ConnectAsync(client, server, connector);
		server.Prove = async _ => await answer(serving);

		await RawServer.AdvertiseAsync(serving, Token, [current.Blob, .. offered.Select(key => key.Blob)]);
		SshRequest proof = await server.Requests.ReadAsync(Token);
		await RotationHost.SettleAsync(serving, Token);

		Assert.Equal(offered.Length, RotationWire.ParseStrings(proof.Data).Count);
		Assert.All(offered, key => Assert.False(store.Holds(key.Blob)));
		await connection.DisposeAsync();
	}

	private async Task<(ISshConnection Client, SshConnection Server)> ConnectAsync(RotationClient client, RawServer server, InMemoryCarrierConnector connector)
	{
		Task<ISshConnection> connecting = client.ConnectAsync(Token);
		SshConnection serving = await server.AcceptAsync(connector, Token);

		return (await connecting, serving);
	}

	private sealed class DenyProofs : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request.RequestName == RotationWire.PROOF ? SshAuthorizationDecision.Deny : SshAuthorizationDecision.Allow);
	}

	private TestKey Ecdsa(int size = 256) => Keep(TestKey.Ecdsa(size));

	private TestKey Rsa() => Keep(TestKey.Rsa());

	private TestKey Keep(TestKey key)
	{
		_keys.Add(key);

		return key;
	}
}
