// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Options of the sample itself (not of NetTiller): the device inventory, the command policy and the backup loop.
/// </summary>
/// <remarks>
/// NetTiller connects to whatever <see cref="DeviceTarget"/> it is given, so a service that takes a host from a URL is a
/// server-side request forgery gadget. The sample therefore only ever connects to hosts listed in <see cref="Inventory"/>.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by options binding.")]
internal sealed class SampleOptions
{
	/// <summary>The configuration section these options bind to.</summary>
	public const string SECTION_NAME = "Sample";

	/// <summary>Gets the devices the API may talk to; a host that is not listed here is answered with 404.</summary>
	public Collection<InventoryDevice> Inventory { get; } = [];

	/// <summary>Gets the prefixes a command sent through <c>POST /devices/{host}/show</c> must start with.</summary>
	public Collection<string> AllowedCommandPrefixes { get; } = [];

	/// <summary>Gets the nightly backup loop settings.</summary>
	public BackupOptions Backup { get; } = new();

	/// <summary>Gets the RESTCONF settings; the protocol is not registered at all unless <see cref="RestConfSampleOptions.Enabled"/> is set.</summary>
	public RestConfSampleOptions RestConf { get; } = new();

	/// <summary>Gets the NETCONF settings; the protocol is not registered at all unless <see cref="NetConfSampleOptions.Enabled"/> is set.</summary>
	public NetConfSampleOptions NetConf { get; } = new();
}

/// <summary>
/// One entry of the device inventory.
/// </summary>
internal sealed class InventoryDevice
{
	/// <summary>Gets or sets the unique name used in URLs, logs and backup folder names (letters, digits, dot, dash, underscore).</summary>
	public string Name { get; set; } = string.Empty;

	/// <summary>Gets or sets the address NetTiller connects to.</summary>
	public string Host { get; set; } = string.Empty;

	/// <summary>Gets or sets the SSH port, or <see langword="null"/> for the credential domain's default.</summary>
	public int? Port { get; set; }

	/// <summary>Gets or sets the NetTiller device type (for example <c>cisco_ios</c> or <c>linux</c>), or <see langword="null"/> for the credential domain's default.</summary>
	public string? DeviceType { get; set; }

	/// <summary>Gets or sets the credential domain: <c>default</c> (the unkeyed client) or <c>lab</c> (the client keyed <c>lab</c>).</summary>
	public string Domain { get; set; } = DeviceInventory.DEFAULT_DOMAIN;

	/// <summary>
	/// Gets or sets a command that shows this device's configuration, for platforms whose driver has none (Linux, generic).
	/// Configured by the operator, never taken from a request.
	/// </summary>
	public string? ConfigCommand { get; set; }

	/// <summary>Gets or sets whether the nightly backup loop includes this device.</summary>
	public bool Backup { get; set; }

	/// <summary>The attribute that holds the HTTPS port of the RESTCONF service of a device.</summary>
	public const string RESTCONF_PORT_ATTRIBUTE = "endpoint.restconf.port";

	/// <summary>The attribute that holds the port of the NETCONF over TLS service of a device.</summary>
	public const string NETCONF_PORT_ATTRIBUTE = "endpoint.netconf.port";

	/// <summary>Gets the free attributes of the device, such as <see cref="RESTCONF_PORT_ATTRIBUTE"/> and <see cref="NETCONF_PORT_ATTRIBUTE"/>.</summary>
	public IDictionary<string, string> Attributes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Settings of the nightly configuration backup loop.
/// </summary>
internal sealed class BackupOptions
{
	/// <summary>Gets or sets whether the loop runs at all. Off by default so a fresh checkout never connects anywhere.</summary>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the delay before the first pass after start-up.</summary>
	public TimeSpan InitialDelay { get; set; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets or sets the time between passes.</summary>
	public TimeSpan Interval { get; set; } = TimeSpan.FromHours(24);

	/// <summary>Gets or sets the folder that receives the redacted, normalized configurations.</summary>
	public string Directory { get; set; } = "backups";
}

/// <summary>
/// Settings of the RESTCONF endpoints. The trust, pins and authentication of the protocol itself are in <c>NetTiller:RestConf</c>.
/// </summary>
internal sealed class RestConfSampleOptions
{
	/// <summary>Gets or sets whether RESTCONF is registered and its endpoints are mapped. Off by default, so a fresh checkout registers nothing of it.</summary>
	public bool Enabled { get; set; }

	/// <summary>
	/// Gets the beginnings of the write intents that the sample allows, each starting with <c>restconf </c> followed by the verb and the target,
	/// for example <c>restconf put /data/example-module:settings/</c>. A write that matches none of them is refused, and so is every delete.
	/// </summary>
	public Collection<string> AllowedWritePrefixes { get; } = [];
}

/// <summary>
/// Settings of the NETCONF endpoints. The trust and pins of the protocol itself are in <c>NetTiller:NetConf</c>.
/// </summary>
internal sealed class NetConfSampleOptions
{
	/// <summary>Gets or sets whether NETCONF is registered and its endpoints are mapped. Off by default, so a fresh checkout registers nothing of it.</summary>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the file that holds the client certificate in PEM form, which is how the devices know this host.</summary>
	public string ClientCertificatePath { get; set; } = string.Empty;

	/// <summary>Gets or sets the file that holds the private key of the client certificate in PEM form, without a passphrase.</summary>
	public string ClientCertificateKeyPath { get; set; } = string.Empty;

	/// <summary>Gets the local names of the top elements that a change may edit, such as <c>interfaces</c>.</summary>
	public Collection<string> AllowedElements { get; } = [];

	/// <summary>Gets the inventory hosts for which a change is approved; with none, every write is refused.</summary>
	public Collection<string> ChangeApprovedHosts { get; } = [];
}
