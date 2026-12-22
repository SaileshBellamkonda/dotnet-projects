// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Signers.CertificateStore.Doubles;

namespace GoldBull.Ssh.Signers.CertificateStore;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class CertificateStoreSignerTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CertificateStoreSignerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SIGNER-001")]
	public async Task ConsumerSigner_GetsTheDataAndTheAlgorithm_AndNoKeyCanBeTaken()
	{
		using ConsumerSigner signer = new();
		await using SignerHost host = await SignerHost.StartAsync(Token, signer.PublicKey);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		(string algorithm, byte[] data) = Assert.Single(signer.Requests);
		Assert.Equal("rsa-sha2-512", algorithm);
		PeerDataReader signed = new(data);
		Assert.NotEmpty(signed.ReadString().ToArray());
		Assert.Equal(50, signed.ReadByte());
		Assert.Equal("alice", signed.ReadText());
		Assert.Equal("ssh-connection", signed.ReadText());
		Assert.Equal("publickey", signed.ReadText());
		Assert.True(signed.ReadBoolean());
		Assert.Equal("rsa-sha2-512", signed.ReadText());
		Assert.Equal(signer.PublicKey.Blob.ToArray(), signed.ReadString().ToArray());
		Assert.Equal(["SignAsync", "get_Algorithms", "get_PublicKey"], typeof(ISshSigner).GetMethods().Select(method => method.Name).Order(StringComparer.Ordinal));
		Assert.Empty(typeof(ISshSigner).GetInterfaces());
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-002")]
	public async Task CancellationWhileSigning_EndsTheConnect_WithNothingSigned()
	{
		using ConsumerSigner key = new();
		WaitingSigner signer = new(key.PublicKey);
		SignerHost host = await SignerHost.StartAsync(Token, signer.PublicKey);
		Task<ISshConnection> connecting;

		await using (host)
		{
			using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
			connecting = host.ConnectAsync(signer, cancel.Token);
			await await Task.WhenAny(signer.Started, connecting);
			await cancel.CancelAsync();
			await ((Task)connecting).ContinueWith(static _ => { }, TaskScheduler.Default);
		}

		Assert.True(connecting.IsCanceled);
		Assert.DoesNotContain(host.Attempts, attempt => !attempt.IsQuery);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-003")]
	public async Task StoreSigner_RefusesAnAlgorithmItsKeyCannotSign()
	{
		using StoredCertificate certificate = StoredCertificate.Ecdsa();
		using SshCertificateStoreSigner signer = new(certificate.Thumbprint);

		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(async () => await signer.SignAsync("rsa-sha2-256", new byte[32], Token));

		Assert.Equal(SshKeyFailure.AlgorithmNotSupported, failure.Failure);
		Assert.Equal(["ecdsa-sha2-nistp256"], signer.Algorithms);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-004")]
	public async Task OnlyTheAlgorithmsTheSignerStates_AreAskedFor()
	{
		using ConsumerSigner signer = new("rsa-sha2-256");
		await using SignerHost host = await SignerHost.StartAsync(Token, signer.PublicKey);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.Equal("rsa-sha2-256", Assert.Single(signer.Requests).Algorithm);
		Assert.All(host.Attempts, attempt => Assert.Equal("rsa-sha2-256", attempt.Algorithm));
	}

	[Theory]
	[InlineData("rsa")]
	[InlineData("ecdsa")]
	[Trait("Case", "TC-SIGNER-005")]
	public async Task StoredCertificateKey_Authenticates(string type)
	{
		using StoredCertificate certificate = type == "rsa" ? StoredCertificate.Rsa() : StoredCertificate.Ecdsa();
		await using SignerHost host = await SignerHost.StartAsync(Token, certificate.PublicKey);
		using SshCertificateStoreSigner signer = new(certificate.Thumbprint);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.Equal(certificate.PublicKey.Blob.ToArray(), signer.PublicKey.Blob.ToArray());
		Assert.Contains(host.Attempts, attempt => !attempt.IsQuery);
	}

	[Theory]
	[InlineData("rsa")]
	[InlineData("ecdsa")]
	[Trait("Case", "TC-SIGNER-006")]
	public async Task KeyThatCannotBeExported_Authenticates(string type)
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows marks a stored key as not exportable.");
		using StoredCertificate certificate = type == "rsa" ? StoredCertificate.Rsa(exportable: false) : StoredCertificate.Ecdsa(exportable: false);
		await using SignerHost host = await SignerHost.StartAsync(Token, certificate.PublicKey);
		using SshCertificateStoreSigner signer = new(certificate.Thumbprint);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.Contains(host.Attempts, attempt => !attempt.IsQuery);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-007")]
	public void UnknownThumbprint_IsAMissingKey_ThatNamesIt()
	{
		string thumbprint = new('A', 40);

		SshKeyException failure = Assert.Throws<SshKeyException>(() => new SshCertificateStoreSigner(thumbprint));

		Assert.Equal(SshKeyFailure.KeyNotFound, failure.Failure);
		Assert.Contains(thumbprint, failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-008")]
	public void CertificateWithoutAPrivateKey_IsAMissingKey()
	{
		using StoredCertificate certificate = StoredCertificate.WithoutPrivateKey();

		SshKeyException failure = Assert.Throws<SshKeyException>(() => new SshCertificateStoreSigner(certificate.Thumbprint));

		Assert.Equal(SshKeyFailure.KeyNotFound, failure.Failure);
		Assert.Contains(certificate.Thumbprint, failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-009")]
	public async Task OnlyTheConfiguredCertificate_IsOffered()
	{
		using StoredCertificate configured = StoredCertificate.Ecdsa();
		using StoredCertificate other = StoredCertificate.Ecdsa();
		await using SignerHost host = await SignerHost.StartAsync(Token, configured.PublicKey, other.PublicKey);
		using SshCertificateStoreSigner signer = new(configured.Thumbprint);

		await using ISshConnection connection = await host.ConnectAsync(signer, Token);

		Assert.NotEmpty(host.Attempts);
		Assert.All(host.Attempts, attempt => Assert.Equal(configured.PublicKey.Blob.ToArray(), attempt.PublicKey.Blob.ToArray()));
	}

	public void Dispose() => _timeout.Dispose();
}
