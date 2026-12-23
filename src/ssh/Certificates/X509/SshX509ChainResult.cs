// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// What a chain validator found.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5; RFC 5280 section 6.
/// </para>
/// </remarks>
public sealed class SshX509ChainResult
{
	/// <summary>Gets whether a path to a trusted root was built and passes every check.</summary>
	/// <value><see langword="false"/>, the default, refuses the key.</value>
	public bool IsTrusted { get; init; }

	/// <summary>Gets the path that was built.</summary>
	/// <value>
	/// The sender's certificate first and the trusted root last, so that revocation can be checked against each issuer.
	/// Empty when no path was built.
	/// </value>
	public IReadOnlyList<X509Certificate2> Path { get; init; } = [];

	/// <summary>Gets why the chain was refused.</summary>
	/// <value>A text for the log, which is not sent to the peer, or <see langword="null"/> when trusted.</value>
	public string? Reason { get; init; }
}
