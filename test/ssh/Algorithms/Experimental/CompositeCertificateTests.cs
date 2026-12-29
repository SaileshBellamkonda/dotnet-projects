// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Algorithms.Experimental.Doubles;
using GoldBull.Ssh.Certificates.Types;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>Certificates of composite keys (draft-ietf-sshm-composite-sigs-01 section 5).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CompositeCertificateTests : IDisposable
{
	private const string NAME = "ssh-mldsa87-p384";
	private const string TYPE = SshCertificateAlgorithmNames.MLDSA87_P384;

	private readonly CancellationTokenSource _cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SshEcdsaPrivateKey _authority = TestKeys.Ecdsa();

	public CompositeCertificateTests()
	{
		Assert.SkipUnless(MLDsa.IsSupported, "The platform has no ML-DSA.");
		_cts.CancelAfter(TimeSpan.FromSeconds(30));
	}

	private CancellationToken Token => _cts.Token;

	public void Dispose()
	{
		_authority.Dispose();
		_cts.Dispose();
	}

	// The certificate package takes the composite type from a registry that already holds the composite key, and only so.
	[Theory]
	[InlineData("composite first", true)]
	[InlineData("certificates first", false)]
	[InlineData("certificates alone", false)]
	[Trait("Case", "TC-PQ-018")]
	public async Task CertificateType_IsAddedOnlyAfterTheCompositeKey(string order, bool added)
	{
		await using ServiceProvider provider = Ends.With(algorithms =>
		{
			if (order == "composite first")
			{
				algorithms.AddCompositeSignatures(Ends.OWNER).AddCertificates(Ends.OWNER);
			}
			else if (order == "certificates first")
			{
				algorithms.AddCertificates(Ends.OWNER).AddCompositeSignatures(Ends.OWNER);
			}
			else
			{
				algorithms.AddCertificates(Ends.OWNER);
			}
		});

		Assert.Equal(added, Ends.Registry(provider).KeyTypes.TryGet(TYPE, out _));
		Assert.Equal(added, Ends.Registry(provider).PublicKeyAlgorithms.TryGet(TYPE, out _));
	}

	[Fact]
	[Trait("Case", "TC-PQ-018")]
	public async Task Certificate_IsRefusedWhereTheTrustDoesNotNameItsType()
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] blob = await IssueAsync(Wire.Value(key.PublicKey.Blob, NAME));
		SshCertificateTrustOptions trust = Trust();
		SshPublicKeyAttempt attempt = new()
		{
			UserName = Ends.USER,
			PublicKey = new SshPublicKey { KeyType = TYPE, Blob = blob },
			Algorithm = TYPE,
		};

		Assert.False((await new SshCertificatePublicKeyVerifier(trust).VerifyAsync(attempt, Token)).Accepted);
		trust.KeyTypes.Add(TYPE);
		Assert.True((await new SshCertificatePublicKeyVerifier(trust).VerifyAsync(attempt, Token)).Accepted);
	}

	[Theory]
	[InlineData("short")]
	[InlineData("long")]
	[InlineData("off the curve")]
	[InlineData("data after the point")]
	[Trait("Case", "TC-PQ-018")]
	public async Task CompositeKeyThatIsNotSound_IsNotWellFormed(string fault)
	{
		using SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] composite = Wire.Value(key.PublicKey.Blob, NAME);

		switch (fault)
		{
			case "short":
				composite = composite[..^1];
				break;
			case "long":
				composite = [.. composite, 0];
				break;
			case "off the curve":
				composite[^1] ^= 0x01;
				break;
			default:
				// The point says it is one byte shorter than what is there.
				composite[^98] = 96;
				break;
		}

		byte[] blob = await IssueAsync(composite);

		SshKeyException failure = Assert.Throws<SshKeyException>(() => SshCertificate.Parse(blob));

		Assert.Equal(SshKeyFailure.Malformed, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-PQ-018")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The pair owns the key, and the agent the ends it gets.")]
	public async Task PrivateForm_IsTheCertificateAndTheCompositeKey_AndAnAgentSignsWithIt()
	{
		SshCompositePrivateKey key = SshCompositePrivateKey.Generate();
		byte[] blob = await IssueAsync(Wire.Value(key.PublicKey.Blob, NAME));
		byte[] plain = key.ExportAgentPrivateKey().ToArray();
		PeerDataReader reader = new(plain);
		_ = reader.ReadString();
		byte[] secret = reader.ReadString().ToArray();
		using SshCertificatePrivateKey certified = new(SshCertificate.Parse(blob), key);

		byte[] fields = certified.ExportAgentPrivateKey().ToArray();

		Assert.Equal([.. Wire.String(blob), .. Wire.String(secret)], fields);
		await using ServiceProvider provider = Ends.With(algorithms => algorithms.AddCompositeSignatures(Ends.OWNER).AddCertificates(Ends.OWNER));
		await using SshAgent agent = new(Ends.Registry(provider));
		InProcessAgent connector = new(agent, Token);
		await AddAsync(connector, [17, .. new PeerDataWriter().WriteString(TYPE).ToArray(), .. fields, .. Wire.String("composite"u8)]);
		await using SshAgentClient client = new(connector);
		SshAgentIdentity identity = Assert.Single(await client.GetIdentitiesAsync(Token));
		ReadOnlyMemory<byte> data = "data"u8.ToArray();

		ReadOnlyMemory<byte> signature = await identity.SignAsync(TYPE, data, Token);

		Assert.True(Ends.Registry(provider).PublicKeyAlgorithms.TryGet(TYPE, out ISshPublicKeyAlgorithm? algorithm));
		Assert.True(algorithm.Verify(identity.PublicKey, data.Span, signature.Span));
		Assert.False(algorithm.Verify(identity.PublicKey, "other"u8, signature.Span));
	}

	private async Task AddAsync(InProcessAgent agent, byte[] request)
	{
		await using InMemoryCarrier carrier = agent.Open();
		await carrier.Stream.WriteAsync(Wire.String(request), Token);
		byte[] reply = new byte[5];
		await carrier.Stream.ReadExactlyAsync(reply, Token);

		Assert.Equal([0, 0, 0, 1, 6], reply);
	}

	private SshCertificateTrustOptions Trust()
	{
		SshCertificateTrustOptions trust = new();
		trust.Authorities.Add(new SshCertificateAuthority { PublicKey = _authority.PublicKey, AllowsAnyPrincipal = true });

		return trust;
	}

	// A user certificate of the composite value, signed by the authority.
	private async Task<byte[]> IssueAsync(byte[] composite)
	{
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
			.WriteString(_authority.PublicKey.Blob.ToArray())
			.ToArray();
		ReadOnlyMemory<byte> signature = await _authority.SignAsync("ecdsa-sha2-nistp256", signed, Token);

		return [.. signed, .. Wire.String(signature.Span)];
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client and the agent dispose the ends they get.")]
	private sealed class InProcessAgent(SshAgent agent, CancellationToken cancellationToken) : ISshAgentConnector
	{
		public InMemoryCarrier Open()
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair();
			_ = agent.ServeAsync(server, cancellationToken);

			return client;
		}

		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshDuplex>(Open());
	}
}
