// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The kinds of regular-expression text that the importer translates; they differ in how <c>$</c> and braces are read.
/// </summary>
internal enum LegacyPatternMode
{
	/// <summary>
	/// The pattern of a rule line: <c>$$</c> and <c>${NAME}</c> are substituted and a brace that touches another brace or
	/// a reference is escaped.
	/// </summary>
	Rule = 0,

	/// <summary>
	/// A value body or the suffix after it: no substitution, a brace that touches another brace is escaped.
	/// </summary>
	Value = 1,

	/// <summary>
	/// A platform or command pattern of the index: no substitution and no brace escape.
	/// </summary>
	Index = 2,
}
