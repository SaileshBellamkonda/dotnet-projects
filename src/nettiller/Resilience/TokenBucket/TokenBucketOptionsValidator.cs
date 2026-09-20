// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// Validates <see cref="TokenBucketOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together. A message names the option and its limits, never the value.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<TokenBucketOptions>, so it is not actually unused.")]
internal sealed class TokenBucketOptionsValidator : IValidateOptions<TokenBucketOptions>
{
	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, TokenBucketOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("TokenBucketOptions instance is null.");
		}

		List<string> failures = [];

		if (options.Burst is < 1 or > TokenBucketOptions.MAX_BURST)
		{
			failures.Add($"Burst must be from 1 to {TokenBucketOptions.MAX_BURST}.");
		}

		if (options.RefillInterval < TokenBucketOptions.MinRefillInterval || options.RefillInterval > TokenBucketOptions.MaxRefillInterval)
		{
			failures.Add("RefillInterval must be from one millisecond to one hour.");
		}

		if (options.MaxKeys is < 1 or > TokenBucketOptions.MAX_KEYS_LIMIT)
		{
			failures.Add($"MaxKeys must be from 1 to {TokenBucketOptions.MAX_KEYS_LIMIT}.");
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
