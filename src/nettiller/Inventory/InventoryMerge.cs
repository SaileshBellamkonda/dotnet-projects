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
/// Entries are grouped by key over all sources first and matched by name second, so the order of the entries inside one source cannot change which of them are one device. Keys and names are looked up in dictionaries, and
/// the devices that carry a name are passed over once for each source, so the work grows with the number of entries and not with its square, also when very many devices carry one name.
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
			Device? match = names.FindMatch(group);
			if (match is not null)
			{
				string listedAs = match.Name;
				match.Absorb(group);
				names.Relist(match, listedAs);
				names.AddNames(match, group);
			}
			else if (names.IsListed(group.Name))
			{
				duplicates.Add(AsDuplicate(group, Compose(group)));
			}
			else
			{
				devices.Add(group);
				names.List(group);
			}
		}

		List<DeviceInventoryEntry> entries = new(devices.Count);
		List<InventoryMergeConflict> conflicts = [.. sources.SelectMany(static source => source.Listing.MergeConflicts)];
		Dictionary<string, Device> keys = new(StringComparer.Ordinal);
		HashSet<string> listed = new(StringComparer.OrdinalIgnoreCase);
		foreach (Device device in devices)
		{
			DeviceInventoryEntry entry = Compose(device);

			// A merge can give a device a name that another one already has. Of the two the device of the earlier source stays.
			if (!string.IsNullOrWhiteSpace(entry.Name) && !listed.Add(entry.Name))
			{
				device.IsDropped = true;
				duplicates.Add(AsDuplicate(device, entry));
				continue;
			}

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

		IEnumerable<SkippedDevice> skipped = sources.SelectMany(source => NotListedElsewhere(source, keys, names));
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

		// The host the device is listed with. What says how to sign in is taken only from the first entry and from entries that name this host, because a later source chose it for the address
		// that it lists: whoever edits an earlier source must not have it sent to a host of their choice by giving a device the same name.
		string? host = Array.Find(items, static item => !string.IsNullOrWhiteSpace(item.Entry.Host)).Entry?.Host;
		foreach (Item item in items.Skip(1))
		{
			DeviceInventoryEntry next = item.Entry;
			bool namesHost = string.Equals(next.Host, host, StringComparison.OrdinalIgnoreCase);
			composed = composed with
			{
				Name = Filled(composed.Name, next.Name),
				Host = Filled(composed.Host, next.Host),
				Port = namesHost ? composed.Port ?? next.Port : composed.Port,
				DeviceType = namesHost ? Filled(composed.DeviceType, next.DeviceType) : composed.DeviceType,
				CredentialDomain = namesHost ? Filled(composed.CredentialDomain, next.CredentialDomain) : composed.CredentialDomain,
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

	private static SkippedDevice AsDuplicate(Device group, DeviceInventoryEntry entry) =>
		new()
		{
			Source = group.Entries[0].Source.Name,
			DeviceKey = entry.DeviceKey,
			Name = InventoryFieldRules.IsValidText(entry.Name) ? entry.Name : null,
			Reason = SkippedDeviceReason.DuplicateName,
			Attributes = entry.Attributes,
		};

	// The skipped devices of a source that no other source lists, under their key or under their name. A name of the same server does not count, because two ids of one server are two devices.
	private static IEnumerable<SkippedDevice> NotListedElsewhere(SourceListing source, Dictionary<string, Device> keys, NameIndex names)
	{
		// Each name is looked up once, however often the source skipped it: very many devices can carry one name.
		Dictionary<string, bool> byName = new(StringComparer.OrdinalIgnoreCase);
		foreach (SkippedDevice skipped in source.Listing.SkippedDevices)
		{
			if (skipped.DeviceKey is not null && keys.TryGetValue(skipped.DeviceKey, out Device? sameKey) && sameKey.Sources.Any(other => other != source))
			{
				continue;
			}

			if (string.IsNullOrWhiteSpace(skipped.Name))
			{
				yield return skipped;
				continue;
			}

			if (!byName.TryGetValue(skipped.Name, out bool listed))
			{
				listed = names.Answering(skipped.Name).Any(device => !device.IsDropped && device.Sources.Any(other => other != source && (source.Server is null || !source.Server.Equals(other.Server))));
				byName.Add(skipped.Name, listed);
			}

			if (!listed)
			{
				yield return skipped;
			}
		}
	}

	private readonly record struct Item(int Sequence, SourceListing Source, DeviceInventoryEntry Entry);

	// The entries that are one device.
	private sealed class Device
	{
		private readonly HashSet<InventoryServerIdentity> _servers = [];

		private int _namedBy = int.MaxValue;

		public List<Item> Entries { get; } = [];

		public HashSet<SourceListing> Sources { get; } = [];

		/// <summary>Gets the name the device is listed with: that of the earliest entry that has one, as for every field. It changes when a merge brings an earlier entry.</summary>
		public string Name { get; private set; } = string.Empty;

		/// <summary>Gets or sets whether the device is left out because another one has its name.</summary>
		public bool IsDropped { get; set; }

		public void Add(Item item)
		{
			Entries.Add(item);
			_ = Sources.Add(item.Source);
			if (item.Source.Server is not null)
			{
				_ = _servers.Add(item.Source.Server);
			}

			if (item.Sequence < _namedBy && !string.IsNullOrWhiteSpace(item.Entry.Name))
			{
				_namedBy = item.Sequence;
				Name = item.Entry.Name;
			}
		}

		public void Absorb(Device other)
		{
			foreach (Item item in other.Entries)
			{
				Add(item);
			}
		}

		public bool Holds(SourceListing source) => Sources.Contains(source) || (source.Server is not null && _servers.Contains(source.Server));

		public bool SharesSourceOrServerWith(Device other) => Sources.Overlaps(other.Sources) || _servers.Overlaps(other._servers);
	}

	// The names that devices answer to: the name a device is listed with, and every name of the entries it is made of. An empty name is no name.
	private sealed class NameIndex
	{
		private readonly Dictionary<string, Device> _listed = new(StringComparer.OrdinalIgnoreCase);

		private readonly Dictionary<string, Carriers> _carried = new(StringComparer.OrdinalIgnoreCase);

		public bool IsListed(string name) => _listed.ContainsKey(name);

		public void List(Device device)
		{
			if (!string.IsNullOrWhiteSpace(device.Name))
			{
				_ = _listed.TryAdd(device.Name, device);
			}

			AddNames(device, device);
		}

		// After a merge the device may be listed with another name, which frees the one it had.
		public void Relist(Device device, string listedAs)
		{
			if (!string.Equals(listedAs, device.Name, StringComparison.OrdinalIgnoreCase))
			{
				if (_listed.TryGetValue(listedAs, out Device? holder) && holder == device)
				{
					_ = _listed.Remove(listedAs);
				}

				_ = _listed.TryAdd(device.Name, device);
			}
		}

		public void AddNames(Device device, Device from)
		{
			foreach (Item item in from.Entries)
			{
				string name = item.Entry.Name;
				if (string.IsNullOrWhiteSpace(name))
				{
					continue;
				}

				if (!_carried.TryGetValue(name, out Carriers? carriers))
				{
					carriers = new Carriers();
					_carried.Add(name, carriers);
				}

				carriers.Add(device);
			}
		}

		// The first device that the group can be merged into: by each of its names, the device listed with it before the others that carry it.
		public Device? FindMatch(Device group)
		{
			foreach (string name in group.Entries.Select(static item => item.Entry.Name).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (string.IsNullOrWhiteSpace(name))
				{
					continue;
				}

				if (_listed.TryGetValue(name, out Device? listed) && !listed.SharesSourceOrServerWith(group))
				{
					return listed;
				}

				if (_carried.TryGetValue(name, out Carriers? carriers) && carriers.FindFor(group) is { } other)
				{
					return other;
				}
			}

			return null;
		}

		public IEnumerable<Device> Answering(string? name)
		{
			if (string.IsNullOrWhiteSpace(name))
			{
				yield break;
			}

			if (_listed.TryGetValue(name, out Device? listed))
			{
				yield return listed;
			}

			if (_carried.TryGetValue(name, out Carriers? carriers))
			{
				foreach (Device device in carriers.All)
				{
					yield return device;
				}
			}
		}
	}

	// The devices that carry one name, in the order they got it.
	private sealed class Carriers
	{
		private readonly List<Device> _devices = [];

		// For each source: how many devices at the start of the list hold it or its server. A device only ever gains sources, so a group of that source never has to look at those again.
		private readonly Dictionary<SourceListing, int> _ruledOut = [];

		public IReadOnlyList<Device> All => _devices;

		public void Add(Device device)
		{
			if (_devices.Count == 0 || _devices[^1] != device)
			{
				_devices.Add(device);
			}
		}

		// The first device that shares no source and no server with the group.
		public Device? FindFor(Device group)
		{
			int start = 0;
			foreach (SourceListing source in group.Sources)
			{
				int ruledOut = _ruledOut.GetValueOrDefault(source);
				while (ruledOut < _devices.Count && _devices[ruledOut].Holds(source))
				{
					ruledOut++;
				}

				_ruledOut[source] = ruledOut;
				start = Math.Max(start, ruledOut);
			}

			for (int index = start; index < _devices.Count; index++)
			{
				if (!_devices[index].SharesSourceOrServerWith(group))
				{
					return _devices[index];
				}
			}

			return null;
		}
	}
}
