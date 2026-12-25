// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Signatures.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Signatures;

public sealed partial class SignatureTests
{
	// The key that is reported is the caller's own, never the bytes the file brought.
	[Fact]
	[Trait("Case", "TC-SIG-013")]
	public async Task ReportedKey_IsTheTrustedOne()
	{
		(string file, SshPublicKey key) = await SignAsync();
		SshPublicKey other = SignatureBlob.Ecdsa(Own(ECDsa.Create(ECCurve.NamedCurves.nistP256))).Key;
		SshSignatureFileVerificationOptions options = new()
		{
			Namespace = NAMESPACE,
			TrustedKeys = [other, key],
			Algorithms = [ALGORITHM],
		};
		using MemoryStream message = new(Message);

		SshSignatureFileInfo info = await SshSignatureFile.VerifyAsync(message, file, options, Token);

		Assert.Same(key, info.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-013")]
	public async Task NoTrustedKey_AcceptsNothing()
	{
		(string file, _) = await SignAsync();
		SshSignatureFileVerificationOptions options = new() { Namespace = NAMESPACE, TrustedKeys = [], Algorithms = [ALGORITHM] };
		using MemoryStream message = new(Message);

		SshSignatureFileException rejected = await Assert.ThrowsAsync<SshSignatureFileException>(
			() => SshSignatureFile.VerifyAsync(message, file, options, Token));

		Assert.Equal(SshSignatureFileFailure.UntrustedKey, rejected.Failure);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-SIG-009")]
	public async Task NamespaceThatIsEmptyOrNoText_IsTheCallersMistake(bool halfOfAPair)
	{
		// Half of a surrogate pair cannot be written in an attribute.
		string signatureNamespace = halfOfAPair ? "file\uD800" : string.Empty;
		(string file, SshPublicKey key) = await SignAsync();
		SshSignatureFileVerificationOptions options = new() { Namespace = signatureNamespace, TrustedKeys = [key], Algorithms = [ALGORITHM] };
		using SshEcdsaPrivateKey signer = Signer();
		using MemoryStream message = new(Message);

		await Assert.ThrowsAsync<ArgumentException>(() => SshSignatureFile.VerifyAsync(message, file, options, Token));
		await Assert.ThrowsAsync<ArgumentException>(
			() => SshSignatureFile.SignAsync(message, signer, signatureNamespace, cancellationToken: Token));
	}

	// Namespaces are compared as bytes: no case folding and no prefix.
	[Theory]
	[InlineData("File@example.com")]
	[InlineData("file@example.co")]
	[InlineData("file@example.com\0")]
	[Trait("Case", "TC-SIG-011")]
	public async Task NamespaceThatOnlyResemblesTheExpectedOne_IsRejected(string signedFor)
	{
		SignatureBlob built = Built() with { Namespace = signedFor };

		await RejectedAsync(SshSignatureFileFailure.NamespaceMismatch, SignatureBlob.Armor(built.Build(Message)), built.PublicKey);
	}

	[Theory]
	[InlineData("SHA1", null)]
	[InlineData("SHA384", null)]
	[InlineData(null, "ssh-rsa")]
	[InlineData(null, "rsa-sha2-256-cert")]
	[Trait("Case", "TC-SIG-010")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns it.")]
	public async Task HashOrAlgorithmThatIsNotAllowed_IsNotSignedWith(string? hash, string? algorithm)
	{
		using SshRsaPrivateKey signer = new(RSA.Create(3072));
		using MemoryStream message = new(Message);

		await Assert.ThrowsAsync<ArgumentException>(() => SshSignatureFile.SignAsync(
			message, signer, NAMESPACE, hash is null ? null : new HashAlgorithmName(hash), algorithm, Token));
	}

	// An agent or a token can answer with another algorithm than it was asked for, SHA-1 among them.
	[Fact]
	[Trait("Case", "TC-SIG-010")]
	public async Task SignerThatAnswersWithAnotherAlgorithm_MakesNoFile()
	{
		using RSA rsa = RSA.Create(3072);
		(SshPublicKey key, Func<byte[], byte[]> sha1) = SignatureBlob.RsaSha1(rsa);
		ScriptedSigner signer = new(key, sha1, "rsa-sha2-512");
		using MemoryStream message = new(Message);

		SshSignatureFileException refused = await Assert.ThrowsAsync<SshSignatureFileException>(
			() => SshSignatureFile.SignAsync(message, signer, NAMESPACE, cancellationToken: Token));

		Assert.Equal(SshSignatureFileFailure.AlgorithmNotAccepted, refused.Failure);
	}

	[Fact]
	[Trait("Case", "TC-SIG-010")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns it.")]
	public async Task DefaultAlgorithm_IsNeverSshRsa()
	{
		using SshRsaPrivateKey inner = new(RSA.Create(3072));
		LegacyFirstSigner signer = new(inner);
		using MemoryStream message = new(Message);

		string file = await SshSignatureFile.SignAsync(message, signer, NAMESPACE, cancellationToken: Token);

		SshSignatureFileInfo info = await VerifyAsync(file, inner.PublicKey, algorithm: "rsa-sha2-512");
		Assert.Equal("rsa-sha2-512", info.Algorithm);
	}

	// The X.509 form of ssh-rsa signs with SHA-1 as well (RFC 6187 section 3.1).
	[Theory]
	[InlineData("ssh-rsa")]
	[InlineData("x509v3-ssh-rsa")]
	[Trait("Case", "TC-SIG-010")]
	public async Task RsaWithSha1_IsNeitherSignedNorAccepted(string algorithm)
	{
		using RSA rsa = RSA.Create(3072);
		(SshPublicKey key, Func<byte[], byte[]> sha1) = SignatureBlob.RsaSha1(rsa);
		ScriptedSigner signer = new(key, sha1, algorithm);
		SignatureBlob built = new()
		{
			PublicKey = key,
			Sign = data => [.. Wire(algorithm), .. sha1(data).AsSpan(Wire("ssh-rsa").Length)],
		};
		using MemoryStream message = new(Message);

		await Assert.ThrowsAsync<ArgumentException>(() => SshSignatureFile.SignAsync(message, signer, NAMESPACE, cancellationToken: Token));
		await Assert.ThrowsAsync<ArgumentException>(
			() => SshSignatureFile.SignAsync(message, signer, NAMESPACE, algorithm: algorithm, cancellationToken: Token));
		await RejectedAsync(SshSignatureFileFailure.AlgorithmNotAccepted, SignatureBlob.Armor(built.Build(Message)), key, algorithm: algorithm);
	}

	[Fact]
	[Trait("Case", "TC-SIG-012")]
	public async Task RegistryOfTheCaller_SaysWhichAlgorithmsVerify()
	{
		(string file, SshPublicKey key) = await SignAsync();

		await VerifyWithRegistryAsync(file, key, static _ => { });
		SshSignatureFileException rejected = await Assert.ThrowsAsync<SshSignatureFileException>(() => VerifyWithRegistryAsync(
			file, key, static algorithms => algorithms.RemovePublicKeyAlgorithm("tests", ALGORITHM)));

		Assert.Equal(SshSignatureFileFailure.AlgorithmNotAccepted, rejected.Failure);
	}

	// The algorithm has to be one of the trusted key, whatever the signature inside says.
	[Fact]
	[Trait("Case", "TC-SIG-012")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns it.")]
	public async Task AlgorithmOfAnotherKeyType_IsRejected()
	{
		(_, Func<byte[], byte[]> sign) = SignatureBlob.Ecdsa(_key);
		using SshRsaPrivateKey rsa = new(RSA.Create(3072));
		SignatureBlob built = new() { PublicKey = rsa.PublicKey, Sign = sign };

		await RejectedAsync(SshSignatureFileFailure.AlgorithmNotAccepted, SignatureBlob.Armor(built.Build(Message)), rsa.PublicKey);
	}

	[Theory]
	[InlineData("text before the header")]
	[InlineData("byte order mark")]
	[InlineData("header alone")]
	[InlineData("no footer")]
	[InlineData("footer on the last line of the body")]
	[InlineData("empty line")]
	[InlineData("space in the base64")]
	[InlineData("bare carriage return")]
	[InlineData("other magic")]
	[InlineData("empty")]
	[InlineData("oversized")]
	[InlineData("trailing byte in the signature")]
	[Trait("Case", "TC-SIG-018")]
	public async Task ArmorOrBlobThatIsNotAsSpecified_IsRefused(string fault)
	{
		SignatureBlob built = Built();
		byte[] blob = built.Build(Message);
		string good = SignatureBlob.Armor(blob);
		await VerifyAsync(good, built.PublicKey);
		const string HEADER = "-----BEGIN SSH SIGNATURE-----\n";
		const string FOOTER = "-----END SSH SIGNATURE-----\n";
		byte[] other = [.. blob];
		other[0] = (byte)'X';
		string file = fault switch
		{
			"text before the header" => "\n" + good,
			"byte order mark" => "\uFEFF" + good,
			"header alone" => HEADER,
			"no footer" => good.Replace(FOOTER, string.Empty, StringComparison.Ordinal),
			"footer on the last line of the body" => good.Replace("\n" + FOOTER, FOOTER, StringComparison.Ordinal),
			"empty line" => good.Replace(HEADER, HEADER + "\n", StringComparison.Ordinal),
			"space in the base64" => good.Insert(HEADER.Length + 4, " "),
			"bare carriage return" => good.Replace("\n", "\r", StringComparison.Ordinal),
			"other magic" => SignatureBlob.Armor(other),
			"empty" => string.Empty,
			"oversized" => HEADER + new string('A', 1024 * 1024) + "\n" + FOOTER,
			_ => SignatureBlob.Armor((built with { Sign = data => [.. built.Sign(data), 0] }).Build(Message)),
		};
		SshSignatureFileFailure expected = fault == "trailing byte in the signature"
			? SshSignatureFileFailure.BadSignature
			: SshSignatureFileFailure.Malformed;

		await RejectedAsync(expected, file, built.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-018")]
	public async Task BlobCutShortAnywhere_IsMalformed()
	{
		SignatureBlob built = Built();
		byte[] blob = built.Build(Message);

		for (int length = 0; length < blob.Length; length++)
		{
			await RejectedAsync(SshSignatureFileFailure.Malformed, SignatureBlob.Armor(blob[..length]), built.PublicKey);
		}
	}

	[Fact]
	[Trait("Case", "TC-SIG-017")]
	public async Task CancelledToken_StopsTheHashing()
	{
		using SshEcdsaPrivateKey signer = Signer();
		using ZeroStream message = new(long.MaxValue);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
		stop.CancelAfter(TimeSpan.FromMilliseconds(100));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => Task.Run(() => SshSignatureFile.SignAsync(message, signer, NAMESPACE, cancellationToken: stop.Token), Token));
	}

	private static byte[] Wire(string name) => new PeerDataWriter().WriteString(name).ToArray();

	private ECDsa Own(ECDsa key)
	{
		_owned.Add(key);

		return key;
	}

	private async Task VerifyWithRegistryAsync(string file, SshPublicKey key, Action<ISshAlgorithmsBuilder> algorithms)
	{
		ServiceCollection services = new();
		services.AddSsh().ConfigureAlgorithms(algorithms);
		await using ServiceProvider provider = services.BuildServiceProvider();
		SshSignatureFileVerificationOptions options = new()
		{
			Namespace = NAMESPACE,
			TrustedKeys = [key],
			Algorithms = [ALGORITHM],
			Registry = provider.GetRequiredService<ISshRegistry>(),
		};
		using MemoryStream message = new(Message);

		await SshSignatureFile.VerifyAsync(message, file, options, Token).ConfigureAwait(false);
	}

	/// <summary>A signer that answers whatever it is asked with what it was given.</summary>
	private sealed class ScriptedSigner(SshPublicKey key, Func<byte[], byte[]> sign, string algorithm) : ISshSigner
	{
		public SshPublicKey PublicKey => key;

		public IReadOnlyList<string> Algorithms { get; } = [algorithm];

		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ReadOnlyMemory<byte>>(sign(data.ToArray()));
	}

	/// <summary>An RSA signer that names the legacy algorithm first.</summary>
	private sealed class LegacyFirstSigner(SshRsaPrivateKey inner) : ISshSigner
	{
		public SshPublicKey PublicKey => inner.PublicKey;

		public IReadOnlyList<string> Algorithms { get; } = ["ssh-rsa", "rsa-sha2-512"];

		public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default) =>
			inner.SignAsync(algorithm, data, cancellationToken);
	}
}
