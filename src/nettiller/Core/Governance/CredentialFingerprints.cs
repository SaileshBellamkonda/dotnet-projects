// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The fingerprint of the credentials of a connection that an <see cref="IConnectionGuard"/> is given: a keyed hash that tells credentials apart without revealing them.
/// </summary>
/// <remarks>
/// <para>
/// The hash is the one that tells the credentials of a pooled session apart (<see cref="PoolKey"/>): the same recipe over the user name, the password, the enable secret and the key material, so the two never disagree about
/// whether two sets of credentials are the same. The key differs: a pool has a key of its own, and a pool exists only when it is switched on, while the fingerprint has one key for the process. Every credential domain
/// and every client of the process hashes with it, so a guard, which is shared by the domains, can match the credentials of one account across them, and the fingerprint exists without a pool.
/// </para>
/// <para>
/// The key is random, is created when the process starts to use it, is held in memory only and never leaves the process. A fingerprint is therefore not stable across restarts, and a leaked one cannot be matched
/// to a password offline.
/// </para>
/// </remarks>
internal static class CredentialFingerprints
{
	private const int KEY_LENGTH = 32;

	private const string ENDPOINT_SECTION = "endpoint-credentials";

	private static readonly byte[] _key = RandomNumberGenerator.GetBytes(KEY_LENGTH);

	/// <summary>Gets the fingerprint of the credentials of a connection.</summary>
	/// <param name="device">The device the call resolved to.</param>
	/// <param name="connection">The connection of the call, with its credentials.</param>
	/// <returns>An opaque text: the keyed hash of the credentials, the same for equal credentials in this process.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="device"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
	internal static string Of(ResolvedDevice device, DeviceConnectionOptions connection) => PoolKey.Of(device, connection, _key).Credentials;

	/// <summary>Fingerprints the credentials of an endpoint. Credentials without a member that only endpoints use fingerprint as <see cref="Of(ResolvedDevice, DeviceConnectionOptions)"/> does.</summary>
	/// <param name="credentials">The decoded credentials.</param>
	/// <returns>The fingerprint, a keyed hash that only this process can reproduce.</returns>
	/// <remarks>Every member of <see cref="DeviceCredentials"/> has to be hashed here; a test fails when one is not.</remarks>
	internal static string Of(DeviceCredentials credentials) => Of(credentials, privateKeyPath: null);

	/// <summary>Fingerprints the credentials of an endpoint whose connection a key file signs in.</summary>
	/// <param name="credentials">The decoded credentials.</param>
	/// <param name="privateKeyPath">The path of the key file, or <see langword="null"/> when no file does.</param>
	/// <returns>The fingerprint that a command-line connection with the same credentials and file has.</returns>
	internal static string Of(DeviceCredentials credentials, string? privateKeyPath)
	{
		ArgumentNullException.ThrowIfNull(credentials);

		using IncrementalHash hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, _key);
		PoolKey.AppendCommandLine(hash, credentials.Username?.Trim(), credentials.Password, credentials.PrivilegedModeSecret, credentials.PrivateKey, privateKeyPath, credentials.PrivateKeyPassphrase);

#pragma warning disable GBNP0003 // the experimental members of the endpoint credentials
		if (credentials.Token is not null || credentials.ClientCertificatePem is not null || credentials.ClientCertificateKeyPem is not null || credentials.Additional is not null)
		{
			PoolKey.Append(hash, ENDPOINT_SECTION);
			PoolKey.Append(hash, credentials.Token);
			PoolKey.Append(hash, credentials.ClientCertificatePem);
			PoolKey.Append(hash, credentials.ClientCertificateKeyPem);
			foreach (KeyValuePair<string, string> entry in (credentials.Additional ?? ReadOnlyDictionary<string, string>.Empty).OrderBy(static entry => entry.Key, StringComparer.Ordinal))
			{
				PoolKey.Append(hash, entry.Key);
				PoolKey.Append(hash, entry.Value);
			}
		}
#pragma warning restore GBNP0003

		return Convert.ToBase64String(hash.GetHashAndReset());
	}
}
