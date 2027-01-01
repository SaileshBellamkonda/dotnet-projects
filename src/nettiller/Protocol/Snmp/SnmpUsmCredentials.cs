// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Protocol.Snmp.Security;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>Reads the user of the user-based security model from the credentials of a device and the options.</summary>
/// <remarks>The security level is the one the protocols of the options give, so a missing secret is refused and never lowers it. No message holds a value of the credentials.</remarks>
internal static class SnmpUsmCredentials
{
	/// <summary>The entry of <see cref="DeviceCredentials.Additional"/> that holds the authentication secret.</summary>
	public const string AUTH_SECRET = "usm.auth-secret";

	/// <summary>The entry of <see cref="DeviceCredentials.Additional"/> that holds the privacy secret.</summary>
	public const string PRIV_SECRET = "usm.priv-secret";

	// RFC 3414 section 2.4.
	private const int MAX_USER_NAME_OCTETS = 32;

	// RFC 3414 section 11.2.
	private const int MIN_SECRET_CHARACTERS = 8;

	/// <summary>Reads the user and checks that it can be used, before anything is sent.</summary>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A protocol does not exist, privacy is asked for without authentication, or the user name or a secret that the level needs is missing or unfit.</exception>
	public static UsmUser From(DeviceCredentials credentials, SnmpOptions options)
	{
		ArgumentNullException.ThrowIfNull(credentials);
		ArgumentNullException.ThrowIfNull(options);
		SnmpAuthProtocol authProtocol = options.AuthProtocol;
		SnmpPrivProtocol privProtocol = options.PrivProtocol;
		if (!Enum.IsDefined(authProtocol) || !Enum.IsDefined(privProtocol))
		{
			throw new ArgumentException("The SNMP options name a protocol that does not exist.", nameof(options));
		}

		if (privProtocol != SnmpPrivProtocol.None && authProtocol == SnmpAuthProtocol.None)
		{
			throw new ArgumentException("SNMPv3 privacy needs authentication. Set AuthProtocol in the SNMP options, or set PrivProtocol to None.", nameof(options));
		}

		if (credentials.Username is not { Length: > 0 } name || Encoding.UTF8.GetByteCount(name) > MAX_USER_NAME_OCTETS)
		{
			throw new ArgumentException("SNMPv3 needs a user name of 1 to 32 octets in the credentials.", nameof(credentials));
		}

		return new UsmUser(
			name,
			authProtocol,
			authProtocol == SnmpAuthProtocol.None ? default : Secret(credentials, AUTH_SECRET),
			privProtocol,
			privProtocol == SnmpPrivProtocol.None ? default : Secret(credentials, PRIV_SECRET));
	}

	private static byte[] Secret(DeviceCredentials credentials, string entry) =>
		credentials.Additional?.GetValueOrDefault(entry) is { Length: >= MIN_SECRET_CHARACTERS } secret
			? Encoding.UTF8.GetBytes(secret)
			: throw new ArgumentException($"The SNMPv3 security level needs the secret '{entry}' of at least 8 characters in the additional credentials.", nameof(credentials));
}
