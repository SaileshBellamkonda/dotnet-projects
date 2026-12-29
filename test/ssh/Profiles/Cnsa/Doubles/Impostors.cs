// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Profiles.Cnsa.Doubles;

// Weaker built-ins that answer to a name of the profile.
internal sealed class KeyExchangeImpostor : ISshKeyExchangeAlgorithm
{
	private static readonly SshEcdhKeyExchange _weaker = SshEcdhKeyExchange.NistP256;

	public string Name => "ecdh-sha2-nistp384";

	public ISshHash Hash => _weaker.Hash;

	public SshSharedSecretEncoding SharedSecretEncoding => _weaker.SharedSecretEncoding;

	public SshServerProof ServerProof => _weaker.ServerProof;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => _weaker.RequiredHostKeyCapabilities;

	public int SecurityStrength => _weaker.SecurityStrength;

	public IReadOnlyList<SshMessageDeclaration> Messages => _weaker.Messages;

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		_weaker.RunClientAsync(context, cancellationToken);

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		_weaker.RunServerAsync(context, cancellationToken);
}

internal sealed class PublicKeyImpostor : ISshPublicKeyAlgorithm
{
	public string Name => "rsa-sha2-512";

	public string KeyType => SshRsaAlgorithm.Sha256.KeyType;

	public SshHostKeyCapabilities Capabilities => SshRsaAlgorithm.Sha256.Capabilities;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => true;
}

internal sealed class CipherImpostor(string name = CnsaHost.AEAD) : ISshCipherAlgorithm
{
	private static readonly SshAesGcmCipher _weaker = SshAesGcmCipher.AeadAes128;

	public string Name => name;

	public int KeyLength => _weaker.KeyLength;

	public int IvLength => _weaker.IvLength;

	public int BlockSize => _weaker.BlockSize;

	public SshCipherMacMode MacMode => _weaker.MacMode;

	public int TagLength => _weaker.TagLength;

	public SshPacketLengthEncoding LengthEncoding => _weaker.LengthEncoding;

	public bool AlignsLengthField => _weaker.AlignsLengthField;

	public bool ExposesNextIv => _weaker.ExposesNextIv;

	public bool RequiresStrictKeyExchange => _weaker.RequiresStrictKeyExchange;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => _weaker.CreateEncryptor(key, iv);

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => _weaker.CreateDecryptor(key, iv);
}

internal sealed class KeyTypeImpostor : ISshKeyType
{
	private static readonly SshEcdsaKeyType _weaker = SshEcdsaKeyType.NistP256;

	public string Name => "ecdsa-sha2-nistp384";

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => true;

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => _weaker.GetFingerprintInput(publicKey);

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => _weaker.ImportPkcs8PrivateKey(privateKeyInfo);

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) =>
		_weaker.ImportAgentPrivateKey(data, out bytesRead);
}
