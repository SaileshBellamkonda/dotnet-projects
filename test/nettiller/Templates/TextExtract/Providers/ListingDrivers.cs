// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Builds the driver registries that the tests of the pack providers hand to the cache of a container: the built-in drivers, and a driver for each invented platform that a pack of a test declares, so that the platform is listed.
/// </summary>
internal static class ListingDrivers
{
	private static readonly ConcurrentDictionary<string, DeviceDriverRegistry> _registries = new(StringComparer.Ordinal);

	/// <summary>Gets a registry whose device types list every given platform: the built-in drivers, and a driver of its own for each platform that no built-in device type is registered under.</summary>
	/// <param name="platforms">The platforms to list.</param>
	/// <returns>The registry; the same instance for the same platforms, so the cache that holds it reads one registry for the whole run.</returns>
	internal static DeviceDriverRegistry Registry(params IReadOnlyList<string> platforms)
	{
		ArgumentNullException.ThrowIfNull(platforms);

		return _registries.GetOrAdd(string.Join('|', platforms), key => TestRegistries.Build(drivers => Add(drivers, platforms)));
	}

	/// <summary>Adds a driver of its own for each given platform that no built-in device type is registered under, so that a host whose packs declare the platforms lists them.</summary>
	/// <param name="drivers">The drivers scope of the host.</param>
	/// <param name="platforms">The platforms to list.</param>
	/// <returns>The same scope, for chaining.</returns>
	internal static IDriversBuilder Add(IDriversBuilder drivers, params IReadOnlyList<string> platforms)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(platforms);

		foreach (string platform in platforms.Where(static platform => !AllDrivers.Registry.IsSupported(platform)))
		{
			PlatformDescriptor descriptor = new() { Name = platform };
			_ = drivers.AddDriver(descriptor, () => new ListingDriver(descriptor));
		}

		return drivers;
	}

	/// <summary>A driver that has the description it is given and nothing else.</summary>
	/// <param name="platform">The description of the platform.</param>
	internal sealed class ListingDriver(PlatformDescriptor platform) : DeviceDriver(platform);

	/// <summary>A driver whose override of <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> throws.</summary>
	/// <param name="platform">The description of the platform.</param>
	internal sealed class ThrowingOverrideDriver(PlatformDescriptor platform) : DeviceDriver(platform)
	{
		/// <inheritdoc/>
		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => throw new InvalidOperationException("The template platforms cannot be listed.");
	}

	/// <summary>A driver that returns a list whose enumeration yields a name and then throws, as a lazy sequence that fails halfway does.</summary>
	/// <param name="platform">The description of the platform.</param>
	internal sealed class ThrowingListDriver(PlatformDescriptor platform) : DeviceDriver(platform)
	{
		/// <summary>The name that the list yields before it throws.</summary>
		internal const string YIELDED_NAME = "yielded_before_the_failure";

		/// <inheritdoc/>
		public override IReadOnlyList<string> GetTemplatePlatforms(string deviceType) => new FailingList();

		private sealed class FailingList : IReadOnlyList<string>
		{
			public int Count => 1;

			public string this[int index] => throw new NotSupportedException("The list fails while it is read.");

			public IEnumerator<string> GetEnumerator()
			{
				yield return YIELDED_NAME;
				throw new NotSupportedException("The list fails while it is enumerated.");
			}

			System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
		}
	}
}
