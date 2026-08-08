// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The options of the drift signals of an extraction; they are collected only when <see cref="ExtractOptions.Drift"/> holds an instance.
/// </summary>
/// <remarks>
/// <para>
/// A value of zero or less for <see cref="MaxEntries"/> is invalid; the method that receives the options throws
/// <see cref="ArgumentOutOfRangeException"/> naming the property before it does any work, as it does for a limit of
/// <see cref="ExtractLimits"/>.
/// </para>
/// <para>
/// The signals hold line numbers, record numbers and template names only, never input text.
/// </para>
/// </remarks>
/// <seealso cref="ExtractDrift"/>
public sealed record ExtractDriftOptions
{
	/// <summary>
	/// Gets the options with all defaults.
	/// </summary>
	/// <value>A shared instance with the default number of entries.</value>
	public static ExtractDriftOptions Default { get; } = new();

	/// <summary>
	/// Gets the largest number of entries each list of the signals holds.
	/// </summary>
	/// <value>
	/// The limit; 100 by default. It applies to <see cref="ExtractDrift.UnmatchedLines"/> and to
	/// <see cref="ExtractDrift.DroppedJoinRecords"/> each, and a template set shares it across its templates. The first entries are
	/// kept; when another one is found, <see cref="ExtractDrift.IsTruncated"/> is <see langword="true"/>.
	/// </value>
	public int MaxEntries { get; init; } = 100;

	/// <summary>
	/// Throws when the limit is not greater than zero.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when the limit is zero or negative.</exception>
	internal void Validate() => ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxEntries);
}
