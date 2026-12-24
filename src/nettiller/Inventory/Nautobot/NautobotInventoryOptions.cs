// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// The options of one <see cref="NautobotInventorySource"/>: how it reaches its server, which devices it lists and how a device becomes an entry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class NautobotInventoryOptions
{
	/// <summary>The default value of <see cref="Name"/>.</summary>
	public const string DEFAULT_NAME = "nautobot";

	/// <summary>Gets or sets the name of the source. It is part of every device key.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores; <see cref="DEFAULT_NAME"/> by default.</value>
	public string Name { get; set; } = DEFAULT_NAME;

	/// <summary>Gets or sets the address of the Nautobot server.</summary>
	/// <value>An absolute <c>https</c> address, below which the <c>api/</c> paths are read.</value>
	public Uri? BaseAddress { get; set; }

	/// <summary>Gets or sets whether an <c>http</c> address is accepted.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AllowInsecureHttp { get; set; }

	/// <summary>Gets or sets the API token. Set this or <see cref="TokenProvider"/>, not both.</summary>
	/// <value>A token.</value>
	public string? Token { get; set; }

	/// <summary>Gets or sets what gives the API token for each request, for a host that keeps it in a vault.</summary>
	/// <value>A function, or <see langword="null"/> when <see cref="Token"/> is set.</value>
	public Func<CancellationToken, ValueTask<string>>? TokenProvider { get; set; }

	/// <summary>Gets the filters of the listing.</summary>
	/// <value>Active devices by default.</value>
	public NautobotDeviceFilters Filters { get; } = new();

	/// <summary>Gets or sets how many items one request asks for.</summary>
	/// <value>500 by default.</value>
	public int PageSize { get; set; } = 500;

	/// <summary>Gets or sets the most items one collection of a listing may hold.</summary>
	/// <value>10000 by default.</value>
	public int MaxEntries { get; set; } = 10_000;

	/// <summary>Gets or sets the largest size of one response, in bytes.</summary>
	/// <value>16 MiB by default.</value>
	public int MaxResponseBytes { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets the time one request may take.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the time one listing may take.</summary>
	/// <value>5 minutes by default.</value>
	public TimeSpan ListTimeout { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets the device types of platforms.</summary>
	/// <value>From a platform name, compared ignoring case, to a NetTiller device type; empty by default. A platform that is not listed here gives the Netmiko driver of the server, or else its network driver.</value>
	public IDictionary<string, string> PlatformMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the field of a device whose value <see cref="CredentialDomainMap"/> is looked up by.</summary>
	/// <value>
	/// <c>role</c>, <c>location</c>, <c>tag</c> or <c>custom.&lt;name of a custom field&gt;</c>, or <see langword="null"/>, the default, for no credential domains. It is set together with
	/// <see cref="CredentialDomainMap"/>.
	/// </value>
	public string? CredentialDomainField { get; set; }

	/// <summary>Gets the credential domains a device may be given.</summary>
	/// <value>
	/// From a value of <see cref="CredentialDomainField"/>, compared ignoring case, to a credential domain; empty by default. A role, a location and a tag are matched by their name,
	/// a selection by its value. Only a value listed here sets a credential domain. A device whose values name two domains, or whose field holds no plain value, is skipped.
	/// </value>
	public IDictionary<string, string> CredentialDomainMap { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets which field gives the host of an entry.</summary>
	/// <value><see cref="NautobotHostSource.PrimaryIPv4"/> by default.</value>
	public NautobotHostSource HostSource { get; set; }

	/// <summary>Gets the custom fields that become attributes.</summary>
	/// <value>Custom field keys; empty by default, so no custom field is read into an entry.</value>
	public IList<string> IncludedCustomFields { get; } = [];

	/// <summary>Gets or sets the custom field that holds the port of a device.</summary>
	/// <value>A custom field key, or <see langword="null"/> for no port.</value>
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

	// What answers the requests instead of the network, for the tests of a source that the container makes.
	internal HttpMessageHandler? Handler { get; set; }
}
