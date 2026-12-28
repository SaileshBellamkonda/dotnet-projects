// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>
/// The entry of an X authority file through which the programs of a session reach a forwarded display. The process of the
/// account writes it with the program <c>xauth</c> into a file of its own, which ends with the endpoint.
/// </summary>
/// <remarks>Specification: RFC 4254 section 6.3.1.</remarks>
public sealed record SshAccountDisplayAuthority
{
	/// <summary>Gets the name of the authorization protocol, such as <c>MIT-MAGIC-COOKIE-1</c>.</summary>
	/// <value>Letters, digits, <c>-</c>, <c>_</c> and <c>.</c> only.</value>
	public required string Protocol { get; init; }

	/// <summary>Gets the cookie a program presents.</summary>
	/// <value>The bytes of the cookie.</value>
	public required ReadOnlyMemory<byte> Cookie { get; init; }

	/// <summary>Gets the program that writes the file.</summary>
	/// <value>A full path, or <see langword="null"/> for <c>xauth</c> at a system location.</value>
	public string? Program { get; init; }

	/// <summary>Gets what gives the display names of the entry, from the binding that was listened on.</summary>
	/// <value>A function of the binding.</value>
	public required Func<SshForwardingEndpoint, IReadOnlyList<string>> Names { get; init; }
}
