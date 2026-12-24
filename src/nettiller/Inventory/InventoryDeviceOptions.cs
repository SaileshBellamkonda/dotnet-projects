// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// How the devices of an inventory server become entries, on top of how the server is reached. The options of a server inventory source derive from it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public abstract class InventoryDeviceOptions : InventoryServerOptions
{
	private const string ROLE_FIELD = "role";

	private const string TAG_FIELD = "tag";

	private const string CUSTOM_FIELD_PREFIX = "custom.";

	/// <summary>Initializes a new instance of the <see cref="InventoryDeviceOptions"/> class.</summary>
	/// <param name="defaultName">The name of a source that is given no other one.</param>
	/// <param name="siteField">What the server calls the place of a device, such as <c>site</c>, as <see cref="CredentialDomainField"/> spells it.</param>
	/// <exception cref="ArgumentException"><paramref name="siteField"/> is blank.</exception>
	protected InventoryDeviceOptions(string defaultName, string siteField)
		: base(defaultName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(siteField);
		SiteField = siteField;
	}

	/// <summary>Gets the device types of platforms.</summary>
	/// <value>From a platform name, compared ignoring case, to a NetTiller device type; empty by default.</value>
	public IDictionary<string, string> PlatformMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the field of a device whose value <see cref="CredentialDomainMap"/> is looked up by.</summary>
	/// <value>
	/// <c>role</c>, <c>tag</c>, <c>custom.&lt;name of a custom field&gt;</c> or the word of the server for the place of a device (<c>site</c> on NetBox, <c>location</c> on Nautobot), or
	/// <see langword="null"/>, the default, for no credential domains. It is set together with <see cref="CredentialDomainMap"/>.
	/// </value>
	public string? CredentialDomainField { get; set; }

	/// <summary>Gets the credential domains a device may be given.</summary>
	/// <value>
	/// From a value of <see cref="CredentialDomainField"/>, compared ignoring case, to a credential domain; empty by default. A role, a place and a tag are matched by their name, a selection by
	/// its value. Only a value listed here sets a credential domain. A device whose values name two domains, or whose field holds no plain value, is skipped.
	/// </value>
	public IDictionary<string, string> CredentialDomainMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets which field gives the host of an entry.</summary>
	/// <value><see cref="InventoryHostSource.PrimaryIPv4"/> by default.</value>
	public InventoryHostSource HostSource { get; set; }

	/// <summary>Gets the custom fields that become attributes.</summary>
	/// <value>Custom field names; empty by default, so no custom field is read into an entry.</value>
	public IList<string> IncludedCustomFields { get; } = [];

	/// <summary>Gets or sets the custom field that holds the port of a device.</summary>
	/// <value>A custom field name, or <see langword="null"/> for no port.</value>
	public string? PortCustomField { get; set; }

	/// <summary>Gets the hosts a device may have.</summary>
	/// <value>
	/// Host name suffixes, addresses and CIDR ranges; empty by default. Fill this or set <see cref="AllowAnyHost"/>, not both. A suffix allows the name itself and what is below it;
	/// with a leading dot only what is below it.
	/// </value>
	public IList<string> AllowedHosts { get; } = [];

	/// <summary>Gets or sets whether a device may have any host. Whoever edits the server then chooses where device credentials are sent.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowAnyHost { get; set; }

	// The word of the server for the place of a device.
	internal string SiteField { get; }

	/// <summary>Adds a message for each setting of the mapping that is wrong. The settings of the server are checked by <see cref="InventoryServerOptions.CheckServerSettings"/>.</summary>
	/// <param name="failures">What the messages are added to. Each one is fixed text that names a setting and quotes no value, because it reaches logs.</param>
	/// <exception cref="ArgumentNullException"><paramref name="failures"/> is <see langword="null"/>.</exception>
	public void CheckDeviceSettings(ICollection<string> failures)
	{
		ArgumentNullException.ThrowIfNull(failures);

		if (HasBlank(PlatformMap.Keys) || HasBlank(PlatformMap.Values))
		{
			failures.Add("PlatformMap must hold no blank platform and no blank device type.");
		}

		if (HasBlank(CredentialDomainMap.Keys) || HasBlank(CredentialDomainMap.Values))
		{
			failures.Add("CredentialDomainMap must hold no blank key and no blank credential domain.");
		}

		if (CredentialDomainField is { } domainField && !IsDomainField(domainField))
		{
			failures.Add($"CredentialDomainField must be {ROLE_FIELD}, {SiteField}, {TAG_FIELD} or {CUSTOM_FIELD_PREFIX}<name of a custom field>.");
		}

		// Either one alone would give no device a credential domain without a word.
		if ((CredentialDomainField is null) != (CredentialDomainMap.Count == 0))
		{
			failures.Add("Set CredentialDomainField and CredentialDomainMap together, or neither.");
		}

		if (!Enum.IsDefined(HostSource))
		{
			failures.Add("HostSource is not a defined value.");
		}

		if (HasBlank(IncludedCustomFields))
		{
			failures.Add("IncludedCustomFields must hold no blank name.");
		}

		if (PortCustomField is { } portField && string.IsNullOrWhiteSpace(portField))
		{
			failures.Add("PortCustomField must be null or the name of a custom field.");
		}

		InventoryHostAllowList.Check(AllowedHosts, AllowAnyHost, failures);
	}

	// The values of the credential domain field of a device, or null when it holds something that is no plain value.
	internal IReadOnlyList<string>? CredentialValuesOf(InventoryDevice device, string field)
	{
		if (field == ROLE_FIELD)
		{
			return OneOrNone(device.Role);
		}

		if (field == SiteField)
		{
			return OneOrNone(device.Site);
		}

		if (field == TAG_FIELD)
		{
			return [.. device.Tags.OfType<string>()];
		}

		return device.CustomFields.TryGetValue(field[CUSTOM_FIELD_PREFIX.Length..], out JsonElement value) ? InventoryCustomValue.Read(value) : [];
	}

	private static IReadOnlyList<string> OneOrNone(string? value) => string.IsNullOrEmpty(value) ? [] : [value];

	private static bool HasBlank(IEnumerable<string> values) => values.Any(string.IsNullOrWhiteSpace);

	private bool IsDomainField(string field) =>
		field == ROLE_FIELD || field == SiteField || field == TAG_FIELD
		|| (field.StartsWith(CUSTOM_FIELD_PREFIX, StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(field[CUSTOM_FIELD_PREFIX.Length..]));
}
