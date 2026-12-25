// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The names of agent forwarding: the standard ones, and the ones with a domain that came before them.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 7.1, 7.2 and 7.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SshAgentForwardingNames
{
	public const string SESSION = "session";

	/// <summary>The extension by which a server says that it takes the standard names.</summary>
	public const string EXTENSION = "agent-forward";

	// Gap KEY-G10.
	public const string REQUEST = "agent-req";
	public const string CHANNEL = "agent-connect";
	public const string VENDOR_REQUEST = "auth-agent-req@openssh.com";
	public const string VENDOR_CHANNEL = "auth-agent@openssh.com";

	/// <summary>Gets the only version of the extension there is.</summary>
	public static ReadOnlySpan<byte> Version => "0"u8;
}
