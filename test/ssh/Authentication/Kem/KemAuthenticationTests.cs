// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Authentication.Kem.Doubles;
using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Time;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>The <c>publickey-kem</c> method (draft-liu-sshm-kem-userauth-00).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class KemAuthenticationTests : IDisposable
{
	private const string NO_MLKEM = "The platform has no ML-KEM.";

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly List<KemKey> _keys = [];
	private readonly InMemoryCarrierConnector _connector = new();
	private readonly AuthorizedKeys _authorized = new();

	public KemAuthenticationTests()
	{
		Assert.SkipUnless(MLKem.IsSupported, NO_MLKEM);
		_cts.CancelAfter(TimeSpan.FromSeconds(30));
	}

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_keys.ForEach(key => key.Dispose());
		_cts.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-PQ-024")]
	public async Task ServerWithoutThePackage_RefusesTheMethod()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, kem: false);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		await peer.SendAsync(KemWire.Request(key.Algorithm, key.Blob), Token);
		SshAuthenticationFailure failure = await peer.ExpectFailureAsync(Token);

		Assert.Contains("password", failure.Methods);
		Assert.DoesNotContain(KemWire.METHOD, failure.Methods);
	}

	[Theory]
	[InlineData(768)]
	[InlineData(512)]
	[InlineData(1024)]
	[Trait("Case", "TC-PQ-025")]
	[Trait("Case", "TC-PQ-026")]
	public async Task RightConfirmation_IsAccepted(int size)
	{
		KemKey key = Authorized(size);
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		byte[] ciphertext = await peer.ChallengeAsync(key, Token);

		await peer.SendAsync(peer.Answer(key, ciphertext), Token);

		SshAuthenticationMessages.ParseSuccess(await peer.ReceiveAsync(Token));
		(int encapsulationKey, int length) = size switch { 512 => (800, 768), 768 => (1184, 1088), _ => (1568, 1568) };
		Assert.Equal((encapsulationKey, length), (key.EncapsulationKey.Length, ciphertext.Length));
	}

	[Theory]
	[InlineData(768)]
	[InlineData(512)]
	[InlineData(1024)]
	[Trait("Case", "TC-PQ-025")]
	[Trait("Case", "TC-PQ-026")]
	public async Task LibraryClient_AuthenticatesWithItsKey(int size)
	{
		KemKey key = Authorized(size);
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemClient client = new(_connector);
		using SshKemPrivateKey held = key.ToLibraryKey();

		await using ISshConnection connection = await client.ConnectAsync(Token, new SshKemAuthenticationMethod(held));

		Assert.Equal(KemWire.USER, connection.UserName);
		Assert.Equal(key.Algorithm, held.Algorithm);
		Assert.Equal(key.Blob, held.PublicKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-PQ-027")]
	public async Task UnauthorizedKey_IsRefusedWithoutEncapsulation()
	{
		KemKey stranger = Generate();
		KemKey known = Authorized();
		CountingKemProvider provider = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, provider);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		await peer.SendAsync(KemWire.Request(stranger.Algorithm, stranger.Blob), Token);
		await peer.ExpectFailureAsync(Token);

		Assert.Equal(0, provider.Count);
		await peer.ChallengeAsync(known, Token);
		Assert.Equal(1, provider.Count);
	}

	[Theory]
	[InlineData("set")]
	[InlineData("short")]
	[InlineData("modulus")]
	[Trait("Case", "TC-PQ-028")]
	public async Task KeyThatDoesNotFitTheAlgorithm_IsRefusedWithoutEncapsulation(string fault)
	{
		KemKey good = Authorized();
		byte[] blob = fault switch
		{
			"set" => Generate(512).Blob,
			"short" => KemKey.BlobOf(good.Format, good.EncapsulationKey[..^1]),
			_ => KemKey.BlobOf(good.Format, OverTheModulus(good.EncapsulationKey)),
		};
		_authorized.Add(blob);
		CountingKemProvider provider = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, provider);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		await peer.SendAsync(KemWire.Request(good.Algorithm, blob), Token);
		await peer.ExpectFailureAsync(Token);

		Assert.Equal(0, provider.Count);
		await peer.ChallengeAsync(good, Token);
		Assert.Equal(1, provider.Count);
	}

	[Fact]
	[Trait("Case", "TC-PQ-029")]
	public async Task EachChallenge_HasItsOwnCiphertext()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		byte[] first = await peer.ChallengeAsync(key, Token);
		byte[] second = await peer.ChallengeAsync(key, Token);

		Assert.NotEqual(first, second);
	}

	[Theory]
	[InlineData("algorithm")]
	[InlineData("blob")]
	[InlineData("length")]
	[Trait("Case", "TC-PQ-030")]
	public async Task ChallengeThatDoesNotEcho_GetsNoResponse(string fault)
	{
		KemKey key = Generate();
		KemKey other = Generate();
		await using RawKemServer server = new();
		await using KemClient client = new(_connector);
		using SshKemPrivateKey held = key.ToLibraryKey();
		Task<ISshConnection> connecting = client.ConnectAsync(Token, new SshKemAuthenticationMethod(held));
		await server.AcceptKemRequestAsync(_connector, Token);
		byte[] ciphertext = new byte[fault == "length" ? key.CiphertextLength - 1 : key.CiphertextLength];
		SshMessage challenge = KemWire.Challenge(
			fault == "algorithm" ? "ssh-mlkem-1024-hmac-sha256" : key.Algorithm,
			fault == "blob" ? other.Blob : key.Blob,
			ciphertext);

		await server.Transport.SendAsync(challenge, Token);

		await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await server.Transport.ReceiveAsync(Token));
	}

	[Theory]
	[InlineData(32)]
	[InlineData(31)]
	[Trait("Case", "TC-PQ-031")]
	public async Task WrongConfirmation_FailsWithoutPartialSuccess(int length)
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		byte[] ciphertext = await peer.ChallengeAsync(key, Token);
		byte[] value = KemWire.Confirm(key.Decapsulate(ciphertext), peer.Transport.SessionId, key.Algorithm, key.Blob, ciphertext);
		value[0] ^= (byte)(length == 32 ? 1 : 0);

		await peer.SendAsync(KemWire.Response(value[..length]), Token);

		Assert.False((await peer.ExpectFailureAsync(Token)).PartialSuccess);
	}

	[Fact]
	[Trait("Case", "TC-PQ-032")]
	public async Task ConfirmationOfAnotherSession_Fails()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer first = await KemPeer.ConnectAsync(_connector, Token);
		SshMessage recorded = first.Answer(key, await first.ChallengeAsync(key, Token));
		await first.SendAsync(recorded, Token);
		SshAuthenticationMessages.ParseSuccess(await first.ReceiveAsync(Token));
		await using KemPeer second = await KemPeer.ConnectAsync(_connector, Token);
		await second.ChallengeAsync(key, Token);

		await second.SendAsync(recorded, Token);

		await second.ExpectFailureAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-033")]
	public async Task KeyRemovedBeforeTheResponse_Fails()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		SshMessage response = peer.Answer(key, await peer.ChallengeAsync(key, Token));
		_authorized.Remove(key.Blob);

		await peer.SendAsync(response, Token);

		await peer.ExpectFailureAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-034")]
	public async Task RequestWithTrailingBytes_EndsTheConnection()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		await peer.SendAsync(KemWire.Request(key.Algorithm, key.Blob, extra: [0]), Token);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError, Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-034")]
	public async Task ResponseWithTrailingBytes_EndsTheConnection()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		byte[] ciphertext = await peer.ChallengeAsync(key, Token);
		byte[] value = KemWire.Confirm(key.Decapsulate(ciphertext), peer.Transport.SessionId, key.Algorithm, key.Blob, ciphertext);

		await peer.SendAsync(KemWire.Response(value, 0), Token);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError, Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-034")]
	public async Task ChallengeWithTrailingBytes_EndsTheConnection()
	{
		KemKey key = Generate();
		await using RawKemServer server = new();
		await using KemClient client = new(_connector);
		using SshKemPrivateKey held = key.ToLibraryKey();
		Task<ISshConnection> connecting = client.ConnectAsync(Token, new SshKemAuthenticationMethod(held));
		await server.AcceptKemRequestAsync(_connector, Token);

		await server.Transport.SendAsync(KemWire.Challenge(key.Algorithm, key.Blob, new byte[key.CiphertextLength], 0), Token);

		SshDisconnectedException seen = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await server.Transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.ProtocolError, seen.Disconnect?.Reason);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => connecting);
	}

	[Fact]
	[Trait("Case", "TC-PQ-035")]
	public async Task ResponseSentTwice_EndsTheConnection()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		await peer.ChallengeAsync(key, Token);
		SshMessage wrong = KemWire.Response(new byte[32]);
		await peer.SendAsync(wrong, Token);
		await peer.ExpectFailureAsync(Token);

		await peer.SendAsync(wrong, Token);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError, Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-036")]
	public async Task NewRequest_DropsTheChallengeBeforeIt()
	{
		KemKey key = Authorized();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		SshMessage old = peer.Answer(key, await peer.ChallengeAsync(key, Token));
		await peer.ChallengeAsync(key, Token);

		await peer.SendAsync(old, Token);

		await peer.ExpectFailureAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-037")]
	public async Task LateResponse_NeverAuthenticates()
	{
		KemKey key = Authorized();
		ManualTimeProvider time = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, time: time);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		SshMessage response = peer.Answer(key, await peer.ChallengeAsync(key, Token));

		time.Advance(TimeSpan.FromSeconds(61));
		await peer.SendAsync(response, Token);

		await AssertRefusedAsync(peer);
	}

	[Fact]
	[Trait("Case", "TC-PQ-038")]
	public async Task ResponseWithoutAChallenge_EndsTheConnection()
	{
		KemKey stranger = Generate();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		await peer.SendAsync(KemWire.Request(stranger.Algorithm, stranger.Blob), Token);
		await peer.ExpectFailureAsync(Token);

		await peer.SendAsync(KemWire.Response(new byte[32]), Token);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError, Token);
	}

	[Fact]
	[Trait("Case", "TC-PQ-039")]
	public async Task SixthWrongResponse_EndsTheConnection()
	{
		KemKey key = Authorized();
		CountingKemProvider provider = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, provider);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		for (int attempt = 1; attempt <= 6; attempt++)
		{
			await peer.ChallengeAsync(key, Token);
			await peer.SendAsync(KemWire.Response(new byte[32]), Token);
			await peer.ExpectFailureAsync(Token);
		}

		await peer.ExpectDisconnectAsync(SshDisconnectReason.NoMoreAuthMethodsAvailable, Token);
		Assert.Equal(6, provider.Count);
	}

	[Fact]
	[Trait("Case", "TC-PQ-040")]
	public async Task FurtherFactor_GivesPartialSuccess()
	{
		KemKey key = Authorized();
		SequencePolicy policy = new(KemWire.METHOD, "password");
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, policy: policy);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		byte[] ciphertext = await peer.ChallengeAsync(key, Token);

		await peer.SendAsync(peer.Answer(key, ciphertext), Token);
		SshAuthenticationFailure failure = await peer.ExpectFailureAsync(Token);

		Assert.True(failure.PartialSuccess);
		Assert.Contains("password", failure.Methods);
	}

	[Fact]
	[Trait("Case", "TC-PQ-041")]
	public async Task ClientThatAllowsOnlyThisMethod_DoesNotFallBack()
	{
		KemKey key = Generate();
		CountingPassword password = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, password: password, kem: false);
		using SshKemPrivateKey held = key.ToLibraryKey();
		await using KemClient strict = new(_connector, SshKemAlgorithmNames.METHOD);
		await using KemClient open = new(_connector);

		await Assert.ThrowsAsync<SshAuthenticationException>(
			() => strict.ConnectAsync(Token, new SshKemAuthenticationMethod(held), new PasswordMethod()));
		Assert.Equal(0, password.Attempts);

		await using ISshConnection connection = await open.ConnectAsync(Token, new SshKemAuthenticationMethod(held), new PasswordMethod());
		Assert.Equal(1, password.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-PQ-042")]
	public async Task MessageOfTheMethodOutsideIt_EndsTheConnection()
	{
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		await peer.SendAsync(KemWire.Response(new byte[32]), Token);

		await peer.ExpectDisconnectAsync(SshDisconnectReason.ProtocolError, Token);
	}

	[Theory]
	[InlineData("success")]
	[InlineData("failure")]
	[InlineData("timeout")]
	[Trait("Case", "TC-PQ-043")]
	public async Task SharedSecretOfTheServer_IsErased(string outcome)
	{
		KemKey key = Authorized();
		CountingKemProvider provider = new();
		ManualTimeProvider time = new();
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token, provider, time: time);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);
		byte[] ciphertext = await peer.ChallengeAsync(key, Token);

		if (outcome == "timeout")
		{
			time.Advance(TimeSpan.FromSeconds(61));
		}

		await peer.SendAsync(outcome == "failure" ? KemWire.Response(new byte[32]) : peer.Answer(key, ciphertext), Token);

		if (outcome == "success")
		{
			SshAuthenticationMessages.ParseSuccess(await peer.ReceiveAsync(Token));
		}
		else
		{
			await AssertRefusedAsync(peer);
		}

		AssertErased(Assert.Single(provider.Secrets));
	}

	[Fact]
	[Trait("Case", "TC-PQ-043")]
	public async Task SharedSecretOfTheClient_IsErased()
	{
		KemKey key = Authorized();
		using WatchedKemKey held = new(key);
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemClient client = new(_connector);

		await using ISshConnection connection = await client.ConnectAsync(Token, new SshKemAuthenticationMethod(held));

		AssertErased(held.Secret);
	}

	[Fact]
	[Trait("Case", "TC-PQ-044")]
	public async Task SignatureAlgorithmList_DoesNotNameTheMethod()
	{
		await using KemServer server = await KemServer.StartAsync(_connector, _authorized, Token);
		await using KemPeer peer = await KemPeer.ConnectAsync(_connector, Token);

		string[] listed = Encoding.ASCII.GetString(peer.Transport.PeerExtensions["server-sig-algs"].Span).Split(',');

		Assert.Contains("ecdsa-sha2-nistp256", listed);
		Assert.DoesNotContain(listed, name => name.Contains("mlkem", StringComparison.Ordinal));
	}

	private static void AssertErased(Memory<byte> secret)
	{
		Assert.Equal(32, secret.Length);
		Assert.Equal(new byte[32], secret.ToArray());
	}

	private static byte[] OverTheModulus(byte[] key)
	{
		byte[] changed = [.. key];
		changed[0] = 0xff;
		changed[1] |= 0x0f;

		return changed;
	}

	private async Task AssertRefusedAsync(KemPeer peer)
	{
		SshMessage answer;

		try
		{
			answer = await peer.ReceiveAsync(Token);
		}
		catch (SshDisconnectedException ended)
		{
			Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);

			return;
		}

		Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, answer.Number);
	}

	private KemKey Generate(int size = 768)
	{
		KemKey key = KemKey.Generate(size);
		_keys.Add(key);

		return key;
	}

	private KemKey Authorized(int size = 768)
	{
		KemKey key = Generate(size);
		_authorized.Add(key.Blob);

		return key;
	}
}
