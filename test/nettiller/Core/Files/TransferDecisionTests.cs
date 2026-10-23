// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Table tests of <see cref="TransferPlanner"/>, the decision of what to do with a destination that exists.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransferDecisionTests
{
	/// <summary>
	/// Verifies every combination of destination state, overwrite, verification and hash comparison: twenty-four rows. Three rules decide them. A destination that is missing is always transferred, whatever
	/// the other inputs say. An existing destination whose digest equals the digest of the source, with verification on, is kept as verified, whatever the overwrite flag says. In every other case the overwrite
	/// flag decides: a transfer when it is allowed and a refusal when it is not, and with verification off the digest result is ignored.
	/// </summary>
	[Theory]
	[InlineData(false, false, false, null, "Transfer")] // missing destination
	[InlineData(false, false, true, null, "Transfer")] // missing destination
	[InlineData(false, true, false, null, "Transfer")] // missing destination
	[InlineData(false, true, true, null, "Transfer")] // missing destination
	[InlineData(false, false, false, true, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, false, false, false, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, false, true, true, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, false, true, false, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, true, false, true, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, true, false, false, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, true, true, true, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(false, true, true, false, "Transfer")] // missing destination, a digest result that cannot exist is ignored
	[InlineData(true, false, false, null, "RefuseExisting")] // existing, verification off, the overwrite flag decides
	[InlineData(true, true, false, null, "Transfer")] // existing, verification off, the overwrite flag decides
	[InlineData(true, false, false, true, "RefuseExisting")] // existing, verification off, the digest result is ignored
	[InlineData(true, true, false, true, "Transfer")] // existing, verification off, the digest result is ignored
	[InlineData(true, false, false, false, "RefuseExisting")] // existing, verification off, the digest result is ignored
	[InlineData(true, true, false, false, "Transfer")] // existing, verification off, the digest result is ignored
	[InlineData(true, false, true, true, "SkipVerified")] // existing, identical, kept whatever the overwrite flag says
	[InlineData(true, true, true, true, "SkipVerified")] // existing, identical, kept whatever the overwrite flag says
	[InlineData(true, false, true, false, "RefuseExisting")] // existing, different, the overwrite flag decides
	[InlineData(true, true, true, false, "Transfer")] // existing, different, the overwrite flag decides
	[InlineData(true, false, true, null, "RefuseExisting")] // existing, digest unknown, the overwrite flag decides
	[InlineData(true, true, true, null, "Transfer")] // existing, digest unknown, the overwrite flag decides
	public void Decide_WithDestinationState_ReturnsTheDecision(bool exists, bool overwrite, bool verify, bool? matches, string expected)
	{
		// Arrange and Act
		TransferDecision decision = TransferPlanner.Decide(exists, overwrite, verify, matches);

		// Assert
		Assert.Equal(Enum.Parse<TransferDecision>(expected), decision);
	}

	/// <summary>
	/// Verifies that a matching hash is ignored when verification is off: a caller that did not ask for verification never gets a skip on a hash.
	/// </summary>
	[Theory]
	[InlineData(false, "RefuseExisting")]
	[InlineData(true, "Transfer")]
	public void Decide_WithVerificationOff_IgnoresAnyHashComparison(bool overwrite, string expected)
	{
		// Arrange and Act
		TransferDecision decision = TransferPlanner.Decide(destinationExists: true, overwrite, verifyHash: false, existingMatchesSource: true);

		// Assert
		Assert.Equal(Enum.Parse<TransferDecision>(expected), decision);
	}

	/// <summary>
	/// Verifies that the expensive hash of an existing destination is requested only when it can change the decision.
	/// </summary>
	[Theory]
	[InlineData(true, true, true)]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, false)]
	public void NeedsExistingHashComparison_WithState_OnlyWhenTheDestinationExistsAndVerificationIsOn(bool exists, bool verify, bool expected)
	{
		// Arrange and Act
		bool needed = TransferPlanner.NeedsExistingHashComparison(exists, verify);

		// Assert
		Assert.Equal(expected, needed);
	}

	/// <summary>
	/// Verifies that two digests match regardless of letter case and that an empty digest never matches, not even another empty one.
	/// </summary>
	[Theory]
	[InlineData("ABCDEF0123", "abcdef0123", true)]
	[InlineData("abcdef0123", "ABCDEF0123", true)]
	[InlineData("ABCDEF0123", "ABCDEF0124", false)]
	[InlineData("", "", false)]
	[InlineData(null, null, false)]
	[InlineData("ABCDEF0123", null, false)]
	[InlineData(null, "ABCDEF0123", false)]
	public void CompareHash_WithDigests_IgnoresCaseAndNeverMatchesEmpty(string? local, string? remote, bool expected)
	{
		// Arrange and Act
		bool matches = FileTransferService.CompareHash(local, remote);

		// Assert
		Assert.Equal(expected, matches);
	}

	/// <summary>
	/// Verifies that the free space must be strictly greater than the size of the file.
	/// </summary>
	[Theory]
	[InlineData(100, 99, true)]
	[InlineData(100, 100, false)]
	[InlineData(99, 100, false)]
	[InlineData(1, 0, true)]
	public void IsSpaceSufficient_WithFreeAndRequiredBytes_RequiresStrictlyMoreFreeSpace(long free, long required, bool expected)
	{
		// Arrange and Act
		bool sufficient = FileTransferService.IsSpaceSufficient(free, required);

		// Assert
		Assert.Equal(expected, sufficient);
	}
}
