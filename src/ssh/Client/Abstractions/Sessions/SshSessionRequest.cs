// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>
/// What is set up before a shell or command starts.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 6.2 and 6.4.
/// </para>
/// </remarks>
public sealed class SshSessionRequest
{
	/// <summary>Gets the pseudo-terminal to ask for.</summary>
	/// <value><see langword="null"/>, the default, for none.</value>
	public SshTerminalRequest? Terminal { get; init; }

	/// <summary>Gets the environment variables to set.</summary>
	/// <value>Name and value. A server can refuse any of them, which does not stop the start.</value>
	public IReadOnlyDictionary<string, string> Environment { get; init; } = ReadOnlyDictionary<string, string>.Empty;
}
