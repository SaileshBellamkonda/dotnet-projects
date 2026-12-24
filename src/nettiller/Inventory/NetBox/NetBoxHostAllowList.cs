// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The hosts a device may have, from <see cref="NetBoxInventoryOptions.AllowedHosts"/>. An address is matched by addresses and ranges only, a name by names and suffixes only.
/// </summary>
internal sealed class NetBoxHostAllowList
{
	private readonly List<IPNetwork> _ranges = [];

	private readonly List<IPAddress> _addresses = [];

	private readonly List<string> _suffixes = [];

	// The rules have passed the options validator.
	internal NetBoxHostAllowList(IEnumerable<string> rules)
	{
		foreach (string rule in rules)
		{
			if (rule.Contains('/', StringComparison.Ordinal))
			{
				_ranges.Add(IPNetwork.Parse(rule));
			}
			else if (IPAddress.TryParse(rule, out IPAddress? address))
			{
				_addresses.Add(address);
			}
			else
			{
				_suffixes.Add(rule.TrimEnd('.'));
			}
		}
	}

	internal bool Allows(string host)
	{
		if (IPAddress.TryParse(host, out IPAddress? address))
		{
			return _addresses.Contains(address) || _ranges.Exists(range => range.Contains(address));
		}

		string name = host.TrimEnd('.');

		// A suffix ends at a label, so that example.net does not allow badexample.net.
		return _suffixes.Exists(suffix => suffix.StartsWith('.')
			? name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
			: name.Equals(suffix, StringComparison.OrdinalIgnoreCase) || name.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase));
	}
}
