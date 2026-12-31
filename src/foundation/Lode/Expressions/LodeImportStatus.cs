// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions;

/// <summary>
/// What a resolver did with a reference.
/// </summary>
public enum LodeImportStatus
{
	/// <summary>The document was loaded.</summary>
	Loaded = 0,

	/// <summary>The reference is allowed and there is no document to load.</summary>
	NotFound = 1,

	/// <summary>The reference is outside the allow-list.</summary>
	Blocked = 2,
}
