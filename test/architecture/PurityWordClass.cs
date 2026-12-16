// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The kind of a word in the purity vocabulary.
/// </summary>
internal enum PurityWordClass
{
	/// <summary>
	/// The name of a device vendor, an operating system or a platform family.
	/// </summary>
	Vendor = 0,

	/// <summary>
	/// The name of a wire or management protocol.
	/// </summary>
	Protocol = 1,
}
