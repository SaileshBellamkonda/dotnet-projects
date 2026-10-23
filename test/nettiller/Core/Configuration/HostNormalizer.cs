// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The normalizer that the container of a host with the default drivers hands to the client, for the tests that need a normalizer and are not about the container: the hash and the normalized text of a test are made with the normalizer
/// that a client of such a host uses.
/// </summary>
/// <remarks>
/// The normalizer is read from the container once and shared; it is immutable and thread safe, and the container it came from is not needed afterwards (the registry of the drivers is a plain object, as for <see cref="AllDrivers"/>).
/// </remarks>
internal static class HostNormalizer
{
	private static readonly Lazy<ConfigNormalizer> _instance = new(Build);

	/// <summary>Gets the normalizer of a host with the default drivers.</summary>
	/// <value>The shared normalizer.</value>
	internal static ConfigNormalizer Instance => _instance.Value;

	private static ConfigNormalizer Build()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}
}
