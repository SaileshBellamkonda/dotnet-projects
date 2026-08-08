// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The options of the per-line trace of an extraction; a trace is recorded only when <see cref="ExtractOptions.Trace"/> holds an instance.
/// </summary>
/// <remarks>
/// <para>
/// A value of zero or less for <see cref="MaxLines"/> is invalid; the method that receives the options throws
/// <see cref="ArgumentOutOfRangeException"/> naming the property before it does any work, as it does for a limit of
/// <see cref="ExtractLimits"/>.
/// </para>
/// <para>
/// The trace holds device text (the captured values of the input); it must be handled like the input.
/// </para>
/// </remarks>
/// <seealso cref="ExtractTrace"/>
public sealed record ExtractTraceOptions
{
	/// <summary>
	/// Gets the options with all defaults.
	/// </summary>
	/// <value>A shared instance with the default number of lines.</value>
	public static ExtractTraceOptions Default { get; } = new();

	/// <summary>
	/// Gets the largest number of line entries the trace holds.
	/// </summary>
	/// <value>
	/// The limit; 10,000 by default. The entries of the first lines are kept; when a later line is examined,
	/// <see cref="ExtractTrace.IsTruncated"/> is <see langword="true"/>. A template set shares the limit across its templates. The
	/// limit bounds the number of entries, not the memory of the trace: an entry holds every rule that fired for its line with the
	/// texts the rule captured, so its size grows with the line and with the template.
	/// </value>
	public int MaxLines { get; init; } = 10_000;

	/// <summary>
	/// Throws when the limit is not greater than zero.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when the limit is zero or negative.</exception>
	internal void Validate() => ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxLines);
}
