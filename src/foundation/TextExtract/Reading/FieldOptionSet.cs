// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// The options recorded while the tail of a field line is scanned.
/// </summary>
/// <remarks>
/// Each option is remembered by the column at which it was recorded, so that the combination checks can report at it;
/// the column <c>0</c> means that the option was not recorded. Only a recorded option can be repeated.
/// </remarks>
internal sealed class FieldOptionSet
{
	/// <summary>The column of the recorded <c>carry</c>, or <c>0</c>.</summary>
	internal int CarryColumn;

	/// <summary>The column of the recorded <c>backfill</c>, or <c>0</c>.</summary>
	internal int BackfillColumn;

	/// <summary>The column of the recorded <c>collect</c>, or <c>0</c>.</summary>
	internal int CollectColumn;

	/// <summary>The column of the recorded <c>required</c>, or <c>0</c>.</summary>
	internal int RequiredColumn;

	/// <summary>The column of the recorded <c>key</c>, or <c>0</c>.</summary>
	internal int KeyColumn;

	/// <summary>The column of the recorded <c>placeholder</c>, or <c>0</c>.</summary>
	internal int PlaceholderColumn;

	/// <summary>The column of the recorded <c>as</c> option, or <c>0</c>.</summary>
	internal int AsColumn;

	/// <summary>The column of the recorded <c>default</c>, or <c>0</c>.</summary>
	internal int DefaultColumn;

	/// <summary>The column of the string of the recorded <c>default</c>, or <c>0</c>.</summary>
	internal int DefaultTextColumn;

	/// <summary>
	/// Gets or sets the text of the recorded <c>placeholder</c> option.
	/// </summary>
	internal string? Placeholder { get; set; }

	/// <summary>
	/// Gets or sets the text of the recorded <c>default</c> option.
	/// </summary>
	internal string? Default { get; set; }

	/// <summary>
	/// Gets or sets the type that the recorded <c>as</c> option names.
	/// </summary>
	/// <value>The type, or <see cref="FieldType.Text"/> when no <c>as</c> option was recorded.</value>
	internal FieldType Type { get; set; }
}
