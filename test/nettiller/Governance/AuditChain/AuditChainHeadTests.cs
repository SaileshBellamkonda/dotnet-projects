// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Governance.AuditChain.ChainFixtures;

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// Tests of <see cref="AuditChainHead"/>: the head of a chain that a host keeps outside the file to anchor it, or hands to the verb to continue a chain: the genesis, the checks of a head that is made by hand, and equality.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuditChainHeadTests
{
	private const string SOME_HASH = "ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e2";

	/// <summary>
	/// Verifies that the genesis is a chain with no record and the hash that the first record follows: 64 zeros.
	/// </summary>
	[Fact]
	public void Genesis_IsAChainOfNoRecordsWithTheHashOf64Zeros()
	{
		// Arrange
		AuditChainHead genesis = AuditChainHead.Genesis;

		// Act
		AuditChainHead made = new(0, GENESIS);

		// Assert
		Assert.Equal(0, genesis.Count);
		Assert.Equal(GENESIS, genesis.Hash);
		Assert.Equal(made, genesis);
	}

	/// <summary>
	/// Verifies that a head with records is made from its count and its hash, and that two heads of the same count and hash are equal.
	/// </summary>
	[Fact]
	public void Constructor_WithACountAndAHash_KeepsBoth()
	{
		// Arrange
		AuditChainHead head = new(5, SOME_HASH);

		// Act
		AuditChainHead same = new(5, SOME_HASH);
		AuditChainHead other = new(6, SOME_HASH);

		// Assert
		Assert.Equal(5, head.Count);
		Assert.Equal(SOME_HASH, head.Hash);
		Assert.Equal(head, same);
		Assert.NotEqual(head, other);
	}

	/// <summary>
	/// Verifies that a head of long.MaxValue records is made: the count has no upper limit but the type's.
	/// </summary>
	[Fact]
	public void Constructor_WithTheLargestCount_IsMade()
	{
		// Arrange
		AuditChainHead head = new(long.MaxValue, SOME_HASH);

		// Act
		long count = head.Count;

		// Assert
		Assert.Equal(9223372036854775807L, count);
	}

	/// <summary>
	/// Verifies that a head is refused when its hash is not 64 characters of lowercase hexadecimal digits, with the name of the parameter and a message that does not show the value.
	/// </summary>
	/// <param name="hash">A text that is not a hash.</param>
	[Theory]
	[InlineData("")]
	[InlineData("abc")]
	[InlineData("ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e")]
	[InlineData("ab55fdc263cfcf9526c04e3d246f6f15bf2e94346fe155a475d81f7bb4bb34e27")]
	[InlineData("AB55FDC263CFCF9526C04E3D246F6F15BF2E94346FE155A475D81F7BB4BB34E2")]
	[InlineData("g12b5f2303459edf2100d7417bc18b8a42f1b7734f991f8dde1f9a5b447598b7")]
	[InlineData(" 12b5f2303459edf2100d7417bc18b8a42f1b7734f991f8dde1f9a5b447598b7")]
	public void Constructor_WithAHashThatIsNotLowercaseHexOf64Characters_Throws(string hash)
	{
		// Arrange
		Func<AuditChainHead> make = () => new AuditChainHead(1, hash);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(make);

		// Assert
		Assert.Equal("hash", failure.ParamName);
		Assert.Equal("The hash must be 64 lowercase hexadecimal digits. (Parameter 'hash')", failure.Message);
	}

	/// <summary>
	/// Verifies that a missing hash is refused as a missing argument.
	/// </summary>
	[Fact]
	public void Constructor_WithoutAHash_Throws()
	{
		// Arrange
		string? hash = null;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => new AuditChainHead(1, hash!));

		// Assert
		Assert.Equal("hash", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a negative count is refused.
	/// </summary>
	/// <param name="count">A count below zero.</param>
	[Theory]
	[InlineData(-1)]
	[InlineData(long.MinValue)]
	public void Constructor_WithANegativeCount_Throws(long count)
	{
		// Arrange
		Func<AuditChainHead> make = () => new AuditChainHead(count, SOME_HASH);

		// Act
		ArgumentOutOfRangeException failure = Assert.Throws<ArgumentOutOfRangeException>(make);

		// Assert
		Assert.Equal("count", failure.ParamName);
	}

	/// <summary>
	/// Verifies that a chain of no records has the hash of the genesis and no other: a head with count 0 and another hash is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithNoRecordsAndAHashThatIsNotTheGenesis_Throws()
	{
		// Arrange
		Func<AuditChainHead> make = () => new AuditChainHead(0, SOME_HASH);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(make);

		// Assert
		Assert.Equal("hash", failure.ParamName);
		Assert.Equal("A chain of no records has the hash of the genesis. (Parameter 'hash')", failure.Message);
	}
}
