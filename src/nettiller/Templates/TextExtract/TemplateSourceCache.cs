// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The directory provider and the pack providers that the template sources of one container have created, so that their caches exist once for the container, whatever the number of its credential domains, and the
/// drivers of the container that decide which platforms its packs serve.
/// </summary>
/// <remarks>
/// <para>
/// The sources (<see cref="TemplateSources"/>) belong to the service collection and say which providers a composition needs; this holder belongs to the container, is registered as a singleton, and keeps the providers
/// that the container has created; a pack provider is kept for the pack and the single-template changes it was created for, its own and those that a lookup by name sees, found by the references to the three. A service collection that builds several containers therefore gives each container providers and caches of its own, as a provider that a singleton factory creates always had, so a
/// container that is built after the template files were edited reads the edited files.
/// </para>
/// <para>
/// A provider that cannot be created (a directory that does not exist) throws every time a composition asks for it; the failure is not remembered.
/// </para>
/// <para>
/// The drivers belong to the whole container, so the cache of the container is the one place that knows which platforms a registered device type lists (<see cref="IsListedByADriver"/>): the union, over the device types of the
/// driver registry and the aliases among them, of the platforms that <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> names, a fallback platform included. The pack providers ask it at lookup time: the registry is asked for at
/// every lookup, and its platforms are collected once for each registry instance, on the first lookup that needs them and never when a pack is added, so a driver that was removed stops the packs of its platform, whatever the order of
/// the calls that built the container. The directory provider does not ask it.
/// </para>
/// <para>
/// A driver factory, an override of <see cref="DeviceDriver.GetTemplatePlatforms(string)"/>, or a list that throws while it is read, during that collection drops the platforms of that device type, and only of that one, for the life of
/// the registry instance: the scan is not repeated for the same registry. This is a default that the owner can veto, consistent with the way the structured chain treats the fallback platforms of a device type whose driver cannot answer.
/// </para>
/// </remarks>
internal sealed class TemplateSourceCache
{
	private readonly Lock _gate = new();

	private readonly Func<DeviceDriverRegistry> _registry;

	private Listing? _listing;

	private DirectoryTemplateProvider? _directoryProvider;

	private readonly Dictionary<(TemplatePack Pack, PackChanges Changes, PackChanges ByName), PackTemplateProvider> _packProviders = new(PackKeyComparer.Instance);

	/// <summary>Initializes a new instance of the <see cref="TemplateSourceCache"/> class.</summary>
	/// <param name="registry">Gets the driver registry of the container; it is called every time a pack provider asks whether a platform is listed, so a registry that the container replaced is read as it is then.</param>
	/// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
	internal TemplateSourceCache(Func<DeviceDriverRegistry> registry)
	{
		ArgumentNullException.ThrowIfNull(registry);

		_registry = registry;
	}

	/// <summary>Determines whether some registered device type lists a platform: a name that <see cref="DeviceDriver.GetTemplatePlatforms(string)"/> returns for a device type of the driver registry, compared ignoring case.</summary>
	/// <param name="platform">The platform.</param>
	/// <returns><see langword="true"/> when a registered device type, an alias or a fallback list of a registered driver names <paramref name="platform"/>; otherwise <see langword="false"/>.</returns>
	/// <remarks>
	/// The registry is asked for on every call, and the platforms of its device types are collected once for each registry instance, on the first call that needs them, so a registry that is replaced is read again and the one of a
	/// container, which never changes, is read once. A device type whose driver cannot be created, whose override of the list throws, or whose list throws while it is read, lists nothing for the life of that registry instance: the failure costs the
	/// platforms of that device type and no other, and the scan is not repeated (as the structured chain treats the fallbacks of a platform).
	/// </remarks>
	internal bool IsListedByADriver(string platform)
	{
		ArgumentNullException.ThrowIfNull(platform);

		DeviceDriverRegistry registry = _registry();
		Listing? listing = Volatile.Read(ref _listing);
		if (listing is null || !ReferenceEquals(listing.Registry, registry))
		{
			// Two threads can both collect the platforms of a registry; the results are equal and one replaces the other.
			listing = new Listing(registry, PlatformsOf(registry));
			Volatile.Write(ref _listing, listing);
		}

		return listing.Platforms.Contains(platform);
	}

