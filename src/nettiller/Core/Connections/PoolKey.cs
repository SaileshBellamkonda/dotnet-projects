// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// What decides whether a pooled session can serve a call: the device, the device type, the Enter sequence of the connection and the credentials the session logged in with.
/// </summary>
/// <remarks>
/// <para>
/// A session that logged in as one user must never serve a call that asks for another, so the credentials are part of the key. They are not kept: the key holds a keyed hash of the user name, the password,
/// the enable secret and the key material (length-prefixed, so that no two sets of credentials give the same input), with a key that is random for each pool and never leaves it. The text form of the key shows
/// no part of it.
/// </para>
/// <para>
/// The Enter sequence of the connection is part of the key, so a device that is called with two sequences (a call that names its own, and one that does not) is served by sessions that were opened with the one the call asks for. It is not
/// part of the hash of the credentials, which the audit trail also uses to tell credentials apart.
/// </para>
/// </remarks>
/// <param name="Identity">The identity of the device, as the lease coordinator counts its sessions, in upper case (the coordinator compares ignoring case).</param>
/// <param name="DeviceType">The device type, which selects the driver and so the shell.</param>
/// <param name="Credentials">The keyed hash of the credentials.</param>
/// <param name="EnterSequence">The Enter sequence that the connection sets, or an empty text when it sets none and the driver decides.</param>
internal readonly record struct PoolKey(string Identity, string DeviceType, string Credentials, string EnterSequence)
{
	/// <summary>Builds the key of a call.</summary>
	/// <param name="device">The device the call resolved to.</param>
	/// <param name="connection">The connection of the call, with its credentials.</param>
	/// <param name="hashKey">The key of the hash; the same key for every call of one pool.</param>
	/// <returns>The key.</returns>
	internal static PoolKey Of(ResolvedDevice device, DeviceConnectionOptions connection, byte[] hashKey)
	{
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(hashKey);

		using IncrementalHash hash = IncrementalHash.CreateHMAC(HashAlgorithmName.SHA256, hashKey);
		AppendCommandLine(hash, connection.Username, connection.Password, connection.PrivilegedModeSecret, connection.PrivateKey, connection.PrivateKeyPath, connection.PrivateKeyPassphrase);

		return new PoolKey(device.Identity.ToUpperInvariant(), device.DeviceType, Convert.ToBase64String(hash.GetHashAndReset()), connection.EnterSequence ?? string.Empty);
	}

	/// <inheritdoc/>
	public override string ToString() => "PoolKey { redacted }";

	// The part that a command-line connection and an endpoint share, so that the same user name and secrets give the same fingerprint and the lockout of a device counts them together.
	internal static void AppendCommandLine(IncrementalHash hash, string? username, string? password, string? privilegedModeSecret, string? privateKey, string? privateKeyPath, string? privateKeyPassphrase)
	{
		Append(hash, username);
		Append(hash, password);
		Append(hash, privilegedModeSecret);
		Append(hash, privateKey);
		Append(hash, privateKeyPath);
		Append(hash, privateKeyPassphrase);
	}

	internal static void Append(IncrementalHash hash, string? value)
	{
		// A missing value and an empty one differ, and a length in front of each value keeps ("ab", "c") apart from ("a", "bc").
		byte[] bytes = value is null ? [] : Encoding.UTF8.GetBytes(value);
		hash.AppendData(BitConverter.GetBytes(value is null ? -1 : bytes.Length));
		hash.AppendData(bytes);
	}
}
