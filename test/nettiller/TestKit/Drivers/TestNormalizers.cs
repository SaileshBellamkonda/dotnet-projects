// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Drivers;

/// <summary>
/// The configuration normalizer that the container of a host with the default drivers hands to the client, for the test doubles that hash a configuration and are not about the container.
/// </summary>
/// <remarks>
/// <para>
/// A normalizer that is made with its public constructor knows the built-in platforms only, so it does not apply the rules that a driver package contributes: once the configuration data of a platform leaves the core, the hash it makes for that platform
/// differs from the one a client of a real host makes. The normalizer of this class is read from the container of a host that added the default drivers, so a double that hashes with it hashes the way that client does.
/// </para>
/// <para>
/// It is read from the container once and shared; it is immutable and thread safe, and the container it came from is not needed afterwards.
/// </para>
/// </remarks>
internal static class TestNormalizers
{
	private static readonly Lazy<ConfigNormalizer> _default = new(Build);

	/// <summary>Gets the normalizer of a host with the default drivers.</summary>
	/// <value>The shared normalizer.</value>
	internal static ConfigNormalizer Default => _default.Value;

	private static ConfigNormalizer Build()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();
		return provider.GetRequiredService<ConfigNormalizer>();
	}
}
