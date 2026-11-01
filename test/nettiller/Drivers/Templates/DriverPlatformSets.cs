// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// The template platforms that the drivers of the default registry ask for, in all and by the assembly that defines the driver.
/// </summary>
/// <remarks>
/// <para>
/// The default registry is the one a host gets from <c>AddNetTiller().ConfigureDrivers(drivers => drivers.AddDefaultDrivers())</c>, vendor drivers included. The platform file of a folder is compared with the platforms of its own drivers:
/// the folder of a vendor with the drivers that the vendor assembly defines; the shared platform file with the drivers whose defining assembly has no folder of vendor templates. A vendor whose driver has moved but whose templates have not
/// has no folder, so the shared file still lists its platforms; once its templates move, it has a folder and its own platform file, and the shared file no longer lists them.
/// </para>
/// <para>
/// The grouping assumes that the move of a vendor removes the row of its driver from the built-in drivers and that the driver type is defined in the assembly of the vendor project; the first vendor project confirms or corrects it.
/// </para>
/// </remarks>
internal sealed class DriverPlatformSets
{
	private static readonly Lazy<DriverPlatformSets> _real = new(static () => Build(null));

	private readonly IReadOnlyDictionary<string, IReadOnlySet<string>> _byAssembly;

	/// <summary>Initializes a new instance of the <see cref="DriverPlatformSets"/> class.</summary>
	/// <param name="defaults">The template platforms of the default registry.</param>
	/// <param name="byAssembly">The template platforms of the drivers of the default registry, by the simple name of the assembly that defines the driver.</param>
	internal DriverPlatformSets(IReadOnlySet<string> defaults, IReadOnlyDictionary<string, IReadOnlySet<string>> byAssembly)
	{
		ArgumentNullException.ThrowIfNull(defaults);
		ArgumentNullException.ThrowIfNull(byAssembly);

		Default = defaults;
		_byAssembly = byAssembly;
	}

	/// <summary>Gets the sets of the real default registry, built once for the test process.</summary>
	internal static DriverPlatformSets Real => _real.Value;

	/// <summary>Gets the template platforms of the default registry.</summary>
	internal IReadOnlySet<string> Default { get; }

	/// <summary>Gets the template platforms of the drivers that belong to the folder of a vendor.</summary>
	/// <param name="vendor">The folder.</param>
	/// <param name="vendors">All folders: the shared platform file and the folder of every vendor that has one.</param>
	/// <returns>
	/// For a vendor, the platforms of the drivers that its assembly defines (none when the registry holds no such driver). For the shared platform file, the platforms of the drivers whose defining assembly is the assembly of no folder in
	/// <paramref name="vendors"/>.
	/// </returns>
	internal IReadOnlySet<string> Of(VendorTemplates vendor, IReadOnlyList<VendorTemplates> vendors)
	{
		ArgumentNullException.ThrowIfNull(vendor);
		ArgumentNullException.ThrowIfNull(vendors);

		if (vendor.DriverAssembly is not null)
		{
			return _byAssembly.TryGetValue(vendor.DriverAssembly, out IReadOnlySet<string>? own) ? own : new HashSet<string>(StringComparer.Ordinal);
		}

		HashSet<string> withFolder = new(vendors.Where(static other => other.DriverAssembly is not null).Select(static other => other.DriverAssembly!), StringComparer.Ordinal);
		return new HashSet<string>(_byAssembly.Where(pair => !withFolder.Contains(pair.Key)).SelectMany(static pair => pair.Value), StringComparer.Ordinal);
	}

	/// <summary>Builds the registry of a host with every vendor driver, and more drivers, and reads the platforms of its drivers.</summary>
	/// <param name="configure">A callback of the drivers scope that runs after every vendor driver was added, or <see langword="null"/> for none.</param>
	/// <returns>The sets.</returns>
	internal static DriverPlatformSets Build(Action<IDriversBuilder>? configure)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(drivers =>
		{
#pragma warning disable GBNP0001 // The template folders of the experimental package are checked as the others are.
			_ = drivers.AddDefaultDrivers().AddHuaweiDrivers();
#pragma warning restore GBNP0001
			configure?.Invoke(drivers);
		});
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Dictionary<string, IReadOnlySet<string>> byAssembly = new(StringComparer.Ordinal);
		foreach (IGrouping<string, string> group in registry.DeviceTypes.GroupBy(deviceType => registry.Resolve(deviceType).GetType().Assembly.GetName().Name!, StringComparer.Ordinal))
		{
			byAssembly[group.Key] = PlatformsOf(registry, group);
		}

		return new DriverPlatformSets(PlatformsOf(registry, registry.DeviceTypes), byAssembly);
	}

	private static HashSet<string> PlatformsOf(DeviceDriverRegistry registry, IEnumerable<string> deviceTypes) =>
		[.. deviceTypes.SelectMany(deviceType => registry.Resolve(deviceType).GetTemplatePlatforms(deviceType))];
}
