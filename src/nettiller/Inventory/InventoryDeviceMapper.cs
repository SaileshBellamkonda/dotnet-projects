// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Turns the devices of an inventory server into entries. A device that cannot become an entry is skipped with its reason and never fails the listing.
/// </summary>
/// <remarks>
/// <para>
/// A device id that comes twice is one device. Every device of a name that stands twice among those of the status filter, ignoring case, is skipped, because nobody can say which one a caller
/// means. Nothing of a device is read as a credential, and a credential domain is only one that the options list. The key of an entry is <c>&lt;server kind&gt;:&lt;source name&gt;:&lt;id&gt;</c>.
/// </para>
/// </remarks>
public sealed class InventoryDeviceMapper
{
	private const string DEFAULT_STATUS = "active";

	private readonly InventoryDeviceOptions _options;

	private readonly string _source;

	private readonly string _keyPrefix;

	private readonly HashSet<string> _statuses;

	private readonly InventoryHostSource _hostSource;

	// Null when any host is allowed.
	private readonly InventoryHostAllowList? _allowedHosts;

	private readonly Dictionary<string, string> _platforms;

	private readonly string? _domainField;

	private readonly Dictionary<string, string> _domains;

	private readonly string[] _customFields;

	private readonly string? _portField;

	/// <summary>Initializes a new instance of the <see cref="InventoryDeviceMapper"/> class.</summary>
	/// <param name="options">The options of the source. What is needed of them is copied, so that a later change to them has no effect.</param>
	/// <param name="serverKind">The kind of the server, such as <c>netbox</c>, which starts every device key.</param>
	/// <param name="statuses">The statuses to list, compared ignoring case; none lists the status <c>active</c>.</param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="serverKind"/> is blank, or a setting of the mapping is wrong. The message quotes no value.</exception>
	public InventoryDeviceMapper(InventoryDeviceOptions options, string serverKind, IEnumerable<string> statuses)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentException.ThrowIfNullOrWhiteSpace(serverKind);
		ArgumentNullException.ThrowIfNull(statuses);

		List<string> failures = [];
		options.CheckDeviceSettings(failures);
		if (failures.Count > 0)
		{
			throw new ArgumentException(string.Join(' ', failures), nameof(options));
		}

		_options = options;
		_source = options.Name;
		_keyPrefix = serverKind + ":" + options.Name + ":";
		_statuses = new HashSet<string>(statuses, StringComparer.OrdinalIgnoreCase);
		if (_statuses.Count == 0)
		{
			_ = _statuses.Add(DEFAULT_STATUS);
		}

