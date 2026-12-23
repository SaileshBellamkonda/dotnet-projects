// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Signers.CertificateStore.Doubles;

namespace GoldBull.Ssh.Signers.CertificateStore;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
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
	[InlineData("ecdsa-384")]
	[InlineData("ecdsa-521")]
	[Trait("Case", "TC-SIGNER-005")]
	public async Task StoredCertificateKey_Authenticates(string type)
	{
		using StoredCertificate certificate = type switch
		{
			"rsa" => StoredCertificate.Rsa(),
			"ecdsa-384" => StoredCertificate.Ecdsa(curve: ECCurve.NamedCurves.nistP384),
			"ecdsa-521" => StoredCertificate.Ecdsa(curve: ECCurve.NamedCurves.nistP521),
			_ => StoredCertificate.Ecdsa(),
		};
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

	// What a certificate viewer shows can be spaced, in lower case and start with a left-to-right mark.
	[Fact]
	[Trait("Case", "TC-SIGNER-020")]
	public void Thumbprint_IsReadAsAViewerShowsIt()
	{
		using StoredCertificate certificate = StoredCertificate.Ecdsa();
		string shown = '\u200E' + string.Join(' ', certificate.Thumbprint.Chunk(2).Select(static pair => string.Concat(pair.Select(char.ToLowerInvariant))));

		using SshCertificateStoreSigner signer = new(shown);

		Assert.Equal(certificate.PublicKey.Blob.ToArray(), signer.PublicKey.Blob.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-021")]
	public void MachinePersonalStore_OnLinux_CannotBeOpened()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Only Linux has no personal store for the machine.");

		SshKeyException failure = Assert.Throws<SshKeyException>(
			() => new SshCertificateStoreSigner(new string('A', 40), StoreName.My, StoreLocation.LocalMachine));

		Assert.Equal(SshKeyFailure.DeviceUnavailable, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-SIGNER-022")]
	public async Task CancelledOrDisposedSigner_DoesNotSign()
	{
		using StoredCertificate certificate = StoredCertificate.Ecdsa();
		SshCertificateStoreSigner signer = new(certificate.Thumbprint);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], new CancellationToken(canceled: true)));
		signer.Dispose();
		signer.Dispose();

		await Assert.ThrowsAsync<ObjectDisposedException>(async () => await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token));
	}

	// The signer takes one signature at a time; callers may still ask at once.
	[Fact]
	[Trait("Case", "TC-SIGNER-023")]
	public async Task SignaturesAskedAtOnce_AllVerify()
	{
		using StoredCertificate certificate = StoredCertificate.Rsa();
		using SshCertificateStoreSigner signer = new(certificate.Thumbprint);
		using RSA verifier = RSA.Create();
		PeerDataReader key = new(signer.PublicKey.Blob);
		key.ReadText();
		byte[] exponent = key.ReadString().Span.TrimStart((byte)0).ToArray();
		verifier.ImportParameters(new RSAParameters { Exponent = exponent, Modulus = key.ReadString().Span.TrimStart((byte)0).ToArray() });

		ReadOnlyMemory<byte>[] signatures = await Task.WhenAll(Enumerable.Range(0, 20)
			.Select(index => signer.SignAsync(index % 2 == 0 ? "rsa-sha2-256" : "rsa-sha2-512", new[] { (byte)index }, Token).AsTask()));

		for (int index = 0; index < signatures.Length; index++)
		{
			PeerDataReader blob = new(signatures[index]);
			Assert.Equal(index % 2 == 0 ? "rsa-sha2-256" : "rsa-sha2-512", blob.ReadText());
			HashAlgorithmName hash = index % 2 == 0 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512;
			Assert.True(verifier.VerifyData(new[] { (byte)index }, blob.ReadString().ToArray(), hash, RSASignaturePadding.Pkcs1));
		}
	}

	// The Linux store hands the key over when the certificate is read, so removing the certificate takes nothing back.
	[Fact]
	[Trait("Case", "TC-SIGNER-024")]
	public async Task RemovedCertificate_OnLinux_LeavesTheSignerItsKey()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "Windows deletes the key with its container.");
		StoredCertificate certificate = StoredCertificate.Ecdsa();
		SshCertificateStoreSigner signer;

		using (certificate)
		{
			signer = new SshCertificateStoreSigner(certificate.Thumbprint);
		}

		using (signer)
		{
			Assert.False((await signer.SignAsync("ecdsa-sha2-nistp256", new byte[32], Token)).IsEmpty);
		}
	}

	public void Dispose() => _timeout.Dispose();
}
