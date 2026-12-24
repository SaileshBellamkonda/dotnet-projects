// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Checks <see cref="NetBoxInventoryOptions"/>. Every message is fixed text that names settings and quotes no value, because it reaches logs.
/// </summary>
/// <remarks>The host runs it at start, and the constructor of the source runs it too, so that a source added as an instance is checked all the same.</remarks>
internal sealed class NetBoxInventoryOptionsValidator : IValidateOptions<NetBoxInventoryOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetBoxInventoryOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		options.CheckServerSettings(failures);
		CheckMapping(options, failures);
		InventoryHostAllowList.Check(options.AllowedHosts, options.AllowAnyHost, failures);

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}

	/// <summary>Returns the options when they pass.</summary>
	/// <param name="options">The options.</param>
	/// <returns><paramref name="options"/>.</returns>
	/// <exception cref="OptionsValidationException">Thrown when a setting is wrong.</exception>
	internal static NetBoxInventoryOptions Checked(NetBoxInventoryOptions options)
	{
		ValidateOptionsResult result = new NetBoxInventoryOptionsValidator().Validate(Options.DefaultName, options);

		return result.Failed
			? throw new OptionsValidationException(Options.DefaultName, typeof(NetBoxInventoryOptions), result.Failures)
			: options;
	}

	private static void CheckMapping(NetBoxInventoryOptions options, List<string> failures)
	{
		NetBoxDeviceFilters filters = options.Filters;
		if (HasBlank(filters.Sites) || HasBlank(filters.Roles) || HasBlank(filters.Tags) || HasBlank(filters.Platforms) || HasBlank(filters.Statuses))
		{
			failures.Add("Filters must hold no blank value.");
		}

		if (HasBlank(options.PlatformMap.Keys) || HasBlank(options.PlatformMap.Values))
		{
			failures.Add("PlatformMap must hold no blank platform and no blank device type.");
		}

		if (HasBlank(options.CredentialDomainMap.Keys) || HasBlank(options.CredentialDomainMap.Values))
		{
			failures.Add("CredentialDomainMap must hold no blank key and no blank credential domain.");
		}

		if (options.CredentialDomainField is { } domainField && !NetBoxCredentialDomainField.IsValid(domainField))
		{
			failures.Add("CredentialDomainField must be role, site, tag or custom.<name of a custom field>.");
		}

		// Either one alone would give no device a credential domain without a word.
		if ((options.CredentialDomainField is null) != (options.CredentialDomainMap.Count == 0))
		{
			failures.Add("Set CredentialDomainField and CredentialDomainMap together, or neither.");
		}

		if (!Enum.IsDefined(options.HostSource))
		{
			failures.Add("HostSource is not a defined value.");
		}

		if (HasBlank(options.IncludedCustomFields))
		{
			failures.Add("IncludedCustomFields must hold no blank name.");
		}

		if (options.PortCustomField is { } portField && string.IsNullOrWhiteSpace(portField))
		{
			failures.Add("PortCustomField must be null or the name of a custom field.");
		}
	}

	private static bool HasBlank(IEnumerable<string> values) => values.Any(string.IsNullOrWhiteSpace);
}
