// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// A restriction or a note that goes with an authorized key. RFC 4819 calls it an attribute.
/// </summary>
/// <param name="Name">The attribute name, for example <c>command-override</c> or <c>from</c>.</param>
/// <param name="Value">The attribute value, possibly empty.</param>
/// <param name="IsCritical">
/// <see langword="true"/> when the key must not be used by a server that does not apply the attribute.
/// </param>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public readonly record struct SshAuthorizedKeyOption(string Name, string Value, bool IsCritical)
{
	/// <summary>The private attribute that refuses a pseudo-terminal, whatever its value is.</summary>
	public const string NO_TERMINAL = $"pty@{SshPrivateNames.DOMAIN}";

	/// <summary>
	/// The private attribute that lists, separated by commas, the only host and port pairs a forwarding may connect to,
	/// each as <c>host:port</c>, an IPv6 address in square brackets.
	/// </summary>
	public const string PERMIT_OPEN = $"permit-open@{SshPrivateNames.DOMAIN}";

	/// <summary>
	/// The private attribute that lists, separated by commas, the only places the server may listen on for the client,
	/// each as <c>host:port</c> or as <c>port</c> for any address.
	/// </summary>
	public const string PERMIT_LISTEN = $"permit-listen@{SshPrivateNames.DOMAIN}";
}
