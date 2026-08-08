// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The limits and the match timeout that apply while a catalog is read and searched.
/// </summary>
/// <remarks>
/// <para>
/// A <see langword="null"/> options argument means <see cref="Default"/>. A limit of zero or less, and a timeout that is
/// not greater than zero or is greater than 2,147,483,646 milliseconds, make the method that receives the options throw
/// <see cref="ArgumentOutOfRangeException"/> naming the property before it does any work.
/// </para>
/// </remarks>
public sealed record CatalogOptions
{
	/// <summary>
	/// Gets the options with all defaults.
	/// </summary>
	/// <value>A shared instance with the default limits and the default match timeout.</value>
	public static CatalogOptions Default { get; } = new();

	/// <summary>
	/// Gets the longest catalog text, in characters, that is read; a leading byte-order mark counts.
	/// </summary>
	/// <value>The limit in characters; 2,097,152 by default. A longer text is reported as TX0001.</value>
	public int MaxCatalogChars { get; init; } = 2_097_152;

	/// <summary>
	/// Gets the largest number of entries a catalog may declare.
	/// </summary>
	/// <value>The limit; 20,000 by default. One more entry is reported as TX2016.</value>
	public int MaxEntries { get; init; } = 20_000;

	/// <summary>
	/// Gets the longest pattern literal, in characters, of a catalog entry.
	/// </summary>
	/// <value>The limit; 4,096 by default. A longer literal is reported as TX0302.</value>
	public int MaxPatternChars { get; init; } = 4_096;

	/// <summary>
	/// Gets the longest time a single regular-expression match against a catalog pattern may take.
	/// </summary>
	/// <value>
	/// A time span greater than zero and at most 2,147,483,646 milliseconds; fractions of a millisecond are accepted and
	/// <see cref="Timeout.InfiniteTimeSpan"/> is not. Two seconds by default.
	/// </value>
	public TimeSpan MatchTimeout { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Throws when a limit or the timeout is outside its valid range.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a value is out of range.</exception>
	internal void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxCatalogChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxEntries);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxPatternChars);
		OptionValidation.ThrowIfInvalidTimeout(MatchTimeout, nameof(MatchTimeout));
	}
}