	/// <summary>Gets the directory provider of the container, creating it the first time it is asked for.</summary>
	/// <param name="path">The template directory.</param>
	/// <param name="templateOptions">The limits and the match timeout for the templates that the provider reads.</param>
	/// <returns>The one directory provider of the container.</returns>
	/// <exception cref="DirectoryNotFoundException">The template directory does not exist.</exception>
	internal DirectoryTemplateProvider DirectoryProvider(string path, TemplateOptions templateOptions)
	{
		lock (_gate)
		{
			return _directoryProvider ??= new DirectoryTemplateProvider(path, templateOptions);
		}
	}

	/// <summary>Gets the provider of a template pack, creating it the first time the container asks for that pack.</summary>
	/// <param name="pack">The pack, which must be readable (<see cref="PackTemplateProvider.CanRead"/>); two packs are the same pack only when they are the same instance.</param>
	/// <param name="templateOptions">The limits and the match timeout for the templates that the provider reads.</param>
	/// <param name="changes">The single-template changes of the host for this pack, or <see langword="null"/> for none; the same pack with another set of changes is another provider.</param>
	/// <param name="changesByName">The changes that a lookup by name sees, or <see langword="null"/> for the same as <paramref name="changes"/>; the same pack with another such set is another provider.</param>
	/// <returns>The one provider of the pack and its changes in the container.</returns>
	/// <exception cref="ArgumentException"><paramref name="pack"/> has no variant in the format of TextExtract.</exception>
	internal PackTemplateProvider PackProvider(TemplatePack pack, TemplateOptions templateOptions, PackChanges? changes = null, PackChanges? changesByName = null)
	{
		ArgumentNullException.ThrowIfNull(pack);

		PackChanges held = changes ?? PackChanges.None;
		PackChanges heldByName = changesByName ?? held;
		lock (_gate)
		{
			if (!_packProviders.TryGetValue((pack, held, heldByName), out PackTemplateProvider? provider))
			{
				provider = new PackTemplateProvider(pack, templateOptions, IsListedByADriver, held, heldByName);
				_packProviders.Add((pack, held, heldByName), provider);
			}

			return provider;
		}
	}

	private static HashSet<string> PlatformsOf(DeviceDriverRegistry registry)
	{
		HashSet<string> platforms = new(StringComparer.OrdinalIgnoreCase);
		foreach (string deviceType in registry.DeviceTypes)
		{
			platforms.UnionWith(PlatformsOf(registry, deviceType));
		}

		return platforms;
	}

	// Creating a driver validates its whole description, and a plug-in may override the list, so a device type whose driver cannot answer lists nothing, for as long as the registry is the one that was scanned.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The driver factory of a host and an override of GetTemplatePlatforms are third-party code; a failure there costs the platforms of that device type and nothing else.")]
	private static string[] PlatformsOf(DeviceDriverRegistry registry, string deviceType)
	{
		try
		{
			return [.. registry.Resolve(deviceType).GetTemplatePlatforms(deviceType)];
		}
		catch (Exception)
		{
			return [];
		}
	}

	// Two keys are the same key only when the pack and its two sets of changes are the same instances: a pack is not compared by value, and the changes of the host are a snapshot that belongs to one set of sources.
	private sealed class PackKeyComparer : IEqualityComparer<(TemplatePack Pack, PackChanges Changes, PackChanges ByName)>
	{
		internal static PackKeyComparer Instance { get; } = new();

		public bool Equals((TemplatePack Pack, PackChanges Changes, PackChanges ByName) x, (TemplatePack Pack, PackChanges Changes, PackChanges ByName) y) =>
			ReferenceEquals(x.Pack, y.Pack) && ReferenceEquals(x.Changes, y.Changes) && ReferenceEquals(x.ByName, y.ByName);

		public int GetHashCode((TemplatePack Pack, PackChanges Changes, PackChanges ByName) obj) =>
			HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Pack), RuntimeHelpers.GetHashCode(obj.Changes), RuntimeHelpers.GetHashCode(obj.ByName));
	}

	// The platforms that the device types of one registry list; a new instance for every registry that was asked about, so a holder is never changed after it was published.
	private sealed class Listing(DeviceDriverRegistry registry, HashSet<string> platforms)
	{
		internal DeviceDriverRegistry Registry { get; } = registry;

		internal HashSet<string> Platforms { get; } = platforms;
	}
}
