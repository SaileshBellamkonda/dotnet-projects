// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Resolves the host in a URL to a configured device and to the NetTiller client of that device's credential domain.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed class DeviceInventory(IOptionsMonitor<SampleOptions> options, IServiceProvider services)
{
	/// <summary>The credential domain served by the unkeyed <see cref="INetTillerClient"/>.</summary>
	public const string DEFAULT_DOMAIN = "default";

	/// <summary>The credential domain served by the client registered with the service key <c>lab</c>.</summary>
	public const string LAB_DOMAIN = "lab";

	/// <summary>Determines whether <paramref name="domain"/> names a credential domain the sample registers.</summary>
	/// <param name="domain">The domain name.</param>
	/// <returns><see langword="true"/> for <c>default</c> and <c>lab</c>.</returns>
	public static bool IsKnownDomain(string? domain) =>
		string.Equals(domain, DEFAULT_DOMAIN, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(domain, LAB_DOMAIN, StringComparison.OrdinalIgnoreCase);

	/// <summary>Gets every configured device.</summary>
	public IReadOnlyList<InventoryDevice> All => [.. options.CurrentValue.Inventory];

	/// <summary>
	/// Finds a device by name or host within one credential domain. A name wins over a host; a host that several devices of the
	/// domain share resolves to none of them.
	/// </summary>
	/// <param name="hostOrName">The route value.</param>
	/// <param name="domain">The credential domain the endpoint serves.</param>
	/// <param name="device">The device, when found.</param>
	/// <param name="ambiguous">
	/// <see langword="true"/> when no device has the name and more than one has the host, so the caller must use the name.
	/// </param>
	/// <returns><see langword="true"/> when exactly one device of that domain is meant.</returns>
	public bool TryFind(string hostOrName, string domain, [NotNullWhen(true)] out InventoryDevice? device, out bool ambiguous)
	{
		List<InventoryDevice> inDomain = [.. options.CurrentValue.Inventory.Where(candidate => string.Equals(candidate.Domain, domain, StringComparison.OrdinalIgnoreCase))];

		device = inDomain.Find(candidate => string.Equals(candidate.Name, hostOrName, StringComparison.OrdinalIgnoreCase));
		ambiguous = false;
		if (device is null)
		{
			List<InventoryDevice> onHost = inDomain.FindAll(candidate => string.Equals(candidate.Host, hostOrName, StringComparison.OrdinalIgnoreCase));
			ambiguous = onHost.Count > 1;
			device = onHost.Count == 1 ? onHost[0] : null;
		}

		return device is not null;
	}

	/// <summary>Gets the NetTiller client of the device's credential domain.</summary>
	/// <param name="device">The device.</param>
	/// <returns>The unkeyed client, or the client keyed <c>lab</c>.</returns>
	public INetTillerClient ClientFor(InventoryDevice device)
	{
		ArgumentNullException.ThrowIfNull(device);

		return string.Equals(device.Domain, LAB_DOMAIN, StringComparison.OrdinalIgnoreCase)
			? services.GetRequiredKeyedService<INetTillerClient>(LAB_DOMAIN)
			: services.GetRequiredService<INetTillerClient>();
	}

	/// <summary>Builds the NetTiller target for a device. Credentials are never set here: they come from the domain's options.</summary>
	/// <param name="device">The device.</param>
	/// <returns>The target.</returns>
	public static DeviceTarget TargetFor(InventoryDevice device)
	{
		ArgumentNullException.ThrowIfNull(device);

		return new DeviceTarget(device.Host, device.Port, device.DeviceType, device.Name);
	}

	/// <summary>Builds the NetTiller target for a RESTCONF call: the port is the HTTPS port of the <c>endpoint.restconf.port</c> attribute, and the SSH port is not used.</summary>
	/// <param name="device">The device.</param>
	/// <returns>The target; without the attribute the port is left to the package, which uses 443.</returns>
	public static DeviceTarget RestConfTargetFor(InventoryDevice device)
	{
		ArgumentNullException.ThrowIfNull(device);

		return new DeviceTarget(device.Host, PortOf(device, InventoryDevice.RESTCONF_PORT_ATTRIBUTE), device.DeviceType, device.Name);
	}

	/// <summary>
	/// Builds the NetTiller target for a NETCONF call: the port is the one of the <c>endpoint.netconf.port</c> attribute, and the client certificate
	/// is the only credential, so those of the domain's options (the SSH user and password) are not used.
	/// </summary>
	/// <param name="device">The device.</param>
	/// <param name="certificatePem">The client certificate in PEM form.</param>
	/// <param name="keyPem">The private key of the certificate in PEM form.</param>
	/// <returns>The target; without the attribute the port is left to the package, which uses 6513.</returns>
	public static DeviceTarget NetConfTargetFor(InventoryDevice device, string certificatePem, string keyPem)
	{
		ArgumentNullException.ThrowIfNull(device);

		return new DeviceTarget(device.Host, PortOf(device, InventoryDevice.NETCONF_PORT_ATTRIBUTE), device.DeviceType, device.Name)
		{
			Credentials = new DeviceCredentials { ClientCertificatePem = certificatePem, ClientCertificateKeyPem = keyPem },
		};
	}

	private static int? PortOf(InventoryDevice device, string attribute) =>
		device.Attributes.TryGetValue(attribute, out string? text) && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : null;
}
