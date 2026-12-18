// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Holds the credentials used to authenticate to a network device.
/// </summary>
/// <param name="Username">The account name.</param>
/// <param name="Password">The account password, if password authentication is used; or a secret reference (see <see cref="ISecretDecoder"/>).</param>
/// <param name="PrivilegedModeSecret">The enable (privileged mode) secret, if required; or a secret reference.</param>
/// <param name="PrivateKey">PEM-encoded private key text, if key authentication is used; or a secret reference.</param>
/// <param name="PrivateKeyPassphrase">The passphrase protecting <paramref name="PrivateKey"/>; or a secret reference.</param>
/// <remarks>
/// <para>
/// <see cref="ToString"/> never includes any member so credentials cannot leak through logging or string interpolation.
/// </para>
/// <para>
/// A value of <paramref name="Password"/>, <paramref name="PrivilegedModeSecret"/>, <paramref name="PrivateKey"/>, <paramref name="PrivateKeyPassphrase"/> or of a member that endpoints use whose whole text has the form <c>secret:&lt;scheme&gt;:&lt;reference&gt;</c> is
/// a reference that the secret decoders of the credential domain turn into the secret when a connection is resolved; the record keeps the reference, never the decoded value. Every other value is a literal and is used as it is.
/// </para>
/// </remarks>
public sealed record DeviceCredentials(
	string? Username = null,
	string? Password = null,
	string? PrivilegedModeSecret = null,
	string? PrivateKey = null,
	string? PrivateKeyPassphrase = null)
{
	/// <summary>Gets a token that an endpoint signs in with, or a secret reference.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public string? Token { get; init; }

	/// <summary>Gets the PEM text of the client certificate that an endpoint presents, or a secret reference.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public string? ClientCertificatePem { get; init; }

	/// <summary>Gets the PEM text of the key of <see cref="ClientCertificatePem"/>, or a secret reference.</summary>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public string? ClientCertificateKeyPem { get; init; }

	/// <summary>
	/// Gets the secrets that belong to the package of a protocol, by a key that the package chooses, each a value or a secret reference. The entries are copied, and an empty set of entries is stored as <see langword="null"/>.
	/// Two credentials are equal in this member when they hold the same entries, in any order.
	/// </summary>
	/// <exception cref="ArgumentException">A value is <see langword="null"/>.</exception>
	[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
	public IReadOnlyDictionary<string, string>? Additional
	{
		get;
		init => field = Copy(value);
	}

	/// <summary>
	/// Says whether two credentials hold the same values.
	/// </summary>
	/// <param name="other">The credentials to compare with.</param>
	/// <returns><see langword="true"/> when every member is equal, compared by character, and the two sets of additional entries are equal.</returns>
#pragma warning disable GBNP0003 // the equality of the record covers its experimental members
	public bool Equals(DeviceCredentials? other) =>
		ReferenceEquals(this, other)
		|| (other is not null
			&& string.Equals(Username, other.Username, StringComparison.Ordinal)
			&& string.Equals(Password, other.Password, StringComparison.Ordinal)
			&& string.Equals(PrivilegedModeSecret, other.PrivilegedModeSecret, StringComparison.Ordinal)
			&& string.Equals(PrivateKey, other.PrivateKey, StringComparison.Ordinal)
			&& string.Equals(PrivateKeyPassphrase, other.PrivateKeyPassphrase, StringComparison.Ordinal)
			&& string.Equals(Token, other.Token, StringComparison.Ordinal)
			&& string.Equals(ClientCertificatePem, other.ClientCertificatePem, StringComparison.Ordinal)
			&& string.Equals(ClientCertificateKeyPem, other.ClientCertificateKeyPem, StringComparison.Ordinal)
			&& SameEntries(Additional, other.Additional));

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = default;
		hash.Add(Username, StringComparer.Ordinal);
		hash.Add(Password, StringComparer.Ordinal);
		hash.Add(PrivilegedModeSecret, StringComparer.Ordinal);
		hash.Add(PrivateKey, StringComparer.Ordinal);
		hash.Add(PrivateKeyPassphrase, StringComparer.Ordinal);
		hash.Add(Token, StringComparer.Ordinal);
		hash.Add(ClientCertificatePem, StringComparer.Ordinal);
		hash.Add(ClientCertificateKeyPem, StringComparer.Ordinal);

		// A sum does not depend on the order of the entries.
		int entries = 0;
		foreach (KeyValuePair<string, string> entry in Additional ?? ReadOnlyDictionary<string, string>.Empty)
		{
			entries = unchecked(entries + HashCode.Combine(entry.Key, entry.Value));
		}

		hash.Add(entries);
		return hash.ToHashCode();
	}
#pragma warning restore GBNP0003

	private static ReadOnlyDictionary<string, string>? Copy(IReadOnlyDictionary<string, string>? entries)
	{
		if (entries is null || entries.Count == 0)
		{
			return null;
		}

		Dictionary<string, string> copy = new(entries.Count, StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> entry in entries)
		{
			copy[entry.Key] = entry.Value ?? throw new ArgumentException("An additional secret has no value.", nameof(entries));
		}

		return new ReadOnlyDictionary<string, string>(copy);
	}

	private static bool SameEntries(IReadOnlyDictionary<string, string>? first, IReadOnlyDictionary<string, string>? second) =>
		first is null || second is null
			? first is null && second is null
			: first.Count == second.Count && first.All(entry => second.TryGetValue(entry.Key, out string? value) && string.Equals(entry.Value, value, StringComparison.Ordinal));

	/// <summary>
	/// Returns a fixed redacted representation.
	/// </summary>
	/// <returns>The string <c>DeviceCredentials { redacted }</c>.</returns>
	public override string ToString() => "DeviceCredentials { redacted }";
}
