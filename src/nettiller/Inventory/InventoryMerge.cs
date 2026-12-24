// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// What one source of a composite answered.
/// </summary>
/// <param name="name">The name of the source.</param>
/// <param name="server">The server the source reports, or <see langword="null"/>.</param>
/// <param name="listing">The listing of the source.</param>
internal sealed class SourceListing(string name, InventoryServerIdentity? server, InventoryListing listing)
{
	/// <summary>Gets the name of the source.</summary>
	public string Name { get; } = name;

	/// <summary>Gets the server the source reports.</summary>
	public InventoryServerIdentity? Server { get; } = server;

	/// <summary>Gets the listing of the source.</summary>
	public InventoryListing Listing { get; } = listing;
}

/// <summary>
/// Merges the listings of the sources of a <see cref="CompositeDeviceInventorySource"/> into one listing. The rules are stated on that class.
/// </summary>
/// <remarks>
/// <para>
/// Entries are grouped by key over all sources first and matched by name second, so the order of the entries inside one source cannot change which of them are one device. Keys and names are looked up in dictionaries, so
/// the work grows with the number of entries and not with its square.
/// </para>
/// </remarks>
internal static class InventoryMerge
{
	/// <summary>Merges listings.</summary>
	/// <param name="sources">What the sources answered, the one with the highest priority first.</param>
	/// <param name="failed">The sources that could not be read.</param>
	/// <returns>The listing of the composite.</returns>
	public static InventoryListing Merge(IReadOnlyList<SourceListing> sources, IReadOnlyList<FailedInventorySource> failed)
	{
		List<Device> devices = [];
		List<SkippedDevice> duplicates = [];
		NameIndex names = new();
		foreach (Device group in GroupByKey(sources))
		{
			Device? match = group.Entries.SelectMany(item => names.Answering(item.Entry.Name)).FirstOrDefault(candidate => !candidate.SharesSourceOrServerWith(group));
			if (match is not null)
			{
				match.Absorb(group);
				names.AddOtherNames(match, group);
			}
			else if (names.IsKept(group.Name))
			{
				duplicates.Add(AsDuplicate(group));
			}
			else
			{
				devices.Add(group);
				names.Keep(group);
			}
		}

		List<DeviceInventoryEntry> entries = new(devices.Count);
		List<InventoryMergeConflict> conflicts = [.. sources.SelectMany(static source => source.Listing.MergeConflicts)];
		Dictionary<string, Device> keys = new(StringComparer.Ordinal);
		foreach (Device device in devices)
		{
			DeviceInventoryEntry entry = Compose(device);
			entries.Add(entry);
			conflicts.AddRange(Conflicts(device, entry.Name));
			foreach (Item item in device.Entries)
			{
				if (!string.IsNullOrWhiteSpace(item.Entry.DeviceKey))
				{
					keys[item.Entry.DeviceKey] = device;
				}
			}
		}

		IEnumerable<SkippedDevice> skipped = sources.SelectMany(source => source.Listing.SkippedDevices.Where(device => !IsListedElsewhere(device, source, keys, names)));
		return new InventoryListing
		{
			Entries = entries,
			SkippedDevices = [.. skipped, .. duplicates],
			MergeConflicts = conflicts,
			FailedSources = [.. sources.SelectMany(static source => source.Listing.FailedSources), .. failed],
			ServerFilters = [.. sources.SelectMany(static source => source.Listing.ServerFilters)],
			IsStale = sources.Any(static source => source.Listing.IsStale),
		};
	}

	// The entries with one key become one group; an entry without a key is a group of its own. Groups stand in the order of their first entry.
	private static List<Device> GroupByKey(IReadOnlyList<SourceListing> sources)
	{
		List<Device> groups = [];
		Dictionary<string, Device> byKey = new(StringComparer.Ordinal);
		int sequence = 0;
		foreach (SourceListing source in sources)
		{
			foreach (DeviceInventoryEntry entry in source.Listing.Entries)
			{
				string? key = string.IsNullOrWhiteSpace(entry.DeviceKey) ? null : entry.DeviceKey;
				if (key is null || !byKey.TryGetValue(key, out Device? group))
				{
					group = new Device();
					groups.Add(group);
					if (key is not null)
					{
						byKey.Add(key, group);
					}
				}

				group.Add(new Item(sequence++, source, entry));
			}
		}

		return groups;
	}

	private static DeviceInventoryEntry Compose(Device device)
	{
		if (device.Entries.Count == 1)
		{
			return device.Entries[0].Entry;
		}

		Item[] items = [.. device.Entries.OrderBy(static item => item.Sequence)];
		DeviceInventoryEntry composed = items[0].Entry;
		foreach (Item item in items.Skip(1))
		{
			DeviceInventoryEntry next = item.Entry;
			composed = composed with
			{
				Name = Filled(composed.Name, next.Name),
				Host = Filled(composed.Host, next.Host),
				Port = composed.Port ?? next.Port,
				DeviceType = Filled(composed.DeviceType, next.DeviceType),
				CredentialDomain = Filled(composed.CredentialDomain, next.CredentialDomain),
				DeviceKey = Filled(composed.DeviceKey, next.DeviceKey),
				EnterSequence = Filled(composed.EnterSequence, next.EnterSequence),
			};
		}

		return composed with { Attributes = Unite(items) };
	}

