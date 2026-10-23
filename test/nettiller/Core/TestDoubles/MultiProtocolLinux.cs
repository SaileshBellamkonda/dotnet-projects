// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The Linux shell as a platform that accepts every login style the tests use, for the tests of what a credential domain does with the protocol it selected, whichever protocol that is.
/// </summary>
/// <remarks>
/// The built-in Linux platform accepts the login of a transport that authenticates while it connects only, so a credential domain that selected a protocol whose login is a dialog is refused for it. The registry of this class
/// replaces <c>linux</c> by the same shell that accepts a login dialog too (the login of Telnet), and holds the custom platform of <see cref="CustomTransport"/> too, so one registry serves a test whatever descriptor it pairs
/// with the device type.
/// </remarks>
internal static class MultiProtocolLinux
{
	/// <summary>Gets the description of the Linux shell that accepts the login of a transport and a login dialog.</summary>
	/// <value>A descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = LinuxShell.Descriptor with { AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog] };

	/// <summary>Creates a registry that holds the built-in drivers, <c>linux</c> over every login style of the tests, and the custom platform of <see cref="CustomTransport"/>.</summary>
	/// <returns>A new registry.</returns>
	internal static DeviceDriverRegistry Registry() =>
		AllDrivers.Registry.ToBuilder()
			.Add("linux", static () => new DescriptorDriver(Descriptor))
			.Add(CustomTransport.KEY, static () => new DescriptorDriver(CustomTransport.Descriptor))
			.Build();
}
