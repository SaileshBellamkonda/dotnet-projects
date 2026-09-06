// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// How a session is authenticated on a transport.
/// </summary>
/// <remarks>
/// <para>
/// A <see cref="TransportDescriptor"/> names the style in <see cref="TransportDescriptor.Login"/>, so that the core knows where the login of a session takes place without knowing the protocol: in the transport, before the
/// session starts, or in the dialog of the session itself.
/// </para>
/// <para>
/// The zero value is <see cref="Unspecified"/>, a sentinel for a style that was never chosen: a descriptor refuses it and any number that is not a member of the enumeration, so a style cannot come from <see langword="default"/> or from a stale number.
/// </para>
/// </remarks>
public enum TransportLoginStyle
{
	/// <summary>The sentinel for "not set": the zero value of the enumeration, which no descriptor may carry; <see cref="TransportDescriptor.Login"/> refuses it, so that a login style is always chosen on purpose and never arrives by default.</summary>
	Unspecified = 0,

	/// <summary>The transport authenticates while it connects; the session starts at an authenticated shell and runs the post-authentication hook of the driver.</summary>
	TransportAuthenticated = 1,

	/// <summary>The transport only carries bytes; the login is a dialog in the session (user name and password prompts), which the driver runs and the connection timeout bounds.</summary>
	InBandDialog = 2,
}
