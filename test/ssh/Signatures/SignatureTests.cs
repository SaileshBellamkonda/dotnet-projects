// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Signatures.Doubles;

namespace GoldBull.Ssh.Signatures;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SignatureTests : IDisposable
{
	private const string NAMESPACE = "file@example.com";
	private const string ALGORITHM = "ecdsa-sha2-nistp256";

	private static readonly byte[] Message = [.. Enumerable.Range(0, 100).Select(static value => (byte)(value % 10 == 9 ? '\n' : 'a'))];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
	private readonly List<IDisposable> _owned = [];

	public SignatureTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose()
	{
		_owned.ForEach(static owned => owned.Dispose());
		_key.Dispose();
		_timeout.Dispose();
	}

	[Fact]
	[Trait("Case", "TC-SIG-001")]
	public async Task SignatureFiles_AreOnlyInTheExperimentalPackage()
	{
		await SignAsync();

		static bool NamesASignatureFile(Assembly assembly) =>
			assembly.GetExportedTypes().Any(static type => type.Name.Contains("SignatureFile", StringComparison.Ordinal));

		Assert.True(NamesASignatureFile(typeof(SshSignatureFile).Assembly));
		Assert.False(NamesASignatureFile(typeof(ISshSigner).Assembly));
		Assert.False(NamesASignatureFile(typeof(SshEcdsaPrivateKey).Assembly));
		Assert.Equal("GBSSH006", typeof(SshSignatureFile).Assembly.GetCustomAttribute<ExperimentalAttribute>()?.DiagnosticId);
	}

	[Fact]
	[Trait("Case", "TC-SIG-002")]
	public async Task SignedMessage_VerifiesAndReportsTheKey()
	{
		(string file, SshPublicKey key) = await SignAsync();

		SshSignatureFileInfo info = await VerifyAsync(file, key);

		Assert.Equal(key.Blob.ToArray(), info.PublicKey.Blob.ToArray());
		Assert.Equal(NAMESPACE, info.Namespace);
		Assert.Equal(ALGORITHM, info.Algorithm);
		Assert.Equal(HashAlgorithmName.SHA512, info.HashAlgorithm);
	}

	[Theory]
	[InlineData(3072, "rsa-sha2-256", "SHA256")]
	[InlineData(3072, "rsa-sha2-256", "SHA512")]
	[InlineData(3072, "rsa-sha2-512", "SHA256")]
	[InlineData(3072, "rsa-sha2-512", "SHA512")]
	[InlineData(384, "ecdsa-sha2-nistp384", "SHA256")]
	[InlineData(384, "ecdsa-sha2-nistp384", "SHA512")]
	[InlineData(521, "ecdsa-sha2-nistp521", "SHA256")]
	[InlineData(521, "ecdsa-sha2-nistp521", "SHA512")]
	[Trait("Case", "TC-SIG-003")]
	public async Task EachKeyType_SignsAndVerifies(int bits, string algorithm, string hash)
	{
		using ISshPrivateKey signer = NewSigner(bits);
		using MemoryStream message = new(Message);

		string file = await SshSignatureFile.SignAsync(message, signer, NAMESPACE, new HashAlgorithmName(hash), algorithm, Token);
		SshSignatureFileInfo info = await VerifyAsync(file, signer.PublicKey, algorithm: algorithm);

		Assert.Equal(algorithm, info.Algorithm);
		Assert.Equal(hash, info.HashAlgorithm.Name);
	}

	[Fact]
	[Trait("Case", "TC-SIG-004")]
	public async Task Blob_HasTheFieldsInOrderWithoutAnOuterLength()
	{
		(string file, SshPublicKey key) = await SignAsync();

		byte[] blob = SignatureBlob.Unarmor(file);

		Assert.Equal("SSHSIG"u8.ToArray(), blob[..6]);
		PeerDataReader reader = new(blob.AsMemory(6));
		Assert.Equal(1u, reader.ReadUInt32());
		byte[] publicKey = reader.ReadString().ToArray();
		string signatureNamespace = reader.ReadText();
		byte[] reserved = reader.ReadString().ToArray();
		string hash = reader.ReadText();
		byte[] signature = reader.ReadString().ToArray();
		Assert.Equal(key.Blob.ToArray(), publicKey);
		Assert.Equal(NAMESPACE, signatureNamespace);
		Assert.Empty(reserved);
		Assert.Equal("sha512", hash);
		Assert.Equal(6 + 4 + (5 * 4) + publicKey.Length + signatureNamespace.Length + hash.Length + signature.Length, blob.Length);
	}

	[Fact]
	[Trait("Case", "TC-SIG-005")]
	public async Task Signature_CoversThePreimageOfTheSpecification()
	{
		(string file, SshPublicKey key) = await SignAsync();
		PeerDataReader reader = new(SignatureBlob.Unarmor(file).AsMemory(10));
		reader.ReadString();
		reader.ReadString();
		reader.ReadString();
		reader.ReadString();
		PeerDataReader signature = new(reader.ReadString());
		Assert.Equal(ALGORITHM, signature.ReadText());
		PeerDataReader pair = new(signature.ReadString());
		byte[] fixedForm = [.. Fixed(pair.ReadString().Span), .. Fixed(pair.ReadString().Span)];

		byte[] preimage = new SignatureBlob { PublicKey = key, Sign = static data => data }.Preimage(Message);

		Assert.True(_key.VerifyData(preimage, fixedForm, HashAlgorithmName.SHA256));
	}

