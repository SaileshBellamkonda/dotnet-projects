// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.HostKeys.Dns.Doubles;

using static GoldBull.Ssh.HostKeys.Dns.Doubles.TestRecords;

namespace GoldBull.Ssh.HostKeys.Dns;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshfpTests : IDisposable
{
	private const string FULL_NAME = "server.example.test";
	private const string SHORT_NAME = "server";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public SshfpTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, true)]
	[Trait("Case", "TC-SSHFP-001")]
	public async Task StrictVerification_RefusesWithoutAskingTheFallback(bool strict, bool accepted)
	{
		using SshEcdsaPrivateKey hostKey = HostKey();
		AcceptingPolicy fallback = new();
		SshSshfpHostKeyVerifier verifier = new(new TestResolver(new IOException("no resolver")), options: new SshSshfpOptions { IsStrict = strict });

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(hostKey, verifier, Token, fallback);

		Assert.Equal(accepted, outcome.Accepted);
		Assert.Equal(accepted ? 1 : 0, fallback.Calls);
		Assert.Equal(accepted ? null : SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
	}

	[Fact]
	[Trait("Case", "TC-SSHFP-002")]
	public async Task ValidatedRecordOfTheKey_IsAccepted()
	{
		using SshEcdsaPrivateKey hostKey = HostKey();
		TestResolver resolver = new(For(hostKey.PublicKey));

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(hostKey, new SshSshfpHostKeyVerifier(resolver), Token);

		Assert.True(outcome.Accepted);
		Assert.Equal(FULL_NAME, Assert.Single(resolver.Asked));
	}

	[Theory]
	[InlineData("rsa", RSA_NUMBER)]
	[InlineData("dss", DSS_NUMBER)]
	[InlineData("ecdsa", ECDSA_NUMBER)]
	[Trait("Case", "TC-SSHFP-003")]
	public async Task AlgorithmNumber_MatchesItsKeyTypeOnly(string type, byte number)
	{
		SshPublicKey key = type switch { "rsa" => RsaKey(), "dss" => DssKey(), _ => EcdsaKey() };

		foreach (byte recorded in (byte[])[RSA_NUMBER, DSS_NUMBER, ECDSA_NUMBER])
		{
			SshHostKeyDecision decision = await DecideAsync(new SshSshfpHostKeyVerifier(new TestResolver(For(key, recorded))), key);

			Assert.Equal(recorded == number ? SshHostKeyDecision.Trusted : SshHostKeyDecision.Unknown, decision);
		}
	}

	[Fact]
	[Trait("Case", "TC-SSHFP-004")]
	public async Task RecordsThatMatchNoKey_RefuseBeforeTheNextPolicy()
	{
		using SshEcdsaPrivateKey hostKey = HostKey();
		AcceptingPolicy later = new();
		SshSshfpHostKeyVerifier verifier = new(
			new TestResolver(For(hostKey.PublicKey, matching: false)),
			options: new SshSshfpOptions { Order = SshSshfpOrder.DnsFirst });

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(hostKey, verifier, Token, later);

		SshHostKeyException refusal = Assert.IsType<SshHostKeyException>(outcome.ClientFailure);
		Assert.Equal(SshHostKeyDecision.Rejected, refusal.Decision);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
		Assert.Equal(0, later.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SSHFP-005")]
	public async Task UnvalidatedAnswer_GivesNoTrust() => await AssertNoTrustAsync(dnssec: false, secure: true);

	[Fact]
	[Trait("Case", "TC-SSHFP-006")]
	public async Task ValidationNotReceivedSecurely_CountsAsUnvalidated() => await AssertNoTrustAsync(dnssec: true, secure: false);

	// Offering the key of DNS or the key of the store, with the other source holding the other one.
	[Theory]
	[InlineData(SshSshfpOrder.LocalFirst, FULL_NAME, true, SshHostKeyDecision.Changed)]
	[InlineData(SshSshfpOrder.DnsFirst, FULL_NAME, true, SshHostKeyDecision.Trusted)]
	[InlineData(SshSshfpOrder.LocalFirst, FULL_NAME, false, SshHostKeyDecision.Trusted)]
	[InlineData(SshSshfpOrder.DnsFirst, FULL_NAME, false, SshHostKeyDecision.Rejected)]
	[InlineData(SshSshfpOrder.LocalFirst, SHORT_NAME, true, SshHostKeyDecision.Changed)]
	[InlineData(SshSshfpOrder.DnsFirst, SHORT_NAME, true, SshHostKeyDecision.Changed)]
	[InlineData(SshSshfpOrder.LocalFirst, SHORT_NAME, false, SshHostKeyDecision.Trusted)]
	[InlineData(SshSshfpOrder.DnsFirst, SHORT_NAME, false, SshHostKeyDecision.Trusted)]
	[Trait("Case", "TC-SSHFP-007")]
	public async Task ConfiguredOrder_Decides_AndShortNamesAreCheckedLocallyFirst(
		SshSshfpOrder order,
		string hostName,
		bool offerTheKeyOfDns,
		SshHostKeyDecision expected)
	{
		SshPublicKey stored = EcdsaKey();
		SshPublicKey published = EcdsaKey();
		SshSshfpHostKeyVerifier verifier = new(new TestResolver(For(published)), new LocalEntry(stored), new SshSshfpOptions { Order = order });

		SshHostKeyDecision decision = await DecideAsync(verifier, offerTheKeyOfDns ? published : stored, hostName);

		Assert.Equal(expected, decision);
	}

	[Theory]
	[InlineData(SshSshfpOrder.LocalFirst)]
	[InlineData(SshSshfpOrder.DnsFirst)]
	[Trait("Case", "TC-SSHFP-007")]
	public async Task LocalRevocation_WinsInEitherOrder(SshSshfpOrder order)
	{
		SshPublicKey key = EcdsaKey();
		SshSshfpHostKeyVerifier verifier = new(new TestResolver(For(key)), new LocalEntry(key, revoked: true), new SshSshfpOptions { Order = order });

		Assert.Equal(SshHostKeyDecision.Revoked, await DecideAsync(verifier, key));
	}

	[Theory]
	[InlineData(true, false, SshHostKeyDecision.Rejected)]
	[InlineData(false, true, SshHostKeyDecision.Trusted)]
	[Trait("Case", "TC-SSHFP-008")]
	public async Task Sha256_DecidesAlone(bool sha1Matches, bool sha256Matches, SshHostKeyDecision expected)
	{
		SshPublicKey key = EcdsaKey();
		TestResolver resolver = new(For(key, type: SHA1_TYPE, matching: sha1Matches), For(key, type: SHA256_TYPE, matching: sha256Matches));

		Assert.Equal(expected, await DecideAsync(new SshSshfpHostKeyVerifier(resolver), key));
	}

	[Fact]
	[Trait("Case", "TC-SSHFP-009")]
	public async Task UnknownFingerprintTypes_AreSkipped()
	{
		SshPublicKey key = EcdsaKey();
		SshSshfpRecord unknown = For(key) with { FingerprintType = 200 };
		SshSshfpHostKeyVerifier mixed = new(new TestResolver(unknown, For(key, matching: false), For(key)));
		SshSshfpHostKeyVerifier unknownOnly = new(new TestResolver(unknown));

		Assert.Equal(SshHostKeyDecision.Trusted, await DecideAsync(mixed, key));
		Assert.Equal(SshHostKeyDecision.Unknown, await DecideAsync(unknownOnly, key));
	}

	[Theory]
	[InlineData("times out")]
	[InlineData("fails")]
	[InlineData("has no record")]
	[Trait("Case", "TC-SSHFP-010")]
	public async Task ResolverWithoutAResult_LeavesTheKeyUnknown(string resolver)
	{
		using SshEcdsaPrivateKey hostKey = HostKey();
		TestResolver failing = resolver switch
		{
			"times out" => new TestResolver(new TimeoutException()),
			"fails" => new TestResolver(new IOException("no answer")),
			_ => new TestResolver(),
		};

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(hostKey, new SshSshfpHostKeyVerifier(failing), Token);

		AssertRefusedAsUnknown(outcome);
		Assert.Single(failing.Asked);
	}

	// A resolver that ignores its token must not hold the connection, and one answer must not be unbounded.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SSHFP-011")]
	public async Task Lookup_IsBoundedInTimeAndSize(bool tooMany)
	{
		SshPublicKey key = EcdsaKey();
		ISshSshfpResolver resolver = tooMany
			? new TestResolver([.. Enumerable.Repeat(For(key), 3)])
			: new SilentResolver();
		SshSshfpOptions options = new() { LookupTimeout = TimeSpan.FromMilliseconds(100), MaximumRecords = 2 };

		Assert.Equal(SshHostKeyDecision.Unknown, await DecideAsync(new SshSshfpHostKeyVerifier(resolver, options: options), key));
	}

	[Fact]
	[Trait("Case", "TC-SSHFP-011")]
	public async Task Lookup_CancelledByTheCaller_Throws()
	{
		using CancellationTokenSource stop = new(TimeSpan.FromMilliseconds(50));
		SshSshfpHostKeyVerifier verifier = new(new SilentResolver());
		SshPublicKey key = EcdsaKey();
		SshHostKeyContext context = new() { HostName = FULL_NAME, Port = 22, HostKey = key, Algorithm = key.KeyType };

		await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await verifier.VerifyAsync(context, stop.Token));
	}

	[Theory]
	[InlineData("192.0.2.10")]
	[InlineData("2001:db8::10")]
	[Trait("Case", "TC-SSHFP-012")]
	public async Task AnAddress_IsNotLookedUp(string address)
	{
		SshPublicKey key = EcdsaKey();
		TestResolver resolver = new(For(key));

		Assert.Equal(SshHostKeyDecision.Unknown, await DecideAsync(new SshSshfpHostKeyVerifier(resolver), key, address));
		Assert.Empty(resolver.Asked);
	}

	[Theory]
	[InlineData("rsa", RSA_NUMBER)]
	[InlineData("dss", DSS_NUMBER)]
	[InlineData("ecdsa", ECDSA_NUMBER)]
	[InlineData("certificate", null)]
	[Trait("Case", "TC-SSHFP-013")]
	public void RecordsToPublish_HoldTheNumberAndTheSha256Digest(string type, byte? number)
	{
		SshPublicKey key = type switch
		{
			"rsa" => RsaKey(),
			"dss" => DssKey(),
			"ecdsa" => EcdsaKey(),
			_ => new SshPublicKey { KeyType = "ecdsa-sha2-nistp256-cert-v01@openssh.com", Blob = EcdsaKey().Blob },
		};

		bool made = SshSshfpRecordWriter.TryCreateRecords(key, out IReadOnlyList<SshSshfpRecord> records);

		Assert.Equal(number is not null, made);

		if (number is not byte expected)
		{
			Assert.Empty(records);

			return;
		}

		SshSshfpRecord record = Assert.Single(records);
		Assert.Equal((expected, SHA256_TYPE), (record.Algorithm, record.FingerprintType));
		Assert.Equal(SHA256.HashData(key.Blob.Span), record.Fingerprint.ToArray());
	}

	public void Dispose() => _timeout.Dispose();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private static SshEcdsaPrivateKey HostKey() => new(ECDsa.Create(ECCurve.NamedCurves.nistP256));

	private static void AssertRefusedAsUnknown(HostKeyOutcome outcome)
	{
		SshHostKeyException refusal = Assert.IsType<SshHostKeyException>(outcome.ClientFailure);
		Assert.Equal(SshHostKeyDecision.Unknown, refusal.Decision);
		Assert.Equal(SshDisconnectReason.HostKeyNotVerifiable, outcome.Reason);
	}

	private async Task AssertNoTrustAsync(bool dnssec, bool secure)
	{
		using SshEcdsaPrivateKey hostKey = HostKey();
		TestResolver resolver = new(dnssec, secure, For(hostKey.PublicKey));

		HostKeyOutcome outcome = await HostKeyCheck.RunAsync(hostKey, new SshSshfpHostKeyVerifier(resolver), Token);

		AssertRefusedAsUnknown(outcome);
		Assert.Single(resolver.Asked);
	}

	private async Task<SshHostKeyDecision> DecideAsync(SshSshfpHostKeyVerifier verifier, SshPublicKey key, string hostName = FULL_NAME)
	{
		SshHostKeyContext context = new() { HostName = hostName, Port = 22, HostKey = key, Algorithm = key.KeyType };

		return (await verifier.VerifyAsync(context, Token)).Decision;
	}
}
