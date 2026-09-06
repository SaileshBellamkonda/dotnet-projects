// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// What to do with a transfer once the state of the destination is known.
/// </summary>
internal enum TransferDecision
{
	/// <summary>Copy the file.</summary>
	Transfer = 0,

	/// <summary>Do not copy: the destination already holds the same content (verified by hash).</summary>
	SkipVerified = 1,

	/// <summary>Do not copy and fail: the destination exists, differs (or cannot be verified), and overwriting is not allowed.</summary>
	RefuseExisting = 2,
}
