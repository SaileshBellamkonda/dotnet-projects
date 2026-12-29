// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.NetTiller;

/// <summary>
/// Validates <see cref="SampleOptions"/> at start-up, most importantly the device names that become folder names.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
internal sealed partial class SampleOptionsValidator : IValidateOptions<SampleOptions>
{
	private const string PLACEHOLDER = "CHANGE_ME";

	[GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]{0,63}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex SafeName();

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, SampleOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);

		foreach (InventoryDevice device in options.Inventory)
		{
			if (!SafeName().IsMatch(device.Name) || device.Name.Contains("..", StringComparison.Ordinal))
			{
				failures.Add("Inventory device names must be 1-64 characters of letters, digits, '.', '-' and '_' and start with a letter or digit.");
			}
			else if (!names.Add(device.Name))
			{
				failures.Add($"Inventory device name '{device.Name}' is used more than once.");
			}

			if (string.IsNullOrWhiteSpace(device.Host))
			{
				failures.Add($"Inventory device '{device.Name}' has no Host.");
			}

			if (!DeviceInventory.IsKnownDomain(device.Domain))
			{
				failures.Add($"Inventory device '{device.Name}' has an unknown Domain '{device.Domain}' (use 'default' or 'lab').");
			}

			foreach (string attribute in (ReadOnlySpan<string>)[InventoryDevice.RESTCONF_PORT_ATTRIBUTE, InventoryDevice.NETCONF_PORT_ATTRIBUTE])
			{
				if (device.Attributes.TryGetValue(attribute, out string? port) && !(int.TryParse(port, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number is >= 1 and <= 65535))
				{
					failures.Add($"Inventory device '{device.Name}' has an {attribute} that is not a port.");
				}
			}
		}

		if (options.NetConf.Enabled)
		{
			ValidateNetConf(options.NetConf, failures);
		}

		if (options.RestConf.Enabled && (options.RestConf.AllowedWritePrefixes.Count == 0 || options.RestConf.AllowedWritePrefixes.Any(static prefix => !prefix.StartsWith(RestConfWriteGate.INTENT_PREFIX, StringComparison.Ordinal))))
		{
			failures.Add($"RestConf.AllowedWritePrefixes needs at least one entry, and each starts with '{RestConfWriteGate.INTENT_PREFIX}'.");
		}

		if (options.Backup.Interval <= TimeSpan.Zero)
		{
			failures.Add("Backup.Interval must be positive.");
		}

		if (options.Backup.InitialDelay < TimeSpan.Zero)
		{
			failures.Add("Backup.InitialDelay must not be negative.");
		}

		if (options.Backup.Enabled && string.IsNullOrWhiteSpace(options.Backup.Directory))
		{
			failures.Add("Backup.Directory is required when the backup loop is enabled.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	// The placeholders of appsettings.json name no file and are refused, so the host does not start with NETCONF on until they are replaced.
	private static void ValidateNetConf(NetConfSampleOptions netConf, List<string> failures)
	{
		if (!File.Exists(netConf.ClientCertificatePath) || !File.Exists(netConf.ClientCertificateKeyPath))
		{
			failures.Add("NetConf.ClientCertificatePath and NetConf.ClientCertificateKeyPath must name existing files.");
		}

		if (netConf.AllowedElements.Count == 0 || netConf.AllowedElements.Any(static name => name.StartsWith(PLACEHOLDER, StringComparison.Ordinal) || !SafeName().IsMatch(name)))
		{
			failures.Add("NetConf.AllowedElements needs at least one element name, such as 'interfaces'.");
		}
	}
}
