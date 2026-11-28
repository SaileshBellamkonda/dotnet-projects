// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.Test.Models;

/// <summary>
/// Flags for controlling DTFx test activity behavior.
/// </summary>
[Flags]
internal enum TestFlags
{
	/// <summary>Default test behavior.</summary>
	None = 0,

	/// <summary>Skip content processing.</summary>
	SkipContent = 1 << 1,

	/// <summary>Return content on error.</summary>
	OnErrorReturnContent = 1 << 2,

	/// <summary>Raise exception on error.</summary>
	OnErrorRaiseException = 1 << 3,
}
