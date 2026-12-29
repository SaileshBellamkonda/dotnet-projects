// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus;

/// <summary>
/// Whether an acknowledge token can still be used.
/// </summary>
public enum AcknowledgeTokenState
{
	/// <summary>The token was not used and is not expired.</summary>
	Unused,

	/// <summary>The token was used and is not expired.</summary>
	Used,

	/// <summary>The token is expired, whether or not it was used.</summary>
	Expired
}
