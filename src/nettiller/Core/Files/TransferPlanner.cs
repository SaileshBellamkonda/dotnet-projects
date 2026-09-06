// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Decides what a transfer does with the destination once its state is known.
/// </summary>
/// <remarks>
/// <para>
/// The decision is pure: it reads four flags and touches nothing. Three rules settle it. A destination that is missing is always written. A destination that exists, with verification on and the same digest as the
/// source, is kept as it is, whatever the overwrite flag says. In every other case the overwrite flag decides between writing and refusing, and with verification off the digest result is ignored.
/// </para>
/// </remarks>
internal static class TransferPlanner
{
	/// <summary>Tells whether the digest of an existing destination has to be read, which is only worth its cost when the answer can change the decision.</summary>
	/// <param name="destinationExists">Whether the destination exists.</param>
	/// <param name="verifyHash">Whether the transfer verifies content by digest.</param>
	/// <returns><see langword="true"/> when the destination exists and verification is on.</returns>
	internal static bool NeedsExistingHashComparison(bool destinationExists, bool verifyHash) => destinationExists && verifyHash;

	/// <summary>Decides what to do with the destination.</summary>
	/// <param name="destinationExists">Whether the destination exists.</param>
	/// <param name="overwrite">Whether the request allows an existing destination to be replaced.</param>
	/// <param name="verifyHash">Whether the transfer verifies content by digest.</param>
	/// <param name="existingMatchesSource">Whether the digest of the existing destination equals the digest of the source, or <see langword="null"/> when it was not compared.</param>
	/// <returns>The decision.</returns>
	internal static TransferDecision Decide(bool destinationExists, bool overwrite, bool verifyHash, bool? existingMatchesSource)
	{
		if (!destinationExists)
		{
			return TransferDecision.Transfer;
		}

		if (verifyHash && existingMatchesSource is true)
		{
			return TransferDecision.SkipVerified;
		}

		return overwrite ? TransferDecision.Transfer : TransferDecision.RefuseExisting;
	}
}
