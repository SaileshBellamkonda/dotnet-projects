// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Schema;

/// <summary>
/// The short texts of values and terms that messages name.
/// </summary>
internal static class MessageText
{
	/// <summary>Gets the text of a value: a scalar written out and cut off, the kind of any other.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The text.</returns>
	public static string Of(LodeNode value)
		=> value is LodeInteger integer && integer.Value.GetBitLength() > 256
			? "a large integer"
			: DiagnosticFactory.Clean(Evaluator.TextOf(value) ?? (value is LodeNull ? "null" : value.Kind.ToString()), 80);

	/// <summary>Gets the text of a range, bound or literal term.</summary>
	/// <param name="term">The term.</param>
	/// <returns>The text.</returns>
	public static string Range(TypeTerm term)
		// A range, bound or literal term has the values that its kind names.
		=> term.Kind switch
		{
			TermKind.Range => Of(term.Low!) + ".." + Of(term.High!),
			TermKind.Bound => term.Text + " " + Of(term.Low!),
			_ => Of(term.Low!),
		};

	/// <summary>Gets the text of a term.</summary>
	/// <param name="term">The term.</param>
	/// <returns>The text.</returns>
	public static string Term(TypeTerm term)
		=> term.Kind switch
		{
			TermKind.Literal or TermKind.Range or TermKind.Bound => Range(term),
			TermKind.Named => DiagnosticFactory.Clean(term.Text, 40),
			TermKind.Tag => "@" + DiagnosticFactory.Clean(term.Text, 40),
			TermKind.List => "list",
			TermKind.Map => "map",
			TermKind.Record => "record",
			TermKind.Pattern => "=~",
			_ => "len",
		};
}
