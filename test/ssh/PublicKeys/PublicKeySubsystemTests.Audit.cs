// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.PublicKeys.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.PublicKeys;

public sealed partial class PublicKeySubsystemTests
{
	[Fact]
	[Trait("Case", "TC-PKSUB-037")]
	public async Task AddAndRemove_AreRecorded_WithTheFingerprintOnly()
	{
		KeyAuditRecorder audit = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit));
		SshPublicKey key = TestKeys.Make();
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await client.AddAsync(new SshAuthorizedKey { Key = key }, cancellationToken: Token);
		await client.ListAsync(cancellationToken: Token);
		await client.RemoveAsync(key, cancellationToken: Token);

		Assert.Equal(["add", "remove"], audit.Keys.Select(static item => item.Action));
		Assert.All(audit.Keys, item =>
		{
			Assert.Equal(SshAuditOutcome.Success, item.Outcome);
			Assert.Equal("alice", item.UserName);
			Assert.Equal(FingerprintOf(key.Blob.Span), item.KeyFingerprint);
			Assert.NotNull(item.ConnectionId);
			Assert.NotNull(item.RemoteEndPoint);
			Assert.NotEqual(default, item.Time);
			Assert.Null(item.Target);
			Assert.Empty(item.Properties);
		});
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-038")]
	public async Task RefusedAndFailedChanges_AreRecorded_WithTheirStatus()
	{
		KeyAuditRecorder audit = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit, options => options.MaximumKeysPerUser = 2));
		SshPublicKey preset = TestKeys.Make();
		SshPublicKey mine = TestKeys.Make();
		SshPublicKey missing = TestKeys.Make();
		SshPublicKey extra = TestKeys.Make();
		host.Keys.Seed("alice", preset, "admin", new SshAuthorizedKeyOption("shell", string.Empty, true));
		host.Keys.Seed("alice", mine);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.AccessDenied, client.RemoveAsync(preset, cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.StorageExceeded, client.AddAsync(new SshAuthorizedKey { Key = extra }, cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.KeyAlreadyPresent, client.AddAsync(new SshAuthorizedKey { Key = mine }, cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.KeyNotFound, client.RemoveAsync(missing, cancellationToken: Token));

		Assert.Equal(
			[
				("remove", SshAuditOutcome.Denied, "AccessDenied", FingerprintOf(preset.Blob.Span)),
				("add", SshAuditOutcome.Denied, "StorageExceeded", FingerprintOf(extra.Blob.Span)),
				("add", SshAuditOutcome.Failure, "KeyAlreadyPresent", FingerprintOf(mine.Blob.Span)),
				("remove", SshAuditOutcome.Failure, "KeyNotFound", FingerprintOf(missing.Blob.Span)),
			],
			audit.Keys.Select(static item => (item.Action!, item.Outcome, item.Properties["status"], item.KeyFingerprint!)));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-039")]
	public async Task MalformedRequest_IsRecordedAsAFailure()
	{
		KeyAuditRecorder audit = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit));
		SubsystemWire wire = await host.OpenWireAsync(await host.ConnectAsync(Token), Token);
		await wire.ExchangeVersionsAsync(2, Token);

		// An add request that ends after its algorithm name.
		await wire.SendAsync("add", Token, fields => fields.WriteString(TestKeys.ALGORITHM));

		Assert.Equal(SshPublicKeyStatus.GeneralFailure, await wire.ReadStatusAsync(Token));
		SshAuditEvent recorded = Assert.Single(audit.Keys);
		Assert.Equal(("add", SshAuditOutcome.Failure), (recorded.Action, recorded.Outcome));
		Assert.Null(recorded.KeyFingerprint);
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-040")]
	public async Task StoreThatFails_IsRecordedAsAFailureAfterTheAttempt()
	{
		KeyAuditRecorder audit = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit, static options => options.KeyStore = new ReadOnlyKeyStore()));
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.GeneralFailure, client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token));

		Assert.Equal([SshAuditOutcome.Success, SshAuditOutcome.Failure], audit.Keys.Select(static item => item.Outcome));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-041")]
	public async Task EventThatCannotBeTaken_RefusesTheChange()
	{
		KeyAuditRecorder audit = new() { Refuses = true };
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit));
		SshPublicKey kept = TestKeys.Make();
		host.Keys.Seed("alice", kept);
		SshPublicKeyClient client = await host.OpenClientAsync(Token);

		await AssertStatusAsync(SshPublicKeyStatus.GeneralFailure, client.AddAsync(new SshAuthorizedKey { Key = TestKeys.Make() }, cancellationToken: Token));
		await AssertStatusAsync(SshPublicKeyStatus.GeneralFailure, client.RemoveAsync(kept, cancellationToken: Token));

		Assert.Equal(kept.Blob.ToArray(), Assert.Single(host.Keys.Of("alice")).Key.Blob.ToArray());
		Assert.Single(await client.ListAsync(cancellationToken: Token));
	}

	[Fact]
	[Trait("Case", "TC-PKSUB-042")]
	public async Task CertificateChanges_AreRecorded_WithTheirNamespace()
	{
		KeyAuditRecorder audit = new();
		await using PublicKeyHost host = await PublicKeyHost.StartAsync(Token, Audited(audit, options =>
		{
			options.AccessPolicy = new AccessPolicy();
			options.CertificateFormats.Add(FORMAT);
		}));
		SshPublicKeyClient client = await host.OpenClientAsync(Token, version: 3);
		SshPublicKeyCertificate certificate = Certificate();

		await client.AddCertificateAsync(certificate, cancellationToken: Token);
		await client.RemoveCertificateAsync(certificate, Token);
		await AssertStatusAsync(SshPublicKeyStatus.CertificateNotFound, client.RemoveCertificateAsync(certificate, Token));
		await AssertStatusAsync(SshPublicKeyStatus.CannotCreateNamespace, client.AddCertificateAsync(Certificate(certificateNamespace: "new"), cancellationToken: Token));

		string fingerprint = FingerprintOf(certificate.Blob.Span);
		Assert.Equal(
			[
				("add-certificate", SshAuditOutcome.Success, "ssh", fingerprint),
				("remove-certificate", SshAuditOutcome.Success, "ssh", fingerprint),
				("remove-certificate", SshAuditOutcome.Failure, "ssh", fingerprint),
				("add-certificate", SshAuditOutcome.Denied, "new", fingerprint),
			],
			audit.Keys.Select(static item => (item.Action!, item.Outcome, item.Target!, item.KeyFingerprint!)));
	}

	private static string FingerprintOf(ReadOnlySpan<byte> blob) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

	private static PublicKeyHostSettings Audited(KeyAuditRecorder audit, Action<SshPublicKeySubsystemOptions>? subsystem = null) => new()
	{
		Subsystem = subsystem,
		Server = (server, _) => server.Services.AddSingleton<ISshAuditRecorder>(audit),
	};
}
