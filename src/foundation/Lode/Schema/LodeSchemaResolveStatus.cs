// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Schema;

/// <summary>
/// What a schema resolver found.
/// </summary>
public enum LodeSchemaResolveStatus
{
	/// <summary>The schema was loaded.</summary>
	Loaded,

	/// <summary>There is nothing to load.</summary>
	NotFound,

	/// <summary>The policy of the resolver refuses the reference.</summary>
	Blocked,

	/// <summary>The schema is larger than the limit.</summary>
	TooLarge,
}
