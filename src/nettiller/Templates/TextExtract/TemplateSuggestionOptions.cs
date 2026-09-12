// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Options for <see cref="TemplateSuggester.Suggest(string, TemplateSuggestionOptions)"/> and <see cref="TemplateSuggester.Suggest(IReadOnlyList{string}, TemplateSuggestionOptions)"/>.
/// </summary>
/// <remarks>
/// <para>
/// An immutable set of <see langword="init"/>-only settings; <see cref="TemplateSuggester.Suggest(string, TemplateSuggestionOptions)"/> uses the defaults when it is given <see langword="null"/>. An instance can be shared
/// across calls and threads.
/// </para>
/// <para>
/// <see cref="InferTypes"/> decides the format version of the suggested template: version 2 with a type word per column that the sample supports, or version 1 with text columns only. <see cref="MaxSampleChars"/>
/// protects the process rather than shapes the result: a longer sample is refused with an <see cref="ArgumentException"/> instead of being cut.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record TemplateSuggestionOptions
{
	/// <summary>The default for <see cref="MaxSampleChars"/>.</summary>
	public const int DEFAULT_MAX_SAMPLE_CHARS = 262_144;

	/// <summary>Gets a value that tells whether the suggestion gives each column the type that its values in the sample support.</summary>
	/// <value>
	/// <see langword="true"/> to write a template of format version 2 whose columns carry an <c>as</c> type when every non-empty value of the column in the sample is valid for the type; <see langword="false"/> to write a
	/// template of format version 1 with text columns only. The default is <see langword="true"/>.
	/// </value>
	/// <remarks>
	/// A template of format version 2 needs a reader that knows that version. The captured text of a typed column is kept beside its typed value, so a consumer of the strings loses nothing.
	/// </remarks>
	public bool InferTypes { get; init; } = true;

	/// <summary>Gets the largest sample, in characters, that <see cref="TemplateSuggester"/> accepts.</summary>
	/// <value>A positive count that each sample is held to. Defaults to <see cref="DEFAULT_MAX_SAMPLE_CHARS"/>. A value that is not positive makes the suggester throw an <see cref="ArgumentOutOfRangeException"/>; a longer sample makes it throw an <see cref="ArgumentException"/>.</value>
	public int MaxSampleChars { get; init; } = DEFAULT_MAX_SAMPLE_CHARS;
}
