// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A session protocol that no first-party package serves, and a platform of the tests' own making that a session over it reaches, for the tests of what a custom transport that a credential domain selects needs.
/// </summary>
/// <remarks>
/// The platform is the Linux shell under another name, so a scripted Linux device (the one <see cref="ScriptedTransportFactory"/> opens) serves it; its descriptor accepts the login of a transport that authenticates while it
/// connects, which is how the custom protocol logs in, so a credential domain that selected the custom protocol reaches it, under the key <see cref="KEY"/>, and a protocol that logs in with a dialog in the session does not.
/// </remarks>
internal static class CustomTransport
{
	/// <summary>The name of the custom transport; it is also the name its factory is registered under.</summary>
	internal const string NAME = "acmeline";

	/// <summary>The name of the platform.</summary>
	internal const string PLATFORM = "acme_linux";

	/// <summary>The only key of the platform: its name.</summary>
	internal const string KEY = PLATFORM;

	/// <summary>Gets the description of the custom session protocol that a credential domain selects to reach the platform.</summary>
	/// <value>A descriptor whose key is <see cref="NAME"/>.</value>
	internal static TransportDescriptor Protocol { get; } = TransportDescriptor.ForCustom(NAME);

	/// <summary>Gets the description of the platform: a Linux shell that accepts the login of a transport that authenticates while it connects, and nothing else.</summary>
	/// <value>A descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = LinuxShell.Descriptor with { Name = PLATFORM, AcceptedLogins = [TransportLoginStyle.TransportAuthenticated] };

	/// <summary>Creates a registry that holds the built-in drivers and the custom platform under <see cref="KEY"/>.</summary>
	/// <returns>A new registry.</returns>
	internal static DeviceDriverRegistry Registry() =>
		AllDrivers.Registry.ToBuilder().Add(KEY, static () => new DescriptorDriver(Descriptor)).Build();

	/// <summary>Creates a target that addresses the custom platform with a port, which a custom transport has no default for.</summary>
	/// <param name="port">The port.</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(int port = 4000) => new("device.example.com", Port: port, DeviceType: KEY);
}
