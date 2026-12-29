// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The names of X11 forwarding.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 section 6.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
internal static class SshX11Names
{
	public const string REQUEST = "x11-req";
	public const string CHANNEL = "x11";

	/// <summary>The one authentication protocol a display of this package asks for.</summary>
	public const string COOKIE_PROTOCOL = "MIT-MAGIC-COOKIE-1";

	/// <summary>The TCP port of display 0; display N listens on the port N above it.</summary>
	/// <remarks>The service name registry of IANA gives X11 the ports 6000 to 6063.</remarks>
	// Gap FWD-G10.
	public const int FIRST_PORT = 6000;

	/// <summary>The highest display number that still has a port.</summary>
	public const int LAST_DISPLAY = ushort.MaxValue - FIRST_PORT;
}
