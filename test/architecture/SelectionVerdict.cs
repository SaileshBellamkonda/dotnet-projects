// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>What a filter does to a test class.</summary>
internal enum SelectionVerdict
{
	/// <summary>The filter leaves the class out.</summary>
	NotSelected,

	/// <summary>The filter runs the class.</summary>
	Selected,

	/// <summary>The rule cannot tell: the filter holds an option or a value it does not evaluate.</summary>
	Unjudgeable,
}
