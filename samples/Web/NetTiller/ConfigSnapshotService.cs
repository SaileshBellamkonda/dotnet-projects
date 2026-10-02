// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Fetches a configuration through <see cref="INetTillerClient"/> and prepares it for storing and returning.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed class ConfigSnapshotService(IOptionsMonitor<NetTillerOptions> netTillerOptions)
{
	/// <summary>Fetches a device configuration and normalizes its text.</summary>
	/// <param name="device">The inventory device.</param>
	/// <param name="client">The client of the device's credential domain.</param>
	/// <param name="normalizer">The normalizer of the container, which <c>AddNetTiller</c> registers: the one the client hashes with, so that the text returned here is normalized the way the hash was.</param>
	/// <param name="source">Which configuration to fetch when the driver has a command for it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// The client's snapshot with its text normalized: <see cref="ConfigSnapshot.Text"/> is redacted by the client (per
	/// <see cref="NetTillerOptions.RedactConfigSecrets"/>) and normalized here, and <see cref="ConfigSnapshot.Sha256"/> is the hash of the normalized
	/// <em>unredacted</em> text so that a rotated password still shows up as a change. This is the only text the sample returns or stores.
	/// </returns>
	public static async Task<ConfigSnapshot> CaptureAsync(InventoryDevice device, INetTillerClient client, ConfigNormalizer normalizer, ConfigSource source, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(normalizer);

		DeviceTarget target = DeviceInventory.TargetFor(device);

		// Platforms whose driver has no configuration command (linux, generic) use the operator's ConfigCommand from the inventory.
		ConfigSnapshot snapshot = string.IsNullOrWhiteSpace(device.ConfigCommand)
			? await client.GetConfigAsync(target, source, cancellationToken).ConfigureAwait(false)
			: await client.GetConfigAsync(target, source, new ConfigRetrievalOptions { Command = device.ConfigCommand }, cancellationToken).ConfigureAwait(false);

		return snapshot with { Text = normalizer.Normalize(snapshot.Text, snapshot.DeviceType) };
	}

	/// <summary>Masks secrets in command output that the API is about to return, unless the domain opted out.</summary>
	/// <param name="text">The command output.</param>
	/// <param name="domain">The credential domain the text came from.</param>
	/// <returns>The text with secret lines masked.</returns>
	public string RedactForDisplay(string text, string domain)
	{
		ArgumentNullException.ThrowIfNull(text);

		NetTillerOptions options = OptionsFor(domain);

		// Command output is not a ConfigSnapshot: the client returns it as the device printed it unless NetTillerOptions.RedactCommandOutput is on (off by default), so the sample masks it for display. The static redactor knows no rules that were added to the container.
		return options.RedactConfigSecrets ? ConfigRedactor.Redact(text, options.SecretLinePatterns) : text;
	}

	private NetTillerOptions OptionsFor(string domain) => netTillerOptions.Get(
		string.Equals(domain, DeviceInventory.LAB_DOMAIN, StringComparison.OrdinalIgnoreCase) ? DeviceInventory.LAB_DOMAIN : Options.DefaultName);
}
