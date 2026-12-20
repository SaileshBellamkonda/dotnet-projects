// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// The one place where a platform and the session protocol of a credential domain are matched, by the way the protocol logs in, and where the fixed refusals of the match and of a login style are kept.
/// </summary>
/// <remarks>
/// <para>
/// The registry, the connection resolver, the session factory and the session all ask here, so that a call is judged by the same rule wherever it is first checked. A call needs a session protocol (the credential domain
/// selected one, so its <see cref="TransportDescriptor"/> exists) whose login style (<see cref="TransportDescriptor.Login"/>) the platform accepts (<see cref="PlatformDescriptor.AcceptedLogins"/>). The name of the protocol is
/// not part of the match, so a protocol that a package adds is accepted by every platform that accepts the way it logs in. The name of the transport factory is not part of it either.
/// </para>
/// <para>
/// The refusals of the match, and that of a platform without a shell, are <see cref="DeviceUnsupportedException"/> with a fixed text that quotes nothing: neither the device type nor the protocol comes back in a message.
/// </para>
/// </remarks>
internal static class ProtocolSupport
{
	/// <summary>The message for a call whose credential domain selected no session protocol.</summary>
	internal const string NO_PROTOCOL = "No session protocol is selected for this credential domain. Select one with the matching Use...Protocol verb on the NetTiller builder.";

	/// <summary>The message for a call whose device type has a platform that does not accept the login style of the session protocol of the credential domain.</summary>
	internal const string NOT_SUPPORTED = "The driver of this device type does not support the session protocol of this credential domain. Select a protocol that the driver supports with the matching Use...Protocol verb, or use another device type.";

	/// <summary>The message for a call over a session protocol to a device type whose platform has no shell (<see cref="PlatformDescriptor.HasNoShell"/>).</summary>
	internal const string NO_SHELL = "This device type has no shell, so it takes no session protocol. Use a client of one of its endpoint protocols, or another device type.";

	/// <summary>The message for a login style that is neither of the two styles: the unset value, or a number that is not a member of <see cref="TransportLoginStyle"/>.</summary>
	internal const string UNDEFINED_LOGIN_STYLE = "A login style must be TransportAuthenticated or InBandDialog.";

	/// <summary>Requires that the credential domain selected a session protocol.</summary>
	/// <param name="transport">The descriptor of the session protocol, or <see langword="null"/> when the domain selected none.</param>
	/// <returns><paramref name="transport"/>, which is not <see langword="null"/>.</returns>
	/// <exception cref="DeviceUnsupportedException"><paramref name="transport"/> is <see langword="null"/>; the message is fixed (<see cref="NO_PROTOCOL"/>).</exception>
	internal static TransportDescriptor RequireSelected(TransportDescriptor? transport) =>
		transport ?? throw new DeviceUnsupportedException(NO_PROTOCOL);

	/// <summary>Requires that the credential domain selected a session protocol whose login style a platform accepts.</summary>
	/// <param name="platform">The description of the platform of the device type.</param>
	/// <param name="transport">The descriptor of the session protocol, or <see langword="null"/> when the domain selected none.</param>
	/// <returns><paramref name="transport"/>, which is not <see langword="null"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no shell (<see cref="NO_SHELL"/>), which is said first because no protocol would do; the domain selected no protocol (<see cref="NO_PROTOCOL"/>); or the platform does not list the login style of the protocol (<see cref="NOT_SUPPORTED"/>); the messages are fixed.</exception>
	/// <remarks>
	/// The list of the platform holds only the two login styles (a description that lists another value does not validate, so no driver is built on it), so a descriptor whose style is no style is refused here as any style the platform
	/// does not accept is, and never reaches the code that logs in. A platform with a login dialog accepts an in-band dialog (<see cref="PlatformDescriptor.AcceptedLogins"/>).
	/// </remarks>
	internal static TransportDescriptor Require(PlatformDescriptor platform, TransportDescriptor? transport)
	{
		ArgumentNullException.ThrowIfNull(platform);
#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model
		if (platform.HasNoShell)
#pragma warning restore GBNP0003
		{
			throw new DeviceUnsupportedException(NO_SHELL);
		}

		TransportDescriptor selected = RequireSelected(transport);
		foreach (TransportLoginStyle accepted in platform.AcceptedLogins)
		{
			if (accepted == selected.Login)
			{
				return selected;
			}
		}

		throw new DeviceUnsupportedException(NOT_SUPPORTED);
	}
}
