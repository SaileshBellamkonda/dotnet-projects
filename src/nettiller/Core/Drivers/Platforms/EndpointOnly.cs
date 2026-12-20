// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers.Platforms;

/// <summary>
/// The description of a device without a shell, which is reached only by protocols that bring their own connection.
/// </summary>
/// <remarks>
/// <para>
/// The key <c>endpoint_only</c> gives such a device a registered device type, so that the policies, the audit and the telemetry of a call name one. It accepts no login style, so a command, a configuration call and every other call over a
/// session protocol is refused. A package that knows a particular device of this kind registers a platform of its own with <see cref="PlatformDescriptor.HasNoShell"/> set.
/// </para>
/// </remarks>
internal static class EndpointOnlyPlatform
{
#pragma warning disable GBNP0003 // the shell-less platform belongs to the experimental endpoint model
	/// <summary>Gets the description of the platform.</summary>
	/// <value>An immutable descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = new()
	{
		Name = "endpoint_only",
		HasNoShell = true,
		AcceptedLogins = [],
	};
#pragma warning restore GBNP0003
}

/// <summary>
/// The driver of a device without a shell. No session is opened with it, because its platform accepts no login style; it exists so that the device type has a registration like every other.
/// </summary>
internal sealed class EndpointOnlyDriver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="EndpointOnlyDriver"/> class.</summary>
	internal EndpointOnlyDriver()
		: base(EndpointOnlyPlatform.Descriptor)
	{
	}
}
