// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Checks <see cref="NetBoxInventoryOptions"/>. Every message is fixed text that names settings and quotes no value, because it reaches logs.
/// </summary>
/// <remarks>The host runs it at start, and the constructor of the source runs it too, so that a source added as an instance is checked all the same.</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "Dependency injection creates it as the IValidateOptions of NetBoxInventoryOptions.")]
internal sealed class NetBoxInventoryOptionsValidator : IValidateOptions<NetBoxInventoryOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, NetBoxInventoryOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		List<string> failures = [];
		NetBoxConnectionRules.Check(options, failures);
		CheckMapping(options, failures);
		CheckHosts(options, failures);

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

	private static void CheckHosts(NetBoxInventoryOptions options, List<string> failures)
	{
		// Who edits the inventory chooses the address that receives device credentials, so allowing every host is said out loud.
		if ((options.AllowedHosts.Count == 0) != options.AllowAnyHost)
		{
			failures.Add("Set exactly one of AllowedHosts and AllowAnyHost: list the hosts that may receive device credentials in AllowedHosts, or allow every host with AllowAnyHost.");
		}

		if (!options.AllowedHosts.All(IsHostRule))
		{
			failures.Add("AllowedHosts must hold only host name suffixes, addresses and CIDR ranges such as 192.0.2.0/24.");
		}
	}

	// A range with a slash, whose host bits are zero; otherwise a name or an address, a suffix with or without its leading dot.
	private static bool IsHostRule(string? rule)
	{
		if (string.IsNullOrEmpty(rule))
		{
			return false;
		}

		return rule.Contains('/', StringComparison.Ordinal)
			? IsRange(rule)
			: Uri.CheckHostName(rule[0] == '.' ? rule[1..] : rule) != UriHostNameType.Unknown;
	}

	// The parser drops host bits without a word, so that 192.0.2.1/24 would allow the whole network.
	private static bool IsRange(string rule) =>
		IPNetwork.TryParse(rule, out IPNetwork range) && IPAddress.Parse(rule[..rule.IndexOf('/', StringComparison.Ordinal)]).Equals(range.BaseAddress);

	private static bool HasBlank(IEnumerable<string> values) => values.Any(string.IsNullOrWhiteSpace);
}
