// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Certificates.Types;
using GoldBull.Ssh.TestKit.InMemory;
using GoldBull.Ssh.TestKit.Peers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>Composite keys of ML-DSA-87 and ECDSA P-384 (draft-ietf-sshm-composite-sigs-01).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CompositeSignatureTests : IDisposable
{
	private const string NAME = "ssh-mldsa87-p384";
	private const string NO_MLDSA = "The platform has no ML-DSA.";
	private const string LABEL = "COMPSIG-MLDSA87-ECDSA-P384-SHA512";
	private const int ML_DSA_KEY = 2592;
	private const int ML_DSA_SIGNATURE = 4627;

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CompositeSignatureTests()
	{
		Assert.SkipUnless(MLDsa.IsSupported, NO_MLDSA);
		_cts.CancelAfter(TimeSpan.FromSeconds(30));
	}

	private CancellationToken Token => _cts.Token;

	public void Dispose() => _cts.Dispose();

	[Fact]
	[Trait("Case", "TC-PQ-009")]
	public void PublicKey_IsTheMlDsaKeyThenThePoint()
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();

		byte[] value = Wire.Value(key.PublicKey.Blob, NAME);

		Assert.Equal(2693, value.Length);
		Assert.Equal(97u, BinaryPrimitives.ReadUInt32BigEndian(value.AsSpan(ML_DSA_KEY)));
		Assert.Equal(4, value[ML_DSA_KEY + sizeof(uint)]);
	}

	[Fact]
	[Trait("Case", "TC-PQ-010")]
	public async Task PrivateKey_GoesToAnAgentAsSeedAndScalar()
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] publicValue = Wire.Value(key.PublicKey.Blob, NAME);

		PeerDataReader fields = new(key.ExportAgentPrivateKey());
		Assert.Equal(publicValue, fields.ReadString().ToArray());
		AssertSecretMatches(fields.ReadString(), publicValue);
		Assert.Equal(0, fields.Remaining);
		byte[] message = new PeerDataWriter()
			.WriteByte(17)
			.WriteString(NAME)
			.WriteRaw(key.ExportAgentPrivateKey().ToArray())
			.WriteString("composite")
			.ToArray();
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
		await using InMemoryCarrier mine = client;
		await using SshAgent agent = new(Ends.Registry(provider));
		Task serving = agent.ServeAsync(server, Token);

		await mine.Stream.WriteAsync(Wire.String(message), Token);
		byte[] answer = new byte[5];
		await mine.Stream.ReadExactlyAsync(answer, Token);

		Assert.Equal((byte[])[0, 0, 0, 1, 6], answer);
		Assert.False(serving.IsFaulted);
	}

	[Fact]
	[Trait("Case", "TC-PQ-011")]
	public async Task Signature_CoversTheCompositeMessage()
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] message = "a fixed message"u8.ToArray();

		(byte[] mlDsaKey, byte[] point) = Parts(key.PublicKey.Blob);
		(byte[] mlDsaSignature, byte[] ecdsaSignature) = SignatureParts((await key.SignAsync(NAME, message, Token)).ToArray());
		byte[] composed =
		[
			.. Encoding.ASCII.GetBytes("CompositeAlgorithmSignatures2025"),
			.. Encoding.ASCII.GetBytes(LABEL),
			0,
			.. SHA512.HashData(message),
		];

		using MLDsa mlDsa = MLDsa.ImportMLDsaPublicKey(MLDsaAlgorithm.MLDsa87, mlDsaKey);
		Assert.True(mlDsa.VerifyData(composed, mlDsaSignature, Encoding.ASCII.GetBytes(LABEL)));
		using ECDsa ecdsa = ECDsa.Create(new ECParameters
		{
			Curve = ECCurve.NamedCurves.nistP384,
			Q = new ECPoint { X = point[1..49], Y = point[49..] },
		});
		Assert.True(ecdsa.VerifyData(composed, ecdsaSignature, HashAlgorithmName.SHA384));
	}

	[Fact]
	[Trait("Case", "TC-PQ-012")]
	public async Task Signature_IsOneStringOfBothParts()
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();

		byte[] value = Wire.Value(await key.SignAsync(NAME, "data"u8.ToArray(), Token), NAME);

		PeerDataReader numbers = new(value.AsMemory(ML_DSA_SIGNATURE));
		Assert.InRange(numbers.ReadString().Length, 1, 49);
		Assert.InRange(numbers.ReadString().Length, 1, 49);
		Assert.Equal(0, numbers.Remaining);
	}

	[Theory]
	[InlineData("none", true)]
	[InlineData("ml-dsa", false)]
	[InlineData("r", false)]
	[InlineData("ecdsa of another message", false)]
	[Trait("Case", "TC-PQ-013")]
	[Trait("Case", "TC-PQ-014")]
	public async Task BothHalves_HaveToVerify(string change, bool accepted)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		byte[] value = Wire.Value(await key.SignAsync(NAME, data, Token), NAME);

		if (change == "ml-dsa")
		{
			value[100] ^= 1;
		}
		else if (change == "r")
		{
			value[ML_DSA_SIGNATURE + sizeof(uint) + 10] ^= 1;
		}
		else if (change == "ecdsa of another message")
		{
			byte[] other = Wire.Value(await key.SignAsync(NAME, "other"u8.ToArray(), Token), NAME);
			value = [.. value[..ML_DSA_SIGNATURE], .. other[ML_DSA_SIGNATURE..]];
		}

		Assert.Equal(accepted, Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, value)));
	}

	[Theory]
	[InlineData(2692)]
	[InlineData(2694)]
	[Trait("Case", "TC-PQ-015")]
	public void KeyOfAnotherLength_IsMalformed(int length)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] value = Wire.Value(key.PublicKey.Blob, NAME);
		Array.Resize(ref value, length);

		Assert.True(Ends.Registry(provider).KeyTypes.TryGet(NAME, out ISshKeyType? type));
		Assert.True(type.IsValidPublicKey(key.PublicKey.Blob.Span));
		Assert.False(type.IsValidPublicKey(Wire.Blob(NAME, value)));
	}

	[Theory]
	[InlineData("short")]
	[InlineData("trailing")]
	[InlineData("negative r")]
	[InlineData("padded r")]
	[InlineData("zero s")]
	[InlineData("r too long")]
	[InlineData("no numbers")]
	[Trait("Case", "TC-PQ-015")]
	public async Task MalformedSignature_IsRejected(string fault)
	{
		using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER));
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] data = "data"u8.ToArray();
		byte[] value = Wire.Value(await key.SignAsync(NAME, data, Token), NAME);
		PeerDataReader numbers = new(value.AsMemory(ML_DSA_SIGNATURE));
		byte[] r = numbers.ReadString().ToArray();
		byte[] s = numbers.ReadString().ToArray();
		byte[] changed = fault switch
		{
			"short" => value[..(ML_DSA_SIGNATURE - 1)],
			"trailing" => [.. value, 0],
			"padded r" => [.. value[..ML_DSA_SIGNATURE], .. Wire.String([0, .. r]), .. Wire.String(s)],
			"zero s" => [.. value[..ML_DSA_SIGNATURE], .. Wire.String(r), .. Wire.String([])],
			"r too long" => [.. value[..ML_DSA_SIGNATURE], .. Wire.String([1, .. new byte[48]]), .. Wire.String(s)],
			"no numbers" => value[..ML_DSA_SIGNATURE],
			_ => [.. value[..ML_DSA_SIGNATURE], .. Wire.String([0x80, .. r]), .. Wire.String(s)],
		};

		Assert.True(Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, value)));
		Assert.False(Algorithm(provider).Verify(key.PublicKey, data, Wire.Blob(NAME, changed)));
	}

	[Fact]
	[Trait("Case", "TC-PQ-016")]
	public void ComponentKeys_AreNewAndCannotBeGiven()
	{
		using SshCompositePrivateKey first = SshCompositePrivateKey.Generate();
		using SshCompositePrivateKey second = SshCompositePrivateKey.Generate();
		using MLDsa plain = MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa87);

		(byte[] firstMlDsa, byte[] firstPoint) = Parts(first.PublicKey.Blob);
		(byte[] secondMlDsa, byte[] secondPoint) = Parts(second.PublicKey.Blob);

		Assert.NotEqual(firstMlDsa, secondMlDsa);
		Assert.NotEqual(firstPoint, secondPoint);
		Assert.NotEqual(firstMlDsa, plain.ExportMLDsaPublicKey());
		Assert.Empty(typeof(SshCompositePrivateKey).GetConstructors());
		Assert.All(
			typeof(SshCompositePrivateKey).GetMethods(BindingFlags.Public | BindingFlags.Static),
			factory => Assert.Empty(factory.GetParameters()));
	}

	[Fact]
	[Trait("Case", "TC-PQ-017")]
	public async Task AuditEvents_NameTheKeyByFingerprint()
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		RecordingSigner signer = new(key);
		using SshMlDsaPrivateKey host = new(MLDsa.GenerateKey(MLDsaAlgorithm.MLDsa65));
		MemorySink sink = new();
		InMemoryCarrierConnector connector = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			host,
			builder =>
			{
				builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER).AddCompositeSignatures(Ends.OWNER));
				builder.UsePublicKeyVerifier(Ends.OWNER, new OneKey(key.PublicKey.Blob));
				builder.ConfigureGovernance(governance =>
				{
					governance.AddAuditTrail(Ends.OWNER);
					governance.AddAuditSink(Ends.OWNER, "memory", sink);
				});
			},
			Token);
		await using LibraryClient client = new(connector, builder => builder.ConfigureAlgorithms(algorithms => algorithms.AddMlDsa(Ends.OWNER).AddCompositeSignatures(Ends.OWNER)));

		for (int attempt = 0; attempt < 2; attempt++)
		{
			await using ISshConnection connection = await client.ConnectAsync([new SshPublicKeyAuthenticationMethod(signer)], Token);
		}

		while (sink.Events.Count(seen => seen.Type == SshAuditEventTypes.AUTHENTICATION) < 2)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(20), Token);
		}

		string fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(key.PublicKey.Blob.Span)).TrimEnd('=');
		string[] values =
		[
			.. sink.Events.SelectMany(seen => seen.Properties.Values.Concat(
				new[] { seen.KeyFingerprint, seen.UserName, seen.Method, seen.Action, seen.Target }.OfType<string>())),
		];
		Assert.Contains(values, value => value.Contains(fingerprint, StringComparison.Ordinal));
		Assert.All(signer.Signatures, signature =>
		{
			byte[] start = Wire.Value(signature, NAME)[..30];
			Assert.DoesNotContain(values, value => value.Contains(Convert.ToBase64String(start), StringComparison.Ordinal));
			Assert.DoesNotContain(values, value => value.Contains(Convert.ToHexString(start), StringComparison.OrdinalIgnoreCase));
		});
	}

	[Fact]
	[Trait("Case", "TC-PQ-018")]
	[Trait("Category", "Pending")]
	public async Task Certificate_HoldsTheKeyInOneString_AndAuthenticates()
	{
		const string TYPE = "ssh-mldsa87-p384-cert";
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		using SshEcdsaPrivateKey host = TestKeys.Ecdsa();
		using SshEcdsaPrivateKey authority = TestKeys.Ecdsa();
		byte[] composite = Wire.Value(key.PublicKey.Blob, NAME);
		byte[] signed = new PeerDataWriter()
			.WriteString(TYPE)
			.WriteString(RandomNumberGenerator.GetBytes(32))
			.WriteString(composite)
			.WriteUInt64(1)
			.WriteUInt32(1)
			.WriteString("composite")
			.WriteString(Wire.String(Encoding.ASCII.GetBytes(Ends.USER)))
			.WriteUInt64(0)
			.WriteUInt64(ulong.MaxValue)
			.WriteString(Array.Empty<byte>())
			.WriteString(Array.Empty<byte>())
			.WriteString(Array.Empty<byte>())
			.WriteString(authority.PublicKey.Blob.ToArray())
			.ToArray();
		ReadOnlyMemory<byte> signature = await authority.SignAsync("ecdsa-sha2-nistp256", signed, Token);
		byte[] blob = [.. signed, .. Wire.String(signature.Span)];
		SshCertificate certificate = SshCertificate.Parse(blob);
		SshCertificateTrustOptions trust = new();
		trust.Authorities.Add(new SshCertificateAuthority { PublicKey = authority.PublicKey, AllowsAnyPrincipal = true });
		trust.KeyTypes.Add(TYPE);
		InMemoryCarrierConnector connector = new();
		await using LibraryServer server = await LibraryServer.StartAsync(
			connector,
			host,
			builder =>
			{
				builder.ConfigureAlgorithms(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER).AddCertificates(Ends.OWNER));
				builder.UsePublicKeyVerifier(Ends.OWNER, new SshCertificatePublicKeyVerifier(trust));
			},
			Token);
		await using LibraryClient client = new(connector, builder => builder.ConfigureAlgorithms(
			algorithms => algorithms.AddCompositeSignatures(Ends.OWNER).AddCertificates(Ends.OWNER)));
		using SshCertificatePrivateKey certified = new(certificate, key);

		await using ISshConnection connection = await client.ConnectAsync([new SshPublicKeyAuthenticationMethod(certified)], Token);

		Assert.Equal(Ends.USER, connection.UserName);
	}

	private static ISshPublicKeyAlgorithm Algorithm(ServiceProvider provider)
	{
		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet(NAME, out ISshPublicKeyAlgorithm? algorithm));

		return algorithm;
	}

	private static (byte[] MlDsa, byte[] Point) Parts(ReadOnlyMemory<byte> blob)
	{
		byte[] value = Wire.Value(blob, NAME);
		PeerDataReader point = new(value.AsMemory(ML_DSA_KEY));

		return (value[..ML_DSA_KEY], point.ReadString().ToArray());
	}

	private static (byte[] MlDsa, byte[] Ecdsa) SignatureParts(byte[] signature)
	{
		byte[] value = Wire.Value(signature, NAME);
		PeerDataReader numbers = new(value.AsMemory(ML_DSA_SIGNATURE));
		byte[] fixedForm = [.. Wire.Fixed(numbers.ReadString().Span, 48), .. Wire.Fixed(numbers.ReadString().Span, 48)];

		return (value[..ML_DSA_SIGNATURE], fixedForm);
	}

	/// <summary>The private value is the seed of the ML-DSA key and then <c>mpint d</c>, and both belong to the public value.</summary>
	private static void AssertSecretMatches(ReadOnlyMemory<byte> secretValue, byte[] publicValue)
	{
		byte[] secret = secretValue.ToArray();
		PeerDataReader scalar = new(secret.AsMemory(32));
		byte[] d = Wire.Fixed(scalar.ReadString().Span, 48);
		Assert.Equal(0, scalar.Remaining);
		using MLDsa mlDsa = MLDsa.ImportMLDsaPrivateSeed(MLDsaAlgorithm.MLDsa87, secret[..32]);
		Assert.Equal(publicValue[..ML_DSA_KEY], mlDsa.ExportMLDsaPublicKey());
		byte[] point = publicValue[(ML_DSA_KEY + sizeof(uint))..];
		using ECDsa ecdsa = ECDsa.Create(new ECParameters
		{
			Curve = ECCurve.NamedCurves.nistP384,
			D = d,
			Q = new ECPoint { X = point[1..49], Y = point[49..] },
		});
		Assert.Equal(48, d.Length);
	}
}
