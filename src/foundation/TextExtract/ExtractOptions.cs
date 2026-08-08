// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The options that apply while text is extracted.
/// </summary>
/// <remarks>
/// <para>
/// A <see langword="null"/> options argument means <see cref="Default"/>.
/// </para>
/// </remarks>
/// <seealso cref="ExtractLimits"/>
public sealed record ExtractOptions
{
	/// <summary>
	/// Gets the options with all defaults.
	/// </summary>
	/// <value>A shared instance with the default limits.</value>
	public static ExtractOptions Default { get; } = new();

	/// <summary>
	/// Gets the size limits that apply while text is extracted.
	/// </summary>
	/// <value>The limits; <see cref="ExtractLimits.Default"/> by default.</value>
	public ExtractLimits Limits { get; init; } = ExtractLimits.Default;

	/// <summary>
	/// Gets a value indicating whether a text that is not valid for the type of its field fails the extraction.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default: a text that is not valid for its type stays a text and one warning per field reports
	/// it. <see langword="true"/> makes the first such text fail the extraction with the code <c>TX1102</c>, without records.
	/// </value>
	/// <remarks>
	/// <para>
	/// The setting applies to one call, so one compiled template serves both modes. It has no effect on a template without a typed
	/// field, and it never changes which text is valid: the empty text is not converted in either mode.
	/// </para>
	/// </remarks>
	public bool StrictTypes { get; init; }

	/// <summary>
	/// Gets the options of the per-line trace, or <see langword="null"/> when no trace is recorded.
	/// </summary>
	/// <value>
	/// <see langword="null"/> by default. With a value, <see cref="ExtractResult.Trace"/> holds one entry for each examined line.
	/// </value>
	/// <remarks>
	/// <para>
	/// The trace holds device text (the captured values of the input); it must be handled like the input. The setting applies to one
	/// call, so one compiled template serves both modes, and it never changes the records, the diagnostics or the statistics.
	/// </para>
	/// </remarks>
	public ExtractTraceOptions? Trace { get; init; }

	/// <summary>
	/// Gets the options of the drift signals, or <see langword="null"/> when none are collected.
	/// </summary>
	/// <value>
	/// <see langword="null"/> by default. With a value, <see cref="ExtractResult.Drift"/> holds the numbers of the unmatched lines and,
	/// for a template set, of the records that no output row takes.
	/// </value>
	/// <remarks>
	/// <para>
	/// The signals hold numbers and template names only, never input text. The setting applies to one call and never changes the records,
	/// the diagnostics or the statistics.
	/// </para>
	/// </remarks>
	public ExtractDriftOptions? Drift { get; init; }

	/// <summary>
	/// Throws when a limit is outside its valid range.
	/// </summary>
	/// <exception cref="ArgumentNullException">Thrown when <see cref="Limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a limit is zero or negative.</exception>
	internal void Validate()
	{
		ArgumentNullException.ThrowIfNull(Limits);

		Limits.Validate();
		Trace?.Validate();
		Drift?.Validate();
	}
}
