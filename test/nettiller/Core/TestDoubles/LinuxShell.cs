// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// The Linux shell as the tests of the core need it: a platform description to derive from, and a driver to register, for the tests that use a shell as a convenient device and do not test the Linux platform itself.
/// </summary>
/// <remarks>
/// The driver of the Linux platform lives in the Linux driver package, whose types the core tests do not see. What they do see is the registry that the umbrella verbs of the driver packages build, so both members read the platform from there, through
/// the public surface of the registry: the description is the one the registry answers for <c>linux</c> and the driver is a fresh one for each call, as for every session.
/// </remarks>
internal static class LinuxShell
{
	/// <summary>Gets the description of the Linux platform, as the registry of the umbrella verbs answers it.</summary>
	/// <value>A descriptor that validates clean.</value>
	internal static PlatformDescriptor Descriptor { get; } = AllDrivers.Registry.Resolve("linux").Platform;

	/// <summary>Creates a driver of the Linux platform.</summary>
	/// <returns>A new driver, as the registry creates one for a session.</returns>
	internal static DeviceDriver Driver() => AllDrivers.Registry.Resolve("linux");

	/// <summary>Gets the file-transfer command set of the Linux platform, the only built-in set that stages an upload, as the registry of the umbrella verbs holds it.</summary>
	/// <returns>The command set that the registry holds for <c>linux</c>.</returns>
	internal static FileTransferCommandSet CommandSet() =>
		AllDrivers.Registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? commandSet) ? commandSet : throw new InvalidOperationException("The registry of the umbrella verbs holds no file-transfer command set for linux.");
}
