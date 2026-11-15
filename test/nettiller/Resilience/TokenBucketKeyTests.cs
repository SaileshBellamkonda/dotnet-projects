// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of the key of a bucket: two keys are the same key when they name the same credential domain (compared exactly), the same site and the same device (compared without regard to case), and they hash alike when they are equal.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketKeyTests
{
	/// <summary>
	/// Verifies that keys that differ only in the case of the site and of the device are equal and hash alike, and that a key with no site and no domain equals another one.
	/// </summary>
	[Fact]
	public void Equals_ForKeysThatDifferOnlyInTheCaseOfSiteAndDevice_IsTrueAndTheHashCodesAgree()
	{
		// Arrange
		BucketKey first = new("lab", "AMS", "Edge-1.Example.Net");
		BucketKey second = new("lab", "ams", "edge-1.example.net");
		BucketKey bare = new(null, null, "edge-1");
		BucketKey sameBare = new(null, null, "EDGE-1");

		// Act and Assert
		Assert.True(first.Equals(second));
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
		Assert.True(bare.Equals(sameBare));
		Assert.Equal(bare.GetHashCode(), sameBare.GetHashCode());
	}

	/// <summary>
	/// Verifies that keys that differ in the credential domain (which is compared exactly, so a case is a difference), in the site or in the device are not equal.
	/// </summary>
	/// <param name="domain">The credential domain of the other key.</param>
	/// <param name="site">The site of the other key.</param>
	/// <param name="device">The device of the other key.</param>
	[Theory]
	[InlineData("LAB", "ams", "edge-1")]
	[InlineData(null, "ams", "edge-1")]
	[InlineData("lab", "lon", "edge-1")]
	[InlineData("lab", null, "edge-1")]
	[InlineData("lab", "ams", "edge-2")]
	public void Equals_ForKeysThatDifferInDomainSiteOrDevice_IsFalse(string? domain, string? site, string device)
	{
		// Arrange
		BucketKey key = new("lab", "ams", "edge-1");
		BucketKey other = new(domain, site, device);

		// Act
		bool equal = key.Equals(other);

		// Assert
		Assert.False(equal);
	}
}
