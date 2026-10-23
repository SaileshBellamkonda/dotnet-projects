// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A driver that is nothing but a descriptor: every behaviour is the base one, so a test exercises the engine with a platform of its own making.
/// </summary>
/// <param name="descriptor">The description of the platform.</param>
public sealed class DescriptorDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor)
{
	/// <summary>Creates a registry that serves one descriptor under its name.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <returns>A registry whose driver for the name of <paramref name="descriptor"/> is a <see cref="DescriptorDriver"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The description does not validate.</exception>
	/// <exception cref="InvalidOperationException">The name of <paramref name="descriptor"/> cannot be served by a driver of this class: it is the name of the generic driver, which cannot be removed, or an alias of a built-in driver.</exception>
	/// <remarks>
	/// <para>
	/// The registry starts from the built-in drivers. A built-in driver under the name of <paramref name="descriptor"/> is removed first, so the driver of the test serves the name and the built-in one does not.
	/// </para>
	/// <para>
	/// Removing a built-in driver by its name takes everything that hangs on it with it: its aliases, and its file-transfer command set when no other driver names it, so a descriptor named <c>cisco_ios</c> leaves a registry without
	/// <c>cisco_xe</c>, <c>cisco_ioswlc</c> and the <c>cisco_ios</c> command set. The <see cref="InvalidOperationException"/> is thrown when the name cannot be served that way: it is the protected <c>generic</c>, or a built-in alias such as <c>cisco_xe</c>.
	/// </para>
	/// </remarks>
	public static DeviceDriverRegistry RegistryOf(PlatformDescriptor descriptor)
	{
		ArgumentNullException.ThrowIfNull(descriptor);

		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.RemoveDriver(descriptor.Name).AddDriver(descriptor, () => new DescriptorDriver(descriptor)));
		return registry.TryResolve(descriptor.Name, out DeviceDriver? driver) && driver is DescriptorDriver
			? registry
			: throw new InvalidOperationException($"The registry does not serve '{descriptor.Name}' with a driver of the test: the name is held by a driver that cannot be removed or by an alias.");
	}

	/// <summary>Opens a session over a transport with a driver made of a descriptor.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <param name="transport">The scripted device.</param>
	/// <param name="time">The fake clock.</param>
	/// <param name="logger">The logger of the session, or <see langword="null"/>.</param>
	/// <param name="secret">The enable secret; <see langword="null"/> for none.</param>
	/// <returns>The prepared session.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/>, <paramref name="transport"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	public static Task<DeviceSession> OpenAsync(PlatformDescriptor descriptor, ScriptedDeviceTransport transport, ManualTimeProvider time, ILogger? logger = null, string? secret = TestSessions.SECRET)
	{
		ArgumentNullException.ThrowIfNull(descriptor);
		ArgumentNullException.ThrowIfNull(transport);
		ArgumentNullException.ThrowIfNull(time);

		return TestSessions.OpenAsync(transport, TestSessions.Options(descriptor.Name, time, secret: secret, logger: logger, driverRegistry: RegistryOf(descriptor)));
	}
}
