// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>The key type <c>ssh-rsa</c> for keys of 1024 bits and more, whose keys also sign with <c>ssh-rsa</c>.</summary>
/// <remarks>Specification: RFC 4253 section 6.6; RFC 9142 section 1.2.3.</remarks>
internal sealed class SshLegacyRsaKeyType : ISshKeyType, ISshKeyGenerator
{
	public const int MINIMUM_BITS = 1024;

	private readonly SshRsaKeyType _keys = new(MINIMUM_BITS);

	public string Name => _keys.Name;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => _keys.IsValidPublicKey(blob);

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => _keys.GetFingerprintInput(publicKey);

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) =>
		_keys.ImportPkcs8PrivateKey(privateKeyInfo) is ISshPrivateKey key ? Wrap(key) : null;

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) =>
		Wrap(_keys.ImportAgentPrivateKey(data, out bytesRead));

	public ISshPrivateKey Generate(int? size = null) => Wrap(_keys.Generate(size));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the caller owns it.")]
	private static SshLegacyRsaPrivateKey Wrap(ISshPrivateKey key)
	{
		try
		{
			return new SshLegacyRsaPrivateKey(key);
		}
		catch (Exception)
		{
			key.Dispose();

			throw;
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshLegacyRsaKeyType;

	/// <inheritdoc />
	public override int GetHashCode() => nameof(SshLegacyRsaKeyType).GetHashCode(StringComparison.Ordinal);
}
