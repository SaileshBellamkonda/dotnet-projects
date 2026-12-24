// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The options of one <see cref="NetBoxInventorySource"/>.
/// </summary>
public sealed class NetBoxInventoryOptions : NetBoxConnectionOptions
{
	/// <summary>Gets the filters of the listing.</summary>
	/// <value>Active devices by default.</value>
	public NetBoxDeviceFilters Filters { get; } = new();

	/// <summary>Gets the device types of platforms.</summary>
	/// <value>From a platform name, compared ignoring case, to a NetTiller device type; empty by default.</value>
	public IDictionary<string, string> PlatformMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the field of a device whose value <see cref="CredentialDomainMap"/> is looked up by.</summary>
	/// <value>
	/// <c>role</c>, <c>site</c>, <c>tag</c> or <c>custom.&lt;name of a custom field&gt;</c>, or <see langword="null"/>, the default, for no credential domains. It is set together with
	/// <see cref="CredentialDomainMap"/>.
	/// </value>
	public string? CredentialDomainField { get; set; }

	/// <summary>Gets the credential domains a device may be given.</summary>
	/// <value>
	/// From a value of <see cref="CredentialDomainField"/>, compared ignoring case, to a credential domain; empty by default. A role, a site and a tag are matched by their name,
	/// a selection by its value. Only a value listed here sets a credential domain. A device whose values name two domains, or whose field holds no plain value, is skipped.
	/// </value>
	public IDictionary<string, string> CredentialDomainMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets which field gives the host of an entry.</summary>
	/// <value><see cref="NetBoxHostSource.PrimaryIPv4"/> by default.</value>
	public NetBoxHostSource HostSource { get; set; }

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
}
