// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="DeviceLeaseClaim"/>: the problems that <see cref="DeviceLeaseClaim.Validate"/> reports, each with its fixed text, in the order of the members, all at once, and none for a valid claim.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceLeaseClaimTests
{
	private static DeviceLeaseClaim Claim(string key = "SW01.EXAMPLE:22") => new() { Key = key, Capacity = 1, Ttl = TimeSpan.FromSeconds(30) };

	/// <summary>
	/// Verifies that <see cref="DeviceLeaseClaim.Validate"/> reports every problem at once, in the order of the members and with fixed text, reports a key one character past the limit and accepts a key of exactly the limit,
	/// and reports none for a valid claim.
	/// </summary>
	[Fact]
	public void Validate_ReportsEveryProblemAtOnce_AndNoneForAValidClaim()
	{
		// Arrange
		DeviceLeaseClaim invalid = new() { Key = " ", Slots = 0, Capacity = 0, Ttl = TimeSpan.Zero };
		DeviceLeaseClaim tooLongKey = Claim(new string('k', 513));
		DeviceLeaseClaim longestKey = Claim(new string('k', 512));

		// Act
		IReadOnlyList<string> allProblems = invalid.Validate();

		// Assert
		Assert.Equal(["Key: must not be empty.", "Slots: must be at least 1.", "Capacity: must be at least 1.", "Ttl: must be positive."], allProblems);
		Assert.Equal(["Key: must be at most 512 characters."], tooLongKey.Validate());
		Assert.Empty(longestKey.Validate());
		Assert.Empty(Claim().Validate());
	}
}
