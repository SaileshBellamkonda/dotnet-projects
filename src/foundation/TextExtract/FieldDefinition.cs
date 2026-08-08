// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Describes one field of a template: a column of the output with the pattern fragment that recognizes its value.
/// </summary>
/// <remarks>
/// <para>
/// A field is declared once with a <c>field</c> directive. Its options are a set: <see cref="IsCarry"/>,
/// <see cref="IsBackfill"/>, <see cref="IsCollect"/>, <see cref="IsRequired"/>, <see cref="IsKey"/> and
/// <see cref="Placeholder"/>; a field of a template of format version 2 or later also has a <see cref="Type"/>, and one of
/// version 3 may have a <see cref="Default"/>. The type is immutable; equality is not part of its contract.
/// </para>
/// </remarks>
public sealed class FieldDefinition
{
	/// <summary>
	/// Initializes a field definition.
	/// </summary>
	/// <param name="name">The field name as declared.</param>
	/// <param name="pattern">The pattern fragment, without the surrounding capture.</param>
	/// <param name="isCarry">Whether the <c>carry</c> option was given.</param>
	/// <param name="isBackfill">Whether the <c>backfill</c> option was given.</param>
	/// <param name="isCollect">Whether the <c>collect</c> option was given.</param>
	/// <param name="isRequired">Whether the <c>required</c> option was given.</param>
	/// <param name="isKey">Whether the <c>key</c> option was given.</param>
	/// <param name="placeholder">The text of the <c>placeholder</c> option, or <see langword="null"/> when it was not given.</param>
	/// <param name="type">The type named by the <c>as</c> option, or <see cref="FieldType.Text"/> when it was not given.</param>
	/// <param name="defaultText">The text of the <c>default</c> option, or <see langword="null"/> when it was not given.</param>
	/// <param name="nameLine">The 1-based line of the <c>field</c> line that declares the field.</param>
	/// <param name="nameColumn">The 1-based column of the name of the field on that line.</param>
	internal FieldDefinition(
		string name,
		string pattern,
		bool isCarry,
		bool isBackfill,
		bool isCollect,
		bool isRequired,
		bool isKey,
		string? placeholder,
		FieldType type,
		string? defaultText,
		int nameLine,
		int nameColumn)
	{
		Name = name;
		Pattern = pattern;
		IsCarry = isCarry;
		IsBackfill = isBackfill;
		IsCollect = isCollect;
		IsRequired = isRequired;
		IsKey = isKey;
		Placeholder = placeholder;
		Type = type;
		Default = defaultText;
		NameLine = nameLine;
		NameColumn = nameColumn;
	}

	/// <summary>
	/// Gets the name of the field as declared.
	/// </summary>
	/// <value>The name, unique among the fields of a template when compared ignoring case.</value>
	public string Name { get; }

	/// <summary>
	/// Gets the pattern fragment that recognizes the value of the field.
	/// </summary>
	/// <value>
	/// The pattern as written in the template, without the surrounding capture group; in a template of version 3 a reference to a
	/// fragment (<c>{{@NAME}}</c>) stands expanded, so the text is a complete pattern.
	/// </value>
	public string Pattern { get; }

	/// <summary>
	/// Gets a value indicating whether the cell of the field survives <c>emit</c> and <c>reset</c>.
	/// </summary>
	/// <value><see langword="true"/> when the field was declared with <c>carry</c>.</value>
	public bool IsCarry { get; }

	/// <summary>
	/// Gets a value indicating whether a non-empty text is copied into already emitted rows with an empty cell.
	/// </summary>
	/// <value><see langword="true"/> when the field was declared with <c>backfill</c>.</value>
	public bool IsBackfill { get; }

	/// <summary>
	/// Gets a value indicating whether the field is a list to which every capture appends an item.
	/// </summary>
	/// <value><see langword="true"/> when the field was declared with <c>collect</c>.</value>
	public bool IsCollect { get; }

	/// <summary>
	/// Gets a value indicating whether a record in which the field is empty is not emitted.
	/// </summary>
	/// <value><see langword="true"/> when the field was declared with <c>required</c>.</value>
	public bool IsRequired { get; }

	/// <summary>
	/// Gets a value indicating whether the field takes part in the join of a template set.
	/// </summary>
	/// <value><see langword="true"/> when the field was declared with <c>key</c>.</value>
	public bool IsKey { get; }

	/// <summary>
	/// Gets the text that is appended to a list when a rule matches but the group of the field took no part.
	/// </summary>
	/// <value>The text of the <c>placeholder</c> option, which may be empty; <see langword="null"/> unless one was declared.</value>
	public string? Placeholder { get; }

	/// <summary>
	/// Gets the type that the text captured by the field is converted to.
	/// </summary>
	/// <value>
	/// The type named by the <c>as</c> option of the field; <see cref="FieldType.Text"/> for a field without one and for every field
	/// of a format version 1 template.
	/// </value>
	public FieldType Type { get; }

	/// <summary>
	/// Gets the text that a record holds for the field when its cell stayed empty.
	/// </summary>
	/// <value>
	/// The text of the <c>default</c> option of a template of format version 3, which may be empty and then changes nothing;
	/// <see langword="null"/> when none was declared.
	/// </value>
	public string? Default { get; }

	/// <summary>
	/// Gets the 1-based line of the template that declares the field, for a finding about the field.
	/// </summary>
	internal int NameLine { get; }

	/// <summary>
	/// Gets the 1-based column of the name of the field in its line.
	/// </summary>
	internal int NameColumn { get; }
}
