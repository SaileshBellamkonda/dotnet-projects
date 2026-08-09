// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// What a field of a <c>SchemaForm</c> holds.
/// </summary>
internal enum SchemaFieldKind
{
	/// <summary>A text.</summary>
	Text,

	/// <summary>A number without a fraction.</summary>
	WholeNumber,

	/// <summary>Any number.</summary>
	DecimalNumber,

	/// <summary>Yes or no.</summary>
	Flag,

	/// <summary>One of listed values.</summary>
	Choice,

	/// <summary>An object with fields of its own.</summary>
	Group,
}

/// <summary>
/// One field of a form: what the schema says about it, and what the user has entered.
/// </summary>
internal sealed class SchemaFormField
{
	/// <summary>Gets the property name; empty for the root.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the names from the root, joined by dots.</summary>
	public required string Path { get; init; }

	/// <summary>Gets what the field holds.</summary>
	public required SchemaFieldKind Kind { get; init; }

	/// <summary>Gets the label.</summary>
	public required string Title { get; init; }

	/// <summary>Gets the explanation the schema gives.</summary>
	public string? Description { get; init; }

	/// <summary>Gets the format annotation, such as <c>date-time</c>.</summary>
	public string? Format { get; init; }

	/// <summary>Gets whether the object that holds the field must have it.</summary>
	public bool Required { get; init; }

	/// <summary>Gets whether the value may be <c>null</c>.</summary>
	public bool Nullable { get; init; }

	/// <summary>Gets the fewest characters a text may have.</summary>
	public int? MinLength { get; init; }

	/// <summary>Gets the most characters a text may have.</summary>
	public int? MaxLength { get; init; }

	/// <summary>Gets the pattern a text must contain.</summary>
	public Regex? Pattern { get; init; }

	/// <summary>Gets the smallest number allowed.</summary>
	public decimal? Minimum { get; init; }

	/// <summary>Gets the largest number allowed.</summary>
	public decimal? Maximum { get; init; }

	/// <summary>Gets the values of a choice.</summary>
	public IReadOnlyList<JsonElement> Choices { get; init; } = [];

	/// <summary>Gets the fields of a group.</summary>
	public IReadOnlyList<SchemaFormField> Children { get; init; } = [];

	/// <summary>Gets the value the schema suggests.</summary>
	public JsonElement? Default { get; init; }

	/// <summary>Gets or sets the entered text of a text or number field.</summary>
	public string? Text { get; set; }

	/// <summary>Gets or sets the answer of a flag; <see langword="null"/> when none was given.</summary>
	public bool? Flag { get; set; }

	/// <summary>Gets or sets the index of the chosen value; negative when none is chosen.</summary>
	public int Choice { get; set; } = -1;

	/// <summary>Gets or sets whether the document the form started from held <c>null</c> here, which is then kept.</summary>
	public bool ExplicitNull { get; set; }

	/// <summary>Gets or sets whether the document the form started from held an empty text here, which is then kept.</summary>
	public bool EmptyText { get; set; }

	/// <summary>
	/// Gets or sets whether a flag still holds the answer it started with because it has to have one. Such an answer is no
	/// entry: it does not by itself make an optional object part of the document.
	/// </summary>
	public bool Implicit { get; set; }

	/// <summary>Gets or sets whether the user has changed the field, which is when its error shows.</summary>
	public bool Touched { get; set; }

	/// <summary>Gets or sets what is wrong with the entry.</summary>
	public string? Error { get; set; }
}