		_hostSource = options.HostSource;
		_allowedHosts = options.AllowAnyHost ? null : new InventoryHostAllowList(options.AllowedHosts);
		_platforms = new Dictionary<string, string>(options.PlatformMap, StringComparer.OrdinalIgnoreCase);
		_domainField = options.CredentialDomainField;
		_domains = new Dictionary<string, string>(options.CredentialDomainMap, StringComparer.OrdinalIgnoreCase);
		_customFields = [.. options.IncludedCustomFields];
		_portField = options.PortCustomField;
	}

	/// <summary>Makes the listing of the devices of a server.</summary>
	/// <param name="devices">The devices.</param>
	/// <returns>The entries and the skipped devices.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="devices"/> is <see langword="null"/>.</exception>
	public InventoryListing Map(IEnumerable<InventoryDevice> devices)
	{
		ArgumentNullException.ThrowIfNull(devices);

		List<SkippedDevice> skipped = [];
		List<InventoryDevice> wanted = Wanted(devices, skipped);

		// Counted over every device that the status filter lets through, whatever else is wrong with it.
		HashSet<string> seen = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> repeated = new(StringComparer.OrdinalIgnoreCase);
		foreach (InventoryDevice device in wanted)
		{
			if (!seen.Add(device.Name!))
			{
				_ = repeated.Add(device.Name!);
			}
		}

		List<DeviceInventoryEntry> entries = [];
		foreach (InventoryDevice device in wanted)
		{
			List<KeyValuePair<string, string>> hardware = Hardware(device);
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

		return new InventoryListing { Entries = entries, SkippedDevices = skipped };
	}

	// What says which hardware a device is, and where it stands. An empty value is left out; the texts are not checked yet.
	private static List<KeyValuePair<string, string>> Hardware(InventoryDevice device)
	{
		List<KeyValuePair<string, string>> attributes = [];

		void Add(string name, string? value)
		{
			if (!string.IsNullOrEmpty(value))
			{
				attributes.Add(new(name, value));
			}
		}

		Add(DeviceInventoryAttributes.MANUFACTURER, device.Manufacturer);
		Add(DeviceInventoryAttributes.MODEL, device.Model);
		Add(DeviceInventoryAttributes.PART_NUMBER, device.PartNumber);
		Add(DeviceInventoryAttributes.SERIAL_NUMBER, device.SerialNumber);
		Add(DeviceInventoryAttributes.PLATFORM, device.Platform);
		Add(DeviceInventoryAttributes.ROLE, device.Role);
		Add(DeviceInventoryAttributes.SITE, device.Site);
		Add(DeviceInventoryAttributes.TAGS, string.Join(',', device.Tags.Where(static tag => !string.IsNullOrEmpty(tag))));
		Add(DeviceInventoryAttributes.STATUS, device.Status);

		return attributes;
	}

	// Only text that the field rules take reaches the report.
	private SkippedDevice Skip(SkippedDeviceReason reason, string? id, string? name, IEnumerable<KeyValuePair<string, string>> hardware) => new()
	{
		Source = _source,
		DeviceKey = id is null ? null : _keyPrefix + id,
		Name = !string.IsNullOrWhiteSpace(name) && InventoryFieldRules.IsValidText(name) ? name : null,
		Reason = reason,
		Attributes = InventoryFieldRules.LimitAttributes(hardware.Where(static attribute => InventoryFieldRules.IsValidText(attribute.Value))),
	};

	// The devices that have an id, a name and a status of the filter, each id once.
	private List<InventoryDevice> Wanted(IEnumerable<InventoryDevice> devices, List<SkippedDevice> skipped)
	{
		List<InventoryDevice> wanted = [];
		HashSet<string> ids = new(StringComparer.Ordinal);
		foreach (InventoryDevice device in devices)
		{
			// The id goes into the key as it stands, so a blank one, which devices would share, and one that the field rules refuse count as none.
			string? id = !string.IsNullOrWhiteSpace(device.Id) && InventoryFieldRules.IsValidText(device.Id) ? device.Id : null;
			if (id is not null && !ids.Add(id))
			{
				continue;
			}

			if (device.IsUnreadable || id is null)
			{
				skipped.Add(Skip(SkippedDeviceReason.Unreadable, id, device.Name, Hardware(device)));
			}
			else if (device.Status is not { } status || !_statuses.Contains(status))
			{
				skipped.Add(Skip(SkippedDeviceReason.StatusExcluded, device.Id, device.Name, Hardware(device)));
			}
			else if (string.IsNullOrWhiteSpace(device.Name))
			{
				skipped.Add(Skip(SkippedDeviceReason.MissingName, device.Id, name: null, Hardware(device)));
			}
			else
			{
				wanted.Add(device);
			}
		}

		return wanted;
	}

	// The host in the one form that is both checked and connected to, or null when the device has none that can be used.
	private string? HostOf(InventoryDevice device)
	{
		if (_hostSource == InventoryHostSource.Name)
		{
			return Uri.CheckHostName(device.Name) switch
			{
				UriHostNameType.Unknown => null,
				UriHostNameType.IPv4 or UriHostNameType.IPv6 => InventoryHostAllowList.CanonicalAddress(device.Name),
				_ => device.Name,
			};
		}

		string? address = _hostSource == InventoryHostSource.PrimaryIPv6 ? device.PrimaryIPv6 : device.PrimaryIPv4;
		return InventoryHostAllowList.CanonicalAddress(address?.Split('/')[0]);
	}

	// The entry of a device, or why it has none.
	private SkippedDeviceReason? TryMap(InventoryDevice device, List<KeyValuePair<string, string>> hardware, out DeviceInventoryEntry? entry)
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
		if (!TryReadPort(device, out int? port) || !TryReadDomain(device, out string? domain) || !TryReadDeviceType(device, out string? deviceType)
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
			DeviceType = deviceType,
			CredentialDomain = domain,
			DeviceKey = _keyPrefix + device.Id,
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
	private void AddCustomFields(InventoryDevice device, List<KeyValuePair<string, string>> attributes)
	{
		foreach (string field in _customFields)
		{
			if (device.CustomFields.TryGetValue(field, out JsonElement value) && InventoryCustomValue.Read(value) is { Count: > 0 } values)
			{
				attributes.Add(new(DeviceInventoryAttributes.CUSTOM_PREFIX + field, string.Join(',', values)));
			}
		}
	}

	// The map of the options comes first. What the server says is its text, so it is checked like any other.
	private bool TryReadDeviceType(InventoryDevice device, out string? deviceType)
	{
		if (device.Platform is { } platform && _platforms.TryGetValue(platform, out deviceType))
		{
			return true;
		}

		deviceType = string.IsNullOrWhiteSpace(device.DefaultDeviceType) ? null : device.DefaultDeviceType;
		return deviceType is null || InventoryFieldRules.IsValidText(deviceType);
	}

	private bool TryReadPort(InventoryDevice device, out int? port)
	{
		port = null;
		return _portField is null || !device.CustomFields.TryGetValue(_portField, out JsonElement value) || InventoryCustomValue.TryReadPort(value, out port);
	}

	// False when the field cannot be read or names two domains, so that no credentials are picked by guess.
	private bool TryReadDomain(InventoryDevice device, out string? domain)
	{
		domain = null;
		if (_domainField is null)
		{
			return true;
		}

		if (_options.CredentialValuesOf(device, _domainField) is not { } values)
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
