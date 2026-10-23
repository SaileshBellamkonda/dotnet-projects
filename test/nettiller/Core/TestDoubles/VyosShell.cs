// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The VyOS shell as the tests of the core need it: a platform description to derive from, for the tests that use a candidate-configuration device as a convenient one and do not test the VyOS platform itself.
/// </summary>
/// <remarks>
/// The driver of the VyOS platform lives in the Vyos driver package, whose types the core tests do not see. What they do see is the registry that the umbrella verbs of the driver packages build, so the description is read from there, through the public
/// surface of the registry: it is the one the registry answers for <c>vyos</c>, with the aliases of the platform, which a test that derives from it replaces with its own name.
/// </remarks>
internal static class VyosShell
{
	/// <summary>Gets the description of the VyOS platform, as the registry of the umbrella verbs answers it.</summary>
	/// <value>A descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = AllDrivers.Registry.Resolve("vyos").Platform;
}
