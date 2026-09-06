// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// One structured record produced from CLI output (for example one record of a template result).
/// </summary>
/// <param name="Values">Scalar values keyed by column name.</param>
/// <param name="ListValues">List values keyed by column name.</param>
/// <remarks>
/// <para>
/// An immutable record of two dictionaries and an optional third. <c>Values</c> holds the scalar columns and <c>ListValues</c> the columns that the template declares as lists (in the default
/// parser, a field that collects a list), both keyed by the column name that the parser reports. A parsed table is a list of these records, one per row,
/// in <see cref="ParseOutcome"/> and <see cref="CommandResult.Parsed"/>.
/// </para>
/// <para>
/// A parser that declares types for some columns also fills <see cref="TypedValues"/>. The captured text of a typed column stays in <c>Values</c>, so a consumer of strings loses nothing; the typed
/// form is an addition for the consumers that want numbers and flags, and the structured chain writes it into its documents.
/// </para>
/// </remarks>
public sealed record ParsedRecord(
	IReadOnlyDictionary<string, string> Values,
	IReadOnlyDictionary<string, IReadOnlyList<string>> ListValues)
{
	/// <summary>
	/// Gets the typed form of the typed columns of the record.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>.</exception>
	/// <value>
	/// One entry for each column that the parser declares with a type, under the same key as in <see cref="Values"/>; the empty dictionary, shared by all records that do not set it, for a record
	/// of a parser that declares no types. An entry is <see cref="ParsedValue.Absent"/> when the record has no typed value for the column.
	/// </value>
	/// <remarks>
	/// <para>
	/// A typed column is always a scalar column, so its key is always a key of <see cref="Values"/>, which keeps the captured text (the empty text for an empty cell). The structured chain walks
	/// <see cref="Values"/> only, so an entry whose key is not in <see cref="Values"/> is ignored. A scalar column without an entry is untyped. The dictionary is kept as it is given, as the
	/// other two dictionaries are; a parser must not change it after the record is made.
	/// </para>
	/// <para>
	/// The property is not part of the serialized form of a record: a record that is written as JSON has the two maps of text and nothing else, as it had before the property existed, because a serializer
	/// could write only the kind of each value and none of its content. The typed form is carried in memory to the structured chain.
	/// </para>
	/// </remarks>
	[JsonIgnore]
	public IReadOnlyDictionary<string, ParsedValue> TypedValues
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			field = value;
		}
	} = FrozenDictionary<string, ParsedValue>.Empty;
}