	[return: NotNullIfNotNull(nameof(kept))]
	private static string? Filled(string? kept, string? next) => string.IsNullOrWhiteSpace(kept) && !string.IsNullOrWhiteSpace(next) ? next : kept;

	// The attributes that a report reads come first, so that only custom fields are lost to the cap. Within that, the earlier source comes first.
	private static IReadOnlyDictionary<string, string> Unite(Item[] items)
	{
		OrderedDictionary<string, string> union = new(StringComparer.Ordinal);
		foreach (bool custom in (ReadOnlySpan<bool>)[false, true])
		{
			foreach (Item item in items)
			{
				IEnumerable<KeyValuePair<string, string>> attributes = item.Entry.Attributes
					.Where(pair => pair.Key.StartsWith(DeviceInventoryAttributes.CUSTOM_PREFIX, StringComparison.Ordinal) == custom)
					.OrderBy(static pair => pair.Key, StringComparer.Ordinal);
				foreach ((string name, string value) in attributes)
				{
					if (!union.TryGetValue(name, out string? kept) || (string.IsNullOrEmpty(kept) && !string.IsNullOrEmpty(value)))
					{
						union[name] = value;
					}
				}
			}
		}

		return InventoryFieldRules.LimitAttributes(union);
	}

	private static IEnumerable<InventoryMergeConflict> Conflicts(Device device, string name)
	{
		Item[] withHost = [.. device.Entries.Where(static item => !string.IsNullOrWhiteSpace(item.Entry.Host)).OrderBy(static item => item.Sequence)];
		return withHost
			.Skip(1)
			.Where(item => !string.Equals(item.Entry.Host, withHost[0].Entry.Host, StringComparison.OrdinalIgnoreCase))
			.Select(item => new InventoryMergeConflict(name, withHost[0].Source.Name, withHost[0].Entry.Host, item.Source.Name, item.Entry.Host))
			.Distinct();
	}

	private static SkippedDevice AsDuplicate(Device group)
	{
		DeviceInventoryEntry entry = Compose(group);
		return new SkippedDevice
		{
			Source = group.Entries[0].Source.Name,
			DeviceKey = entry.DeviceKey,
			Name = InventoryFieldRules.IsValidText(entry.Name) ? entry.Name : null,
			Reason = SkippedDeviceReason.DuplicateName,
			Attributes = entry.Attributes,
		};
	}

	// Another source lists the device under its key, or under its name; a name of the same server does not count, because two ids of one server are two devices.
	private static bool IsListedElsewhere(SkippedDevice skipped, SourceListing source, Dictionary<string, Device> keys, NameIndex names) =>
		(skipped.DeviceKey is not null && keys.TryGetValue(skipped.DeviceKey, out Device? sameKey) && sameKey.Sources.Any(other => other != source))
		|| names.Answering(skipped.Name).Any(device => device.Sources.Any(other => other != source && (source.Server is null || !source.Server.Equals(other.Server))));

	private readonly record struct Item(int Sequence, SourceListing Source, DeviceInventoryEntry Entry);

	// The entries that are one device.
	private sealed class Device
	{
		private readonly HashSet<InventoryServerIdentity> _servers = [];

		public List<Item> Entries { get; } = [];

		public HashSet<SourceListing> Sources { get; } = [];

		// The name the device is listed with: the first one that is filled, as for every field.
		public string Name => Entries.Select(static item => item.Entry.Name).FirstOrDefault(static name => !string.IsNullOrWhiteSpace(name)) ?? string.Empty;

		public void Add(Item item)
		{
			Entries.Add(item);
			_ = Sources.Add(item.Source);
			if (item.Source.Server is not null)
			{
				_ = _servers.Add(item.Source.Server);
			}
		}

		public void Absorb(Device other)
		{
			foreach (Item item in other.Entries)
			{
				Add(item);
			}
		}

		public bool SharesSourceOrServerWith(Device other) => Sources.Overlaps(other.Sources) || _servers.Overlaps(other._servers);
	}

	// The names that devices answer to: the name a device is listed with, and the further names of the entries it was merged from. An empty name is no name.
	private sealed class NameIndex
	{
		private readonly Dictionary<string, Device> _kept = new(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, Device> _other = new(StringComparer.OrdinalIgnoreCase);

		public bool IsKept(string name) => _kept.ContainsKey(name);

		public void Keep(Device device)
		{
			if (!string.IsNullOrWhiteSpace(device.Name))
			{
				_kept.Add(device.Name, device);
				AddOtherNames(device, device);
			}
		}

		public void AddOtherNames(Device device, Device from)
		{
			foreach (Item item in from.Entries)
			{
				if (!string.IsNullOrWhiteSpace(item.Entry.Name))
				{
					_ = _other.TryAdd(item.Entry.Name, device);
				}
			}
		}

		public IEnumerable<Device> Answering(string? name)
		{
			if (string.IsNullOrWhiteSpace(name))
			{
				yield break;
			}

			if (_kept.TryGetValue(name, out Device? kept))
			{
				yield return kept;
			}

			if (_other.TryGetValue(name, out Device? other))
			{
				yield return other;
			}
		}
	}
}
