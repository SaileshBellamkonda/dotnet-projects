// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The bounds of a <see cref="StructuredOutputParserChain"/>: how much output it accepts and how long all its parsers may take.
/// </summary>
/// <remarks>
/// <para>
/// Both bounds protect the caller from a template or a parser that cannot handle what a device sends. The time bound is cooperative: the chain cancels the token it hands to the parsers and does not
/// ask the next parser once the time is used up, but it cannot interrupt a parser that ignores the token.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record StructuredParseLimits
{
	/// <summary>The default longest output: 16 Mi (16,777,216) characters, the default of <see cref="NetTillerOptions.MaxBufferedOutputLength"/>.</summary>
	public const int DEFAULT_MAX_INPUT_LENGTH = 16 * 1024 * 1024;

	/// <summary>The default time allowed to all parsers of one call: one minute.</summary>
	public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(1);

	/// <summary>Gets the longest output the chain passes to a parser.</summary>
	/// <value>The number of characters; positive. The default is <see cref="DEFAULT_MAX_INPUT_LENGTH"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	public int MaxInputLength
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
			field = value;
		}
	} = DEFAULT_MAX_INPUT_LENGTH;

	/// <summary>Gets the time all the parsers of one call may use together.</summary>
	/// <value>The timeout, or <see cref="System.Threading.Timeout.InfiniteTimeSpan"/> for no bound. The default is <see cref="DefaultTimeout"/>.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative and not infinite.</exception>
	public TimeSpan Timeout
	{
		get;
		init
		{
			if (value != System.Threading.Timeout.InfiniteTimeSpan)
			{
				ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			}

			field = value;
		}
	} = DefaultTimeout;
}
