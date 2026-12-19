// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the validator checks the experimental settings of protocols

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// Validates <see cref="TokenBucketProtocolOptions"/>.
/// </summary>
/// <remarks>
/// <para>
/// All failures are reported together. A message names the setting and its limits, never a key or a value: a dictionary has no positions, and a key is a value that the host wrote.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of IValidateOptions<TokenBucketProtocolOptions>, so it is not actually unused.")]
internal sealed class TokenBucketProtocolOptionsValidator : IValidateOptions<TokenBucketProtocolOptions>
{
	// The most characters of a protocol key.
	private const int MAX_PROTOCOL_LENGTH = 32;

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, TokenBucketProtocolOptions options)
	{
		if (options is null)
		{
			return ValidateOptionsResult.Fail("TokenBucketProtocolOptions instance is null.");
		}

		List<string> failures = [];
		foreach ((string protocol, TokenBucketProtocolLimit? own) in options.PerProtocol)
		{
			// The shape of a protocol key of the core, in either case.
			if (protocol.Length is 0 or > MAX_PROTOCOL_LENGTH || !char.IsAsciiLetter(protocol[0]) || !protocol.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-'))
			{
				failures.Add($"PerProtocol has a key that is not a protocol key: 1 to {MAX_PROTOCOL_LENGTH} ASCII letters, digits or hyphens that start with a letter.");
			}

			if (own is null)
			{
				failures.Add("PerProtocol has an entry that is null.");
				continue;
			}

			if (own.Burst is < 1 or > TokenBucketOptions.MAX_BURST)
			{
				failures.Add($"PerProtocol has an entry with a Burst that is not from 1 to {TokenBucketOptions.MAX_BURST}.");
			}

			if (own.RefillInterval is { } refill && (refill < TokenBucketOptions.MinRefillInterval || refill > TokenBucketOptions.MaxRefillInterval))
			{
				failures.Add("PerProtocol has an entry with a RefillInterval that is not from one millisecond to one hour.");
			}
		}

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}
