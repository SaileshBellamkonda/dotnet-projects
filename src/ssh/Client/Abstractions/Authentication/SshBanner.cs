// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// A banner of a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 5.4.
/// </para>
/// </remarks>
public sealed class SshBanner
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required int Port { get; init; }

	/// <summary>Gets the text.</summary>
	/// <value>
	/// Untrusted text within the configured length, with its control characters escaped apart from line breaks, which
	/// are kept. A longer banner is not cut: it ends the connection.
	/// </value>
	public required string Message { get; init; }

	/// <summary>Gets the language tag of the text.</summary>
	/// <value>Often empty.</value>
	public string LanguageTag { get; init; } = string.Empty;
}
