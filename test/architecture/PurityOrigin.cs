// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// Where a vocabulary word was found.
/// </summary>
internal enum PurityOrigin
{
	/// <summary>
	/// A declaration identifier.
	/// </summary>
	Declaration = 0,

	/// <summary>
	/// A string literal.
	/// </summary>
	Literal = 1,
}
