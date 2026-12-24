// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// The checks that the options of every source of this package share. Every message is fixed text that names settings and quotes no value, because it reaches logs.
/// </summary>
internal static class NetBoxConnectionRules
{
	// The longest wait that a timer takes, which is the limit of the shared reader too.
	private static readonly TimeSpan _longestDuration = TimeSpan.FromMilliseconds(uint.MaxValue - 1);

	internal static void Check(NetBoxConnectionOptions options, List<string> failures)
	{
		CheckServer(options, failures);
		CheckLimits(options, failures);
	}

	private static void CheckServer(NetBoxConnectionOptions options, List<string> failures)
	{
		// The rule of every source name, which the registry of the inventory sources holds too.
		if (!FeatureNames.IsValidName(options.Name))
		{
			failures.Add("Name must be 1 to 64 letters, digits, dots, hyphens or underscores.");
		}

		// The same rules as the shared reader, which would otherwise refuse the address at the first listing.
		if (options.BaseAddress is not { IsAbsoluteUri: true } address
			|| !(address.Scheme == Uri.UriSchemeHttps || (options.AllowInsecureHttp && address.Scheme == Uri.UriSchemeHttp))
			|| address.UserInfo.Length > 0
			|| address.Query.Length > 0
			|| address.Fragment.Length > 0)
		{
			failures.Add("BaseAddress must be an absolute https address (http only with AllowInsecureHttp) without a user name, a query or a fragment.");
		}

		if ((options.Token is null) == (options.TokenProvider is null))
		{
			failures.Add("Exactly one of Token and TokenProvider must be set.");
		}
		else if (options.Token is { } token && (token.Length == 0 || token.Any(static character => character is <= ' ' or > '~')))
		{
			failures.Add("Token must not be empty and must hold only printable ASCII characters without spaces.");
		}
	}

	private static void CheckLimits(NetBoxConnectionOptions options, List<string> failures)
	{
		if (options.PageSize < 1)
		{
			failures.Add("PageSize must be at least 1.");
		}

		if (options.MaxEntries < 1)
		{
			failures.Add("MaxEntries must be at least 1.");
		}

		if (options.MaxResponseBytes < 1)
		{
			failures.Add("MaxResponseBytes must be at least 1.");
		}

		if (options.Timeout <= TimeSpan.Zero || options.Timeout > _longestDuration)
		{
			failures.Add("Timeout must be more than zero and at most 49 days.");
		}

		if (options.ListTimeout <= TimeSpan.Zero || options.ListTimeout > _longestDuration)
		{
			failures.Add("ListTimeout must be more than zero and at most 49 days.");
		}
	}
}
