// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The hosts that the devices of an inventory server may have. Whoever edits the server chooses where device credentials are sent, so a source lists only the hosts that are allowed here.
/// </summary>
/// <remarks>
/// <para>
/// A rule is a host name suffix, an address or a CIDR range. An address is matched by addresses and ranges only, a name by names and suffixes only. A suffix allows the name itself and what is
/// below it; with a leading dot only what is below it.
/// </para>
/// </remarks>
public sealed class InventoryHostAllowList
{
	private const string WRONG_RULE = "AllowedHosts must hold only host name suffixes, addresses and CIDR ranges such as 192.0.2.0/24.";

	private readonly List<IPNetwork> _ranges = [];

	private readonly List<IPAddress> _addresses = [];

	private readonly List<string> _suffixes = [];

	/// <summary>Initializes a new instance of the <see cref="InventoryHostAllowList"/> class.</summary>
	/// <param name="rules">The rules. A later change to the collection has no effect.</param>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A rule is none of the three forms. The message does not quote it.</exception>
	public InventoryHostAllowList(IEnumerable<string> rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		foreach (string rule in rules)
		{
			if (!IsRule(rule))
			{
				throw new ArgumentException(WRONG_RULE, nameof(rules));
			}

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

	/// <summary>Adds a message when the settings of a source are wrong: exactly one of a filled list and the permission for every host is expected, and each rule has to be one.</summary>
	/// <param name="rules">The rules of the source.</param>
	/// <param name="allowAnyHost">Whether the source allows every host.</param>
	/// <param name="failures">What the messages are added to. They name the settings <c>AllowedHosts</c> and <c>AllowAnyHost</c> and quote no value.</param>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> or <paramref name="failures"/> is <see langword="null"/>.</exception>
	public static void Check(ICollection<string> rules, bool allowAnyHost, ICollection<string> failures)
	{
		ArgumentNullException.ThrowIfNull(rules);
		ArgumentNullException.ThrowIfNull(failures);

		// Allowing every host is said out loud.
		if ((rules.Count == 0) != allowAnyHost)
		{
			failures.Add("Set exactly one of AllowedHosts and AllowAnyHost: list the hosts that may receive device credentials in AllowedHosts, or allow every host with AllowAnyHost.");
		}

		if (!rules.All(IsRule))
		{
			failures.Add(WRONG_RULE);
		}
	}

	/// <summary>Gives the one written form of an address, so that what is checked is what is connected to.</summary>
	/// <param name="text">An address without a prefix length.</param>
	/// <returns>The address, or <see langword="null"/> when the text is none or has a zone, which names an interface that an address from a server cannot know.</returns>
	public static string? CanonicalAddress(string? text) =>
		text is not null && !text.Contains('%', StringComparison.Ordinal) && IPAddress.TryParse(text, out IPAddress? address) ? address.ToString() : null;

	/// <summary>Tells whether a device may have a host.</summary>
	/// <param name="host">A host name or an address.</param>
	/// <returns><see langword="true"/> when a rule allows it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="host"/> is <see langword="null"/>.</exception>
	public bool Allows(string host)
	{
		ArgumentNullException.ThrowIfNull(host);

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

	// A range with a slash, whose host bits are zero; otherwise a name or an address, a suffix with or without its leading dot.
	private static bool IsRule(string? rule)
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
}
