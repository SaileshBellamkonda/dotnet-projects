// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The key that tells credentials apart without holding one of them: an HMAC of every member, with a key that is made for the process and leaves it with it.
/// </summary>
internal static class RestConfCredentialKey
{
	private const int KEY_LENGTH = 32;

	private static readonly byte[] _key = RandomNumberGenerator.GetBytes(KEY_LENGTH);

	/// <summary>Computes the key of credentials.</summary>
	/// <param name="credentials">The resolved credentials of a call.</param>
	/// <returns>The key, which is the same for equal credentials only.</returns>
	internal static string Of(DeviceCredentials credentials)
	{
		using IncrementalHash hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _key);
#pragma warning disable GBNP0003 // the endpoint members of the credentials
		foreach (string? member in (ReadOnlySpan<string?>)
			[
				credentials.Username, credentials.Password, credentials.PrivilegedModeSecret, credentials.PrivateKey, credentials.PrivateKeyPassphrase,
				credentials.Token, credentials.ClientCertificatePem, credentials.ClientCertificateKeyPem,
			])
		{
			Append(hash, member);
		}

		foreach ((string name, string value) in (credentials.Additional ?? ReadOnlyDictionary<string, string>.Empty).OrderBy(static entry => entry.Key, StringComparer.Ordinal))
		{
			Append(hash, name);
			Append(hash, value);
		}
#pragma warning restore GBNP0003

		return Convert.ToBase64String(hash.GetHashAndReset());
	}

	// Each value goes in after its length, so that no two sets of members give the same bytes; no value has a length that none can have.
	private static void Append(IncrementalHash hash, string? value)
	{
		byte[] bytes = value is null ? [] : Encoding.UTF8.GetBytes(value);
		Span<byte> length = stackalloc byte[sizeof(int)];
		BinaryPrimitives.WriteInt32LittleEndian(length, value is null ? -1 : bytes.Length);
		hash.AppendData(length);
		hash.AppendData(bytes);
		CryptographicOperations.ZeroMemory(bytes);
	}
}
