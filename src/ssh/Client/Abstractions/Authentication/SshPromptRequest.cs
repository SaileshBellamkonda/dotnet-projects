// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// A round of questions a server sent.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4256 section 3.2.
/// </para>
/// </remarks>
public sealed class SshPromptRequest
{
	/// <summary>Gets the name of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required string HostName { get; init; }

	/// <summary>Gets the port of the server.</summary>
	/// <value>As the caller gave it.</value>
	public required int Port { get; init; }

	/// <summary>Gets the user that authenticates.</summary>
	/// <value>The user name.</value>
	public required string UserName { get; init; }

	/// <summary>Gets the round.</summary>
	/// <value>
	/// Its texts have their control characters escaped, apart from line breaks, which are kept, so that an instruction
	/// of several lines arrives as several lines.
	/// </value>
	public required SshPromptRound Round { get; init; }
}
