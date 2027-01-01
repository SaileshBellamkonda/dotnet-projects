// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// Tests of the equality of values that a program builds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NodeEqualityTests
{
	/// <summary>An Integer, a Number and a String never are equal.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-002")]
	public void Equals_ShouldNotMatchValuesOfDifferentKinds()
	{
		// Arrange
		LodeNode[] values = [new LodeInteger(1), new LodeNumber("1.0"), new LodeString("1"), new LodeNumber("1")];

		// Act
		int distinct = new HashSet<LodeNode>(values).Count;

		// Assert
		Assert.Equal(values.Length, distinct);
	}

	/// <summary>A trailing zero differs; the spelling of an exponent does not.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-003")]
	public void Equals_ShouldCompareNumbersByTheirNormalizedText()
	{
		// Act
		LodeNumber plain = new("19.9");
		LodeNumber padded = new("19.90");

		// Assert
		Assert.NotEqual(plain, padded);
		Assert.Equal(new LodeNumber("1E+3"), new LodeNumber("1e3"));
	}

	/// <summary>NaN equals NaN and <c>Z</c> equals <c>-00:00</c>; other offsets and unnormalized strings differ.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-004")]
	public void Equals_ShouldMatchNaNAndZeroOffsetsButNotOtherOffsetsOrStrings()
	{
		// Arrange
		DateTimeOffset instant = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

		// Act
		LodeTimestamp utc = new(instant);
		LodeTimestamp zulu = new(DateTimeOffset.Parse("2026-12-12T09:00:00Z", CultureInfo.InvariantCulture));
		LodeTimestamp unknownOffset = new(DateTimeOffset.Parse("2026-12-12T09:00:00-00:00", CultureInfo.InvariantCulture));
		LodeTimestamp shifted = new(instant.ToOffset(TimeSpan.FromHours(1)));

		// Assert
		Assert.Equal(new LodeFloat(double.NaN), new LodeFloat(double.NaN));
		Assert.Equal(zulu, unknownOffset);
		Assert.Equal(utc, unknownOffset);
		Assert.NotEqual(utc, shifted);
		Assert.NotEqual(new LodeString("\u00e9"), new LodeString("e\u0301"));
	}

	/// <summary>Maps with the same entries are equal; lists compare in order.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-005")]
	public void Equals_ShouldIgnoreTheOrderOfAMapAndKeepThatOfAList()
	{
		// Arrange
		LodeInteger one = new(1);
		LodeInteger two = new(2);

		// Act
		LodeMap forward = new([new("a", one), new("b", two)]);
		LodeMap backward = new([new("b", two), new("a", one)]);
		string[] keys = [.. backward.Entries.Select(entry => entry.Key)];

		// Assert
		Assert.Equal(forward, backward);
		Assert.Equal(forward.GetHashCode(), backward.GetHashCode());
		Assert.NotEqual(new LodeList([one, two]), new LodeList([two, one]));
		Assert.Equal(["b", "a"], keys);
	}

	/// <summary>Comparing and hashing do not use the call stack in proportion to the nesting.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-006")]
	public void GetHashCode_ShouldMatchEqualityOfDeeplyNestedValues()
	{
		// Arrange
		LodeNode first = Nested(100_000);
		LodeNode second = Nested(100_000);

		// Act
		bool equal = first.Equals(second);

		// Assert
		Assert.True(equal);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>Comparing values that share their parts takes work in proportion to the parts, not to the expanded tree.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-006")]
	public async Task Equals_ShouldCompareSharedPartsOnce()
	{
		// Arrange
		LodeNode first = Doubled(60);
		LodeNode second = Doubled(60);

		// Act
		bool equal = await Task.Run(() => first.Equals(second), TestContext.Current.CancellationToken)
			.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(equal);
	}

	/// <summary>No payload, a null payload and an empty map are three values.</summary>
	[Fact]
	[Trait("Case", "TC-MODEL-007")]
	public void Equals_ShouldTellAnAbsentPayloadFromANullPayload()
	{
		// Act
		LodeNode[] values = [new LodeTagged("t", null), new LodeTagged("t", new LodeNull()), new LodeTagged("t", new LodeMap([]))];

		// Assert
		Assert.Equal(values.Length, new HashSet<LodeNode>(values).Count);
		Assert.Equal(new LodeTagged("t", null), values[0]);
	}

	private static LodeNode Nested(int depth)
	{
		LodeNode node = new LodeNull();
		for (int level = 0; level < depth; level++)
		{
			node = new LodeList([node]);
		}

		return node;
	}

	// Each level holds the one below twice, so the expanded tree has 2 to the power of the depth leaves.
	private static LodeNode Doubled(int depth)
	{
		LodeNode node = new LodeNull();
		for (int level = 0; level < depth; level++)
		{
			node = new LodeList([node, node]);
		}

		return node;
	}
}