	[Fact]
	[Trait("Case", "TC-SIG-006")]
	public async Task File_IsArmoredAndWrappedWithLineFeeds()
	{
		(string file, _) = await SignAsync();

		string[] lines = file.TrimEnd('\n').Split('\n');

		Assert.Equal("-----BEGIN SSH SIGNATURE-----", lines[0]);
		Assert.Equal("-----END SSH SIGNATURE-----", lines[^1]);
		Assert.All(lines[1..^2], static line => Assert.Equal(76, line.Length));
		Assert.InRange(lines[^2].Length, 1, 76);
		Assert.DoesNotContain('\r', file);
	}

	[Fact]
	[Trait("Case", "TC-SIG-007")]
	public async Task CarriageReturnLineFeed_IsAccepted()
	{
		(string file, SshPublicKey key) = await SignAsync();

		await VerifyAsync(file.Replace("\n", "\r\n", StringComparison.Ordinal), key);
	}

	[Fact]
	[Trait("Case", "TC-SIG-008")]
	public async Task HigherVersion_IsRejected()
	{
		SignatureBlob built = Built();
		await VerifyAsync(SignatureBlob.Armor(built.Build(Message)), built.PublicKey);

		await RejectedAsync(SshSignatureFileFailure.UnsupportedVersion, SignatureBlob.Armor((built with { Version = 2 }).Build(Message)), built.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-009")]
	public async Task EmptyNamespace_IsRefusedToSignAndToVerify()
	{
		using SshEcdsaPrivateKey signer = Signer();
		using MemoryStream message = new(Message);
		SignatureBlob built = Built() with { Namespace = string.Empty };

		await Assert.ThrowsAsync<ArgumentException>(() => SshSignatureFile.SignAsync(message, signer, string.Empty, cancellationToken: Token));
		await RejectedAsync(SshSignatureFileFailure.Malformed, SignatureBlob.Armor(built.Build(Message)), built.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-010")]
	public async Task Sha1HashAndSshRsa_AreRejectedThoughCorrect()
	{
		using RSA rsa = RSA.Create(3072);
		(SshPublicKey rsaKey, Func<byte[], byte[]> sign) = SignatureBlob.RsaSha1(rsa);
		SignatureBlob sha1Hash = Built() with { Hash = "sha1" };
		SignatureBlob sshRsa = new() { PublicKey = rsaKey, Sign = sign };

		await RejectedAsync(SshSignatureFileFailure.AlgorithmNotAccepted, SignatureBlob.Armor(sha1Hash.Build(Message)), sha1Hash.PublicKey);
		await RejectedAsync(SshSignatureFileFailure.AlgorithmNotAccepted, SignatureBlob.Armor(sshRsa.Build(Message)), rsaKey, algorithm: "ssh-rsa");
	}

	[Fact]
	[Trait("Case", "TC-SIG-011")]
	public async Task SignatureOfAnotherNamespace_IsRejected()
	{
		SignatureBlob email = Built() with { Namespace = "email@example.com" };
		SignatureBlob edited = Built() with { SignedNamespace = "email@example.com" };

		await RejectedAsync(SshSignatureFileFailure.NamespaceMismatch, SignatureBlob.Armor(email.Build(Message)), email.PublicKey);
		await RejectedAsync(SshSignatureFileFailure.BadSignature, SignatureBlob.Armor(edited.Build(Message)), edited.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-012")]
	public async Task AlgorithmTheCallerDoesNotAccept_IsRejected()
	{
		(string file, SshPublicKey key) = await SignAsync();

		await RejectedAsync(SshSignatureFileFailure.AlgorithmNotAccepted, file, key, algorithm: "rsa-sha2-512");
	}

	[Fact]
	[Trait("Case", "TC-SIG-013")]
	public async Task KeyThatIsNotTrusted_IsRejected()
	{
		(string file, _) = await SignAsync();
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP256);

		await RejectedAsync(SshSignatureFileFailure.UntrustedKey, file, SignatureBlob.Ecdsa(other).Key);
	}

	[Fact]
	[Trait("Case", "TC-SIG-014")]
	public async Task ChangedMessage_IsRejected()
	{
		(string file, SshPublicKey key) = await SignAsync();
		byte[] changed = [.. Message];
		changed[50] ^= 0x01;
		byte[] rewrapped = Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(Message).Replace("\n", "\r\n", StringComparison.Ordinal));
		await VerifyAsync(file, key);

		await RejectedAsync(SshSignatureFileFailure.BadSignature, file, key, changed);
		await RejectedAsync(SshSignatureFileFailure.BadSignature, file, key, rewrapped);
	}

	[Fact]
	[Trait("Case", "TC-SIG-015")]
	public async Task ReservedValue_IsIgnored()
	{
		SignatureBlob built = Built() with { Reserved = "later"u8.ToArray() };

		await VerifyAsync(SignatureBlob.Armor(built.Build(Message)), built.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-016")]
	public async Task TrailingByteInTheBlob_IsRejectedAndTextAfterTheFooterIsNotRead()
	{
		SignatureBlob built = Built();
		byte[] blob = built.Build(Message);

		await RejectedAsync(SshSignatureFileFailure.Malformed, SignatureBlob.Armor([.. blob, 0]), built.PublicKey);
		await VerifyAsync(SignatureBlob.Armor(blob) + "anything after\n", built.PublicKey);
	}

	[Fact]
	[Trait("Case", "TC-SIG-017")]
	public async Task LargeMessage_IsStreamed()
	{
		const long SIZE = 1024L * 1024 * 1024;
		_timeout.CancelAfter(TimeSpan.FromMinutes(5));
		using SshEcdsaPrivateKey signer = Signer();
		using ZeroStream toSign = new(SIZE);
		using ZeroStream toVerify = new(SIZE);
		long before = GC.GetTotalAllocatedBytes(precise: true);

		string file = await SshSignatureFile.SignAsync(toSign, signer, NAMESPACE, cancellationToken: Token);
		await SshSignatureFile.VerifyAsync(toVerify, file, Options(signer.PublicKey, ALGORITHM), Token);

		// The count is of the whole process, so the bound leaves room for the tests that run beside this one.
		Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, SIZE / 4);
	}

	[Theory]
	[InlineData("missing header")]
	[InlineData("bad base64")]
	[InlineData("truncated blob")]
	[InlineData("huge length")]
	[Trait("Case", "TC-SIG-018")]
	public async Task DamagedInput_IsRejectedAsMalformed(string damage)
	{
		SignatureBlob built = Built();
		byte[] blob = built.Build(Message);
		byte[] huge = [.. blob];
		huge.AsSpan(10, 4).Fill(0xFF);
		string file = damage switch
		{
			"missing header" => SignatureBlob.Armor(blob).Replace("-----BEGIN SSH SIGNATURE-----\n", string.Empty, StringComparison.Ordinal),
			"bad base64" => SignatureBlob.Armor(blob).Replace("U1NIU0lH", "U1NIU0l!", StringComparison.Ordinal),
			"truncated blob" => SignatureBlob.Armor(blob[..(blob.Length / 2)]),
			_ => SignatureBlob.Armor(huge),
		};

		await RejectedAsync(SshSignatureFileFailure.Malformed, file, built.PublicKey);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns it.")]
	private static ISshPrivateKey NewSigner(int bits) => bits == 3072
		? new SshRsaPrivateKey(RSA.Create(bits))
		: new SshEcdsaPrivateKey(ECDsa.Create(bits == 384 ? ECCurve.NamedCurves.nistP384 : ECCurve.NamedCurves.nistP521));

	// The key of the test, as the library's own.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The key of the library owns the copy.")]
	private SshEcdsaPrivateKey Signer() => new(ECDsa.Create(_key.ExportParameters(true)));

	// The two halves of an nistp256 signature as the platform takes them.
	private static byte[] Fixed(ReadOnlySpan<byte> mpint)
	{
		byte[] value = new BigInteger(mpint, isUnsigned: false, isBigEndian: true).ToByteArray(isUnsigned: true, isBigEndian: true);
		byte[] half = new byte[32];
		value.CopyTo(half, half.Length - value.Length);

		return half;
	}

	private static SshSignatureFileVerificationOptions Options(SshPublicKey trusted, string algorithm) =>
		new() { Namespace = NAMESPACE, TrustedKeys = [trusted], Algorithms = [algorithm] };

	private SignatureBlob Built()
	{
		(SshPublicKey key, Func<byte[], byte[]> sign) = SignatureBlob.Ecdsa(_key);

		return new SignatureBlob { PublicKey = key, Sign = sign };
	}

	/// <summary>Signs the message with the library.</summary>
	private async Task<(string File, SshPublicKey Key)> SignAsync()
	{
		using SshEcdsaPrivateKey signer = Signer();
		using MemoryStream message = new(Message);
		string file = await SshSignatureFile.SignAsync(message, signer, NAMESPACE, cancellationToken: Token).ConfigureAwait(false);

		return (file, SignatureBlob.Ecdsa(_key).Key);
	}

	private async Task<SshSignatureFileInfo> VerifyAsync(string file, SshPublicKey trusted, byte[]? message = null, string algorithm = ALGORITHM)
	{
		using MemoryStream stream = new(message ?? Message);

		return await SshSignatureFile.VerifyAsync(stream, file, Options(trusted, algorithm), Token).ConfigureAwait(false);
	}

	private async Task RejectedAsync(SshSignatureFileFailure failure, string file, SshPublicKey trusted, byte[]? message = null, string algorithm = ALGORITHM)
	{
		SshSignatureFileException rejected = await Assert.ThrowsAsync<SshSignatureFileException>(
			() => VerifyAsync(file, trusted, message, algorithm)).ConfigureAwait(false);

		Assert.Equal(failure, rejected.Failure);
	}
}
