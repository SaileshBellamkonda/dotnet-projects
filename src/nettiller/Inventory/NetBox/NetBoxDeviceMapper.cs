// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Turns the items of the device collection into entries. Each item is read on its own: a device that cannot become an entry is skipped with its reason and never fails the listing.
/// </summary>
/// <remarks>Nothing of a device is read as a credential. A credential domain is only one that the options list.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class NetBoxDeviceMapper
{
	private const string DEFAULT_STATUS = "active";

	private readonly string _source;

	private readonly HashSet<string> _statuses;

	private readonly NetBoxHostSource _hostSource;

	// Null when any host is allowed.
	private readonly NetBoxHostAllowList? _allowedHosts;

	private readonly Dictionary<string, string> _platforms;

	private readonly string? _domainField;

	private readonly Dictionary<string, string> _domains;

	private readonly string[] _customFields;

	private readonly string? _portField;

	// The options have passed their validator. What is needed is copied, so that a later change to them has no effect.
	internal NetBoxDeviceMapper(NetBoxInventoryOptions options)
	{
		_source = options.Name;
		_statuses = new HashSet<string>(options.Filters.Statuses, StringComparer.OrdinalIgnoreCase);
		if (_statuses.Count == 0)
		{
			_ = _statuses.Add(DEFAULT_STATUS);
		}

		_hostSource = options.HostSource;
		_allowedHosts = options.AllowAnyHost ? null : new NetBoxHostAllowList(options.AllowedHosts);
		_platforms = new Dictionary<string, string>(options.PlatformMap, StringComparer.OrdinalIgnoreCase);
		_domainField = options.CredentialDomainField;
		_domains = new Dictionary<string, string>(options.CredentialDomainMap, StringComparer.OrdinalIgnoreCase);
		_customFields = [.. options.IncludedCustomFields];
		_portField = options.PortCustomField;
	}

	internal (List<DeviceInventoryEntry> Entries, List<SkippedDevice> Skipped) Map(IReadOnlyList<JsonElement> items, IReadOnlyList<JsonElement> deviceTypes)
	{
		List<SkippedDevice> skipped = [];
		List<NetBoxDevice> wanted = Wanted(items, skipped);

		// Counted over every device that the status filter lets through, whatever else is wrong with it.
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> repeated = new(StringComparer.OrdinalIgnoreCase);
		foreach (NetBoxDevice device in wanted)
		{
			if (!seen.Add(device.Name!))
			{
				_ = repeated.Add(device.Name!);
			}
		}

		Dictionary<long, string> partNumbers = PartNumbers(deviceTypes);
		List<DeviceInventoryEntry> entries = [];
		foreach (NetBoxDevice device in wanted)
		{
			List<KeyValuePair<string, string>> hardware = Hardware(device, partNumbers);
			SkippedDeviceReason? reason = SkippedDeviceReason.DuplicateName;
			if (!repeated.Contains(device.Name!))
			{
				reason = TryMap(device, hardware, out DeviceInventoryEntry? entry);
				if (entry is not null)
				{
					entries.Add(entry);
				}
			}

			if (reason is { } why)
			{
				skipped.Add(Skip(why, device.Id, device.Name, hardware));
			}
		}

		return (entries, skipped);
	}

	private static NetBoxDevice? Read(JsonElement item)
	{
		try
		{
			return item.Deserialize(NetBoxJsonContext.Default.NetBoxDevice);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			return null;
		}
	}

	// The name of an item that could not be read as a device, when it has one that is a text.
	private static string? NameOf(JsonElement item)
	{
		try
		{
			return item.ValueKind == JsonValueKind.Object && item.TryGetProperty("name", out JsonElement name) && name.ValueKind == JsonValueKind.String ? name.GetString() : null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	private static Dictionary<long, string> PartNumbers(IReadOnlyList<JsonElement> deviceTypes)
	{
		Dictionary<long, string> partNumbers = [];
		foreach (JsonElement item in deviceTypes)
		{
			try
			{
				if (item.Deserialize(NetBoxJsonContext.Default.NetBoxDeviceType) is { PartNumber.Length: > 0 } type)
				{
					partNumbers[type.Id] = type.PartNumber;
				}
			}
			catch (Exception exception) when (exception is JsonException or InvalidOperationException)
			{
				// A device type that cannot be read leaves its devices without a part number.
			}
		}

		return partNumbers;
	}

	// What says which hardware a device is, and where it stands. An empty value is left out; the texts are not checked yet.
	private static List<KeyValuePair<string, string>> Hardware(NetBoxDevice device, Dictionary<long, string> partNumbers)
	{
		List<KeyValuePair<string, string>> attributes = [];

		void Add(string name, string? value)
		{
			if (!string.IsNullOrEmpty(value))
			{
				attributes.Add(new(name, value));
			}
		}

		Add(DeviceInventoryAttributes.MANUFACTURER, device.DeviceType?.Manufacturer?.Name);
		Add(DeviceInventoryAttributes.MODEL, device.DeviceType?.Model);
		Add(DeviceInventoryAttributes.PART_NUMBER, device.DeviceType is { } type ? partNumbers.GetValueOrDefault(type.Id) : null);
		Add(DeviceInventoryAttributes.SERIAL_NUMBER, device.Serial);
		Add(DeviceInventoryAttributes.PLATFORM, device.Platform?.Name);
		Add(DeviceInventoryAttributes.ROLE, device.Role?.Name);
		Add(DeviceInventoryAttributes.SITE, device.Site?.Name);
		Add(DeviceInventoryAttributes.TAGS, string.Join(',', (device.Tags ?? []).Select(static tag => tag?.Name).Where(static name => !string.IsNullOrEmpty(name))));
		Add(DeviceInventoryAttributes.STATUS, device.Status?.Value);

		return attributes;
	}

	private string KeyOf(long id) => string.Create(CultureInfo.InvariantCulture, $"netbox:{_source}:{id}");

	// Only text that the field rules take reaches the report.
	private SkippedDevice Skip(SkippedDeviceReason reason, long? id, string? name, IEnumerable<KeyValuePair<string, string>> hardware) => new()
	{
		Source = _source,
		DeviceKey = id is { } known ? KeyOf(known) : null,
		Name = !string.IsNullOrWhiteSpace(name) && InventoryFieldRules.IsValidText(name) ? name : null,
		Reason = reason,
		Attributes = InventoryFieldRules.LimitAttributes(hardware.Where(static attribute => InventoryFieldRules.IsValidText(attribute.Value))),
	};

	// The devices that have a name and a status of the filter, each id once.
	private List<NetBoxDevice> Wanted(IReadOnlyList<JsonElement> items, List<SkippedDevice> skipped)
	{
		List<NetBoxDevice> wanted = [];
		HashSet<long> ids = [];
		foreach (JsonElement item in items)
		{
			NetBoxDevice? device = Read(item);
			long? id = device is { Id: > 0 } ? device.Id : NetBoxCollectionReader.IdOf(item);
			if (id is { } known && !ids.Add(known))
			{
				continue;
			}

			if (device is not { Id: > 0 })
			{
				skipped.Add(Skip(SkippedDeviceReason.Unreadable, id, NameOf(item), []));
			}
			else if (device.Status?.Value is not { } status || !_statuses.Contains(status))
			{
				skipped.Add(Skip(SkippedDeviceReason.StatusExcluded, device.Id, device.Name, Hardware(device, [])));
			}
			else if (string.IsNullOrWhiteSpace(device.Name))
			{
				skipped.Add(Skip(SkippedDeviceReason.MissingName, device.Id, name: null, Hardware(device, [])));
			}
			else
			{
				wanted.Add(device);
			}
		}

		return wanted;
	}

	// The host in the one form that is both checked and connected to, or null when the device has none that can be used.
	private string? HostOf(NetBoxDevice device)
	{
		if (_hostSource == NetBoxHostSource.Name)
		{
			return Uri.CheckHostName(device.Name) switch
			{
				UriHostNameType.Unknown => null,
				UriHostNameType.IPv4 or UriHostNameType.IPv6 => AddressOf(device.Name),
				_ => device.Name,
			};
		}

		string? address = (_hostSource == NetBoxHostSource.PrimaryIPv6 ? device.PrimaryIPv6 : device.PrimaryIPv4)?.Address;
		return AddressOf(address?.Split('/')[0]);
	}

	// A zone names an interface of this host, which an address from a server cannot know.
	private static string? AddressOf(string? text) =>
		text is not null && !text.Contains('%', StringComparison.Ordinal) && IPAddress.TryParse(text, out IPAddress? address) ? address.ToString() : null;

	// The entry of a device, or why it has none.
	private SkippedDeviceReason? TryMap(NetBoxDevice device, List<KeyValuePair<string, string>> hardware, out DeviceInventoryEntry? entry)
	{
		entry = null;
		if (!InventoryFieldRules.IsValidText(device.Name))
		{
			return SkippedDeviceReason.InvalidField;
		}

		if (HostOf(device) is not { } host)
		{
			return SkippedDeviceReason.MissingAddress;
		}

		List<KeyValuePair<string, string>> attributes = [.. hardware];
		AddCustomFields(device, attributes);
		if (!TryReadPort(device, out int? port) || !TryReadDomain(device, out string? domain)
			|| !InventoryFieldRules.IsValidText(host) || attributes.Exists(static attribute => !InventoryFieldRules.IsValidText(attribute.Key) || !InventoryFieldRules.IsValidText(attribute.Value)))
		{
			return SkippedDeviceReason.InvalidField;
		}

		if (_allowedHosts is not null && !_allowedHosts.Allows(host))
		{
			return SkippedDeviceReason.HostNotAllowed;
		}

		DeviceInventoryEntry candidate = new()
		{
			Name = device.Name,
			Host = host,
			Port = port,
			DeviceType = device.Platform?.Name is { } platform ? _platforms.GetValueOrDefault(platform) : null,
			CredentialDomain = domain,
			DeviceKey = KeyOf(device.Id),
			Attributes = InventoryFieldRules.LimitAttributes(attributes),
		};

		try
		{
			_ = candidate.ToTarget();
		}
		catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
		{
			return SkippedDeviceReason.InvalidField;
		}

		entry = candidate;
		return null;
	}

	// A field that holds no plain value gives no attribute and keeps the device.
	private void AddCustomFields(NetBoxDevice device, List<KeyValuePair<string, string>> attributes)
	{
		foreach (string field in _customFields)
		{
			if (device.CustomFields is { } fields && fields.TryGetValue(field, out JsonElement value) && NetBoxCustomValue.Read(value) is { Count: > 0 } values)
			{
				attributes.Add(new(DeviceInventoryAttributes.CUSTOM_PREFIX + field, string.Join(',', values)));
			}
		}
	}

	private bool TryReadPort(NetBoxDevice device, out int? port)
	{
		port = null;
		if (_portField is null || device.CustomFields is not { } fields || !fields.TryGetValue(_portField, out JsonElement value))
		{
			return true;
		}

		if (NetBoxCustomValue.Read(value) is not { Count: <= 1 } values)
		{
			return false;
		}

		if (values.Count == 0)
		{
			return true;
		}

		// The range is checked with the whole entry.
		if (!int.TryParse(values[0], NumberStyles.None, CultureInfo.InvariantCulture, out int number))
		{
			return false;
		}

		port = number;
		return true;
	}

	// False when the field cannot be read or names two domains, so that no credentials are picked by guess.
	private bool TryReadDomain(NetBoxDevice device, out string? domain)
	{
		domain = null;
		if (_domainField is null)
		{
			return true;
		}

		if (NetBoxCredentialDomainField.ValuesOf(device, _domainField) is not { } values)
		{
			return false;
		}

		foreach (string value in values)
		{
			if (!_domains.TryGetValue(value, out string? named))
			{
				continue;
			}

			if (domain is not null && !string.Equals(domain, named, StringComparison.Ordinal))
			{
				return false;
			}

			domain = named;
		}

		return true;
	}
}
