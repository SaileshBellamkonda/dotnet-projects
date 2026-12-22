// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Protocol.KeyExchange;

/// <summary>
/// The server's host key and its signature, and the question to the verifier (RFC 4253 sections 8 and 11.1; RFC 5656
/// section 4; RFC 8332 section 3). The method is the toy one, so that the key and the signature are the only subject.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyTests
{
	private const string RSA_256 = "rsa-sha2-256";
	private const string RSA_512 = "rsa-sha2-512";

	// Every refusal here has the same reason code, so the tests tell them apart by what the caller gets.
	private const string BAD_SIGNATURE = "The signature of the server is not valid.";
	private const string BAD_TYPE = "The host key is not of the negotiated type.";
	private const string UNREADABLE = "The host key cannot be read.";

	// The order of the base point of nistp256.
	private static readonly BigInteger _order =
		BigInteger.Parse("0FFFFFFFF00000000FFFFFFFFFFFFFFFFBCE6FAADA7179E84F3B9CAC2FC632551", System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture);

	[Fact]
	[Trait("Case", "TC-HOSTKEY-008")]
	public async Task Verifier_AnswersBeforeNewKeysAreSent()
	{
		await using PeerSession session = new();
		GatedVerifier verifier = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = await ReplyAsync(session, EcdsaHostKey.ALGORITHM, hostKey.PublicKey.Blob.ToArray(), hash => hostKey.Sign(hash), verifier);
		await verifier.Asked.Task.WaitAsync(session.Token);
		Task<byte[]> next = session.ReadAsync();
		await Task.Delay(200, session.Token);
		Assert.False(next.IsCompleted);

		verifier.Answer.SetResult(SshHostKeyDecision.Trusted);

		Assert.Equal(SshMessageNumbers.NEWKEYS, (await next)[0]);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await using SshTransport connected = await transport;
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-HOSTKEY-009")]
	public async Task VerifierThatThrowsOrIsCancelled_RefusesTheConnection(bool cancelled)
	{
		await using PeerSession session = new();
		GatedVerifier verifier = new();
		Exception failure = cancelled ? new OperationCanceledException() : new InvalidOperationException("The store failed.");
		verifier.Answer.SetException(failure);

		SshException exception = await AssertRefusedAsync(session, verifier, SshDisconnectReason.HostKeyNotVerifiable);

		Assert.Equal("The host key could not be verified.", exception.Message);
		Assert.Contains(Causes(exception), cause => cause.GetType() == failure.GetType() && cause.Message == failure.Message);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-009")]
	public async Task ClientWithoutAVerifier_DoesNotConnect()
	{
		await using PeerSession session = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.HostKeyVerifier = null!;

		await Assert.ThrowsAsync<ArgumentException>(() => session.StartClient(options));
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-009")]
	public async Task VerifierThatNeverReturns_EndsAtTheHandshakeTimeout()
	{
		await using PeerSession session = new();
		GatedVerifier verifier = new();
		ManualTimeProvider clock = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = await ReplyAsync(session, EcdsaHostKey.ALGORITHM, hostKey.PublicKey.Blob.ToArray(), hash => hostKey.Sign(hash), verifier, clock);
		await verifier.Asked.Task.WaitAsync(session.Token);

		clock.Advance(TimeSpan.FromSeconds(30));

		await session.ExpectDisconnectAsync(SshDisconnectReason.KeyExchangeFailed);
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Contains("in time", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-010")]
	public async Task ConsumerVerifier_GetsHostPortKeyAndAlgorithm()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = await ReplyAsync(session, EcdsaHostKey.ALGORITHM, hostKey.PublicKey.Blob.ToArray(), hash => hostKey.Sign(hash), verifier);
		await session.ExpectAsync(SshMessageNumbers.NEWKEYS);
		await session.SendAsync([SshMessageNumbers.NEWKEYS]);
		await using SshTransport connected = await transport;

		SshHostKeyContext context = Assert.Single(verifier.Asked);
		Assert.Equal("server.example", context.HostName);
		Assert.Equal(22, context.Port);
		Assert.Equal(EcdsaHostKey.ALGORITHM, context.Algorithm);
		Assert.Equal(hostKey.PublicKey.Blob.ToArray(), context.HostKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-011")]
	public async Task SignatureOverOtherData_EndsBeforeTheVerifierIsAsked()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		using EcdsaHostKey hostKey = new();

		await AssertKeyRefusedAsync(
			session,
			EcdsaHostKey.ALGORITHM,
			hostKey.PublicKey.Blob.ToArray(),
			hash => hostKey.Sign(SHA256.HashData(hash)),
			BAD_SIGNATURE,
			verifier);

		Assert.Empty(verifier.Asked);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-HOSTKEY-012")]
	public async Task KeyOfAnotherType_FailsTheExchange(bool otherCurve)
	{
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		using RsaHostKey rsa = new();
		using ECDsa larger = ECDsa.Create(ECCurve.NamedCurves.nistP384);
		ECPoint point = larger.ExportParameters(includePrivateParameters: false).Q;
		byte[] blob = otherCurve
			? new PeerDataWriter().WriteString("ecdsa-sha2-nistp384").WriteString("nistp384").WriteString((byte[])[4, .. point.X!, .. point.Y!]).ToArray()
			: rsa.Blob;

		await AssertKeyRefusedAsync(session, EcdsaHostKey.ALGORITHM, blob, hash => hostKey.Sign(hash), BAD_TYPE);
	}

	[Theory]
	[InlineData("unknown")]
	[InlineData("truncated")]
	[InlineData("trailing")]
	[InlineData("overlong")]
	[Trait("Case", "TC-HOSTKEY-013")]
	public async Task MalformedKeyBlob_FailsTheExchange(string kind)
	{
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		byte[] valid = hostKey.PublicKey.Blob.ToArray();
		byte[] blob = kind switch
		{
			"unknown" => new PeerDataWriter().WriteString("unknown@goldbull.test").WriteString("value").ToArray(),
			"truncated" => valid[..^10],
			"trailing" => [.. valid, 0],
			_ => [0xff, 0xff, 0xff, 0xff, .. valid.AsSpan(4)],
		};

		string cause = kind switch
		{
			"unknown" => BAD_TYPE,
			"overlong" => UNREADABLE,
			// The type name reads, so the key is refused where it is used.
			_ => BAD_SIGNATURE,
		};

		await AssertKeyRefusedAsync(session, EcdsaHostKey.ALGORITHM, blob, hash => hostKey.Sign(hash), cause);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-014")]
	public async Task RsaKey_HasItsOwnTypeName_AndTheSignatureTheNegotiatedOne()
	{
		await using PeerSession session = new();
		using RsaHostKey expected = new();
		using SshRsaPrivateKey key = new(expected.Key);
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.PublicKeyAlgorithms.Add(SshRsaAlgorithm.Sha512);
		options.HostKeys = [key];
		_ = session.StartServer(options);
		PeerKexInit init = KexPeer.Init(TestRegistry.KEY_EXCHANGE, RSA_512);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		await session.SendAsync(PeerSession.ClientMessage());

		PeerDataReader reply = new(await session.ExpectAsync(ToyKeyExchange.SERVER_MESSAGE));
		reply.ReadByte();
		byte[] blob = reply.ReadString().ToArray();
		reply.ReadString();
		PeerDataReader signature = new(reply.ReadString());

		Assert.Equal(expected.Blob, blob);
		Assert.Equal(RSA_512, signature.ReadText());
		byte[] hash = Hash(session, init, sutIsServer: true, blob);
		Assert.True(expected.Key.VerifyData(hash, signature.ReadString().Span, HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1));
	}

	[Theory]
	[InlineData(RSA_256)]
	[InlineData("ssh-rsa")]
	[Trait("Case", "TC-HOSTKEY-015")]
	public async Task SignatureUnderAnotherName_FailsTheExchange(string name)
	{
		await using PeerSession session = new();
		using RsaHostKey hostKey = new();

		await AssertKeyRefusedAsync(session, RSA_512, hostKey.Blob, hash => hostKey.Sign(hash, HashAlgorithmName.SHA512, name), BAD_SIGNATURE);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task OtherKeyInAReExchange_IsAskedAboutAndRefused()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new(ToySigner.Blob(TestRegistry.HOST_KEY, "first"));
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await session.ExchangeKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);

		await session.SendAsync(PeerSession.ServerMessage("second"));

		await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		Assert.Equal(2, verifier.Asked.Count);
		Assert.True(verifier.Asked.Last().IsReExchange);
		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport.ReceiveAsync(session.Token).AsTask());
		Assert.Equal("The host key is not trusted.", exception.Message);
	}

	// A verifier that takes every key, as one that stores the first key it sees may, does not let the key change.
	[Fact]
	[Trait("Case", "TC-HOSTKEY-016")]
	public async Task OtherKeyInAReExchange_IsRefusedAlthoughTheVerifierTakesIt()
	{
		await using PeerSession session = new();
		RecordingVerifier verifier = new();
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.HostKeyVerifier = verifier;
		await using SshTransport transport = await session.ConnectClientAsync(options);
		await session.RekeyAsync(sutIsServer: false);
		await session.ExchangeKexInitAsync();
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);

		await session.SendAsync(PeerSession.ServerMessage("second"));

		await session.ExpectDisconnectAsync(SshDisconnectReason.HostKeyNotVerifiable);
		Assert.Equal(3, verifier.Asked.Count);
		SshDisconnectedException exception = await Assert.ThrowsAsync<SshDisconnectedException>(() => transport.ReceiveAsync(session.Token).AsTask());
		Assert.Contains("another host key", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-019")]
	public async Task Server_AdvertisesBothRsaSignatureAlgorithms()
	{
		await using PeerSession session = new();
		SshServerTransportOptions options = PeerSession.ServerOptions();
		options.Registry.PublicKeyAlgorithms.Add(SshRsaAlgorithm.Sha256);
		options.Registry.PublicKeyAlgorithms.Add(SshRsaAlgorithm.Sha512);
		await using SshTransport transport = await session.ConnectServerAsync(options, PeerKexInit.With("ext-info-c"));

		SshExtensionInfo info = SshExtensionInfo.Parse(await session.ExpectAsync(SshMessageNumbers.EXT_INFO));

		IReadOnlyList<string>? names = info.ReadServerSignatureAlgorithms();
		Assert.NotNull(names);
		Assert.Contains(RSA_256, names);
		Assert.Contains(RSA_512, names);
	}

	[Fact]
	[Trait("Case", "TC-HOSTKEY-020")]
	public async Task SshRsa_IsNotUsedByDefault()
	{
		using ServiceProvider provider = DefaultServer.Host();
		ISshRegistry registry = TestHost.Registry(provider);

		Assert.DoesNotContain("ssh-rsa", registry.PublicKeyAlgorithms.Names);
		await DefaultServer.AssertRefusesAsync(registry, DefaultServer.Init() with { HostKey = ["ssh-rsa"] }, SshAlgorithmCategory.HostKey);
	}

	[Theory]
	[InlineData("r zero")]
	[InlineData("s zero")]
	[InlineData("r order")]
	[InlineData("s above")]
	[InlineData("r negative")]
	[InlineData("trailing inside")]
	[InlineData("trailing after")]
	[InlineData("curve")]
	[InlineData("redundant zero")]
	[InlineData("missing s")]
	[InlineData("other name")]
	[InlineData("empty")]
	[Trait("Case", "TC-HOSTKEY-022")]
	public async Task MalformedEcdsaSignature_FailsTheExchange(string kind)
	{
		await using PeerSession session = new();
		using EcdsaHostKey hostKey = new();
		byte[] blob = hostKey.PublicKey.Blob.ToArray();

		if (kind == "curve")
		{
			PeerDataReader reader = new(blob);
			reader.ReadString();
			reader.ReadString();
			blob = new PeerDataWriter().WriteString(EcdsaHostKey.ALGORITHM).WriteString("nistp384").WriteString(reader.ReadString().Span).ToArray();
		}

		await AssertKeyRefusedAsync(session, EcdsaHostKey.ALGORITHM, blob, hash => Alter(kind, hostKey.Sign(hash)), BAD_SIGNATURE);
	}

	/// <summary>Changes one part of a valid ECDSA signature.</summary>
	private static byte[] Alter(string kind, byte[] signature)
	{
		PeerDataReader outer = new(signature);
		string name = outer.ReadText();
		PeerDataReader values = new(outer.ReadString());
		BigInteger r = new(values.ReadString().Span, isUnsigned: false, isBigEndian: true);
		BigInteger s = new(values.ReadString().Span, isUnsigned: false, isBigEndian: true);

		(r, s) = kind switch
		{
			"r zero" => (BigInteger.Zero, s),
			"s zero" => (r, BigInteger.Zero),
			"r order" => (_order, s),
			"s above" => (r, s + _order),
			"r negative" => (-r, s),
			_ => (r, s),
		};
		byte[] inner = kind switch
		{
			"redundant zero" => new PeerDataWriter().WriteString((byte[])[0, 0, .. r.ToByteArray(isUnsigned: true, isBigEndian: true)]).WriteMpint(s).ToArray(),
			"missing s" => new PeerDataWriter().WriteMpint(r).ToArray(),
			"trailing inside" => [.. new PeerDataWriter().WriteMpint(r).WriteMpint(s).ToArray(), 0],
			_ => new PeerDataWriter().WriteMpint(r).WriteMpint(s).ToArray(),
		};
		byte[] altered = new PeerDataWriter().WriteString(kind == "other name" ? "ecdsa-sha2-nistp384" : name).WriteString(inner).ToArray();

		return kind switch
		{
			"trailing after" => [.. altered, 0],
			"empty" => [],
			_ => altered,
		};
	}

	private static byte[] Hash(PeerSession session, PeerKexInit init, bool sutIsServer, byte[] blob)
	{
		byte[] fields =
		[
			.. KexPeer.Str(blob),
			.. KexPeer.Str(ToyKeyExchange.ClientValue.Span),
			.. KexPeer.Str(ToyKeyExchange.ServerValue.Span),
		];

		return KexPeer.ExchangeHash(HashAlgorithmName.SHA256, session, init, sutIsServer, fields, KexPeer.Str(ToyKeyExchange.SharedSecret.Span));
	}

	/// <summary>Runs a client under test up to the reply of the server, which carries the given key and signature.</summary>
	private static async Task<Task<SshTransport>> ReplyAsync(
		PeerSession session,
		string algorithm,
		byte[] blob,
		Func<byte[], byte[]> sign,
		ISshHostKeyVerifier verifier,
		TimeProvider? clock = null)
	{
		SshClientTransportOptions options = PeerSession.ClientOptions();
		options.Registry.PublicKeyAlgorithms.Add(algorithm == EcdsaHostKey.ALGORITHM ? SshEcdsaAlgorithm.NistP256 : SshRsaAlgorithm.Sha512);
		options.HostKeyVerifier = verifier;
		options.TimeProvider = clock ?? TimeProvider.System;
		Task<SshTransport> transport = session.StartClient(options);
		PeerKexInit init = KexPeer.Init(TestRegistry.KEY_EXCHANGE, algorithm);
		await session.ExchangeIdentificationAsync();
		await session.ExchangeKexInitAsync(init);
		await session.ExpectAsync(ToyKeyExchange.CLIENT_MESSAGE);
		await session.SendAsync(new PeerDataWriter()
			.WriteByte(ToyKeyExchange.SERVER_MESSAGE)
			.WriteString(blob)
			.WriteString(ToyKeyExchange.ServerValue.Span)
			.WriteString(sign(Hash(session, init, sutIsServer: false, blob)))
			.ToArray());

		return transport;
	}

	private static async Task<SshException> AssertRefusedAsync(PeerSession session, ISshHostKeyVerifier verifier, SshDisconnectReason reason)
	{
		using EcdsaHostKey hostKey = new();
		Task<SshTransport> transport = await ReplyAsync(session, EcdsaHostKey.ALGORITHM, hostKey.PublicKey.Blob.ToArray(), hash => hostKey.Sign(hash), verifier);

		await session.ExpectDisconnectAsync(reason);

		return await Assert.ThrowsAnyAsync<SshException>(() => transport);
	}

	private static IEnumerable<Exception> Causes(Exception exception)
	{
		for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
		{
			yield return cause;
		}
	}

	private static async Task AssertKeyRefusedAsync(
		PeerSession session,
		string algorithm,
		byte[] blob,
		Func<byte[], byte[]> sign,
		string cause,
		ISshHostKeyVerifier? verifier = null)
	{
		Task<SshTransport> transport = await ReplyAsync(session, algorithm, blob, sign, verifier ?? new RecordingVerifier());

		// Read directly, so that a NEWKEYS sent before the check would be seen.
		PeerDataReader disconnect = new(await session.ExpectAsync(SshMessageNumbers.DISCONNECT));
		disconnect.ReadByte();
		Assert.Equal((uint)SshDisconnectReason.KeyExchangeFailed, disconnect.ReadUInt32());
		SshException exception = await Assert.ThrowsAnyAsync<SshException>(() => transport);
		Assert.Equal(cause, exception.Message);
	}

	/// <summary>A verifier that answers when the test lets it.</summary>
	private sealed class GatedVerifier : ISshHostKeyVerifier
	{
		public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public TaskCompletionSource<SshHostKeyDecision> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
		{
			Asked.TrySetResult();

			return new SshHostKeyVerification { Decision = await Answer.Task.WaitAsync(cancellationToken) };
		}
	}
}
