// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The checks a retrieval of a configuration must pass before credentials are looked up, a slot is taken, or a connection is opened.
/// </summary>
/// <remarks>
/// A request that can never succeed fails here, without a device being contacted: a platform that has no command for the requested source and a caller that named none, and a keyed hash that is switched on
/// without a key. The messages are fixed text; they name the device type and the source, which the caller supplied, and nothing the device printed.
/// </remarks>
internal static class ConfigRetrievalPreflight
{
	/// <summary>Refuses a retrieval that cannot succeed.</summary>
	/// <param name="driver">The driver of the device type.</param>
	/// <param name="deviceType">The device type, for the message.</param>
	/// <param name="source">The configuration to read.</param>
	/// <param name="options">The retrieval options, or <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentNullException"><paramref name="driver"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The keyed hash is switched on without a usable key, or a key is set while it is off.</exception>
	/// <exception cref="DeviceUnsupportedException">The platform has no command for <paramref name="source"/> and <paramref name="options"/> names none.</exception>
	internal static void ThrowIfNotRetrievable(DeviceDriver driver, string deviceType, ConfigSource source, ConfigRetrievalOptions? options)
	{
		ArgumentNullException.ThrowIfNull(driver);
		ArgumentNullException.ThrowIfNull(deviceType);

		options?.ThrowIfHashKeyInvalid();

		if (options?.Command is null && driver.GetConfigCommand(source) is null)
		{
			throw new DeviceUnsupportedException($"Device type '{deviceType}' has no built-in command that displays the {source} configuration. Supply one with ConfigRetrievalOptions.Command.");
		}
	}
}
