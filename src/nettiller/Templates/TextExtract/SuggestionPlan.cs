// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// What the suggester has decided to write: the fields and the states of a template, with the values of the sample that decide the types.
/// </summary>
internal sealed class SuggestionPlan
{
	/// <summary>Gets the description of the shape that the template follows, as the comment of the template says it.</summary>
	internal required string Comment { get; init; }

	/// <summary>Gets the records that the template is expected to yield from each sample, in the order of the samples: one for each block of key and value lines, or for each line that is not blank; for a table, one for each row that the plan chose, or none when the table cannot be taken whole (a line between its header and its last row that is no row, or a line above its first row that would be lost). A record holds, for each field in declaration order, the values that it must have. The check of the suggestion compares each sample with its records and never claims a sample that expects none.</summary>
	internal required IReadOnlyList<IReadOnlyList<List<string>[]>> ExpectedBySample { get; init; }

	/// <summary>Gets how much of the sample the shape explains, to choose between two shapes: the rows of a table, or the key and value lines with a value.</summary>
	internal int Evidence { get; init; }

	/// <summary>Gets the fields of the template in declaration order.</summary>
	internal List<Field> Fields { get; } = [];

	/// <summary>Gets the states of the template in order; the first one is the initial state.</summary>
	internal List<State> States { get; } = [new State("Start")];

	/// <summary>Gets the initial state.</summary>
	internal State Start => States[0];

	/// <summary>Makes the plan of last resort: one record for each line that is not blank.</summary>
	/// <param name="samples">The lines of each sample, in the order of the samples.</param>
	/// <returns>The plan.</returns>
	internal static SuggestionPlan ForLines(IReadOnlyList<IReadOnlyList<SuggestionLine>> samples)
	{
		ArgumentNullException.ThrowIfNull(samples);

		List<IReadOnlyList<List<string>[]>> expected =
		[
			.. samples.Select(static lines => lines.Where(static line => line.Kind != SuggestionLine.LineKind.Blank).Select(static line => Record([line.Text.Trim()])).ToList()),
		];
		SuggestionPlan plan = new()
		{
			Comment = "no table or block of key and value lines was recognized; one record per non-blank line.",
			ExpectedBySample = expected,
		};
		plan.Fields.Add(new Field { Name = "LINE", Pattern = Field.REST_OF_LINE });
		plan.Start.Rules.Add(new Rule(@"\s*{{LINE}}\s*$", "emit"));
		return plan;
	}

	/// <summary>Makes an expected record from the text of each field.</summary>
	/// <param name="cells">The text of each field in declaration order; the empty text for a field without a value.</param>
	/// <returns>The record: for each field its values, none for the empty text.</returns>
	internal static List<string>[] Record(IEnumerable<string> cells)
	{
		ArgumentNullException.ThrowIfNull(cells);

		return [.. cells.Select(static cell => cell.Length > 0 ? new List<string> { cell } : [])];
	}

	/// <summary>A field of the template.</summary>
	internal sealed class Field
	{
		/// <summary>The pattern of a value that is the rest of a line without white space around it.</summary>
		internal const string REST_OF_LINE = @".*\S";

		/// <summary>The pattern of a value that is a single word.</summary>
		internal const string WORD = @"\S+";

		/// <summary>Gets the name of the field.</summary>
		internal required string Name { get; init; }

		/// <summary>Gets the pattern of the field.</summary>
		internal required string Pattern { get; init; }

		/// <summary>Gets a value that tells whether the field collects the values of a key that occurs more than once in a block.</summary>
		internal bool IsCollect { get; init; }

		/// <summary>Gets or sets the type of the field; <see cref="FieldType.Text"/> until the types are inferred.</summary>
		internal FieldType Type { get; set; }

		/// <summary>Gets the non-empty values that the sample gives the field, which decide its type.</summary>
		internal List<string> Values { get; } = [];
	}

	/// <summary>A state of the template.</summary>
	/// <param name="Name">The name of the state.</param>
	internal sealed record State(string Name)
	{
		/// <summary>Gets the rules of the state in order.</summary>
		internal List<Rule> Rules { get; } = [];
	}

	/// <summary>A rule of the template.</summary>
	/// <param name="Pattern">The text of the pattern literal.</param>
	/// <param name="Actions">The actions after <c>then</c>, or <see langword="null"/> for none.</param>
	internal sealed record Rule(string Pattern, string? Actions);
}
