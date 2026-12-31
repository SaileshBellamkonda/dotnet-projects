// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// What a type term asks of a value.
/// </summary>
internal enum TermKind
{
	Literal,
	Range,
	Bound,
	Pattern,
	Length,
	Named,
	List,
	Map,
	Tag,
	Record,
}
