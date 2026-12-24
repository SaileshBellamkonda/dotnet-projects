// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of <see cref="InventoryFieldRules"/>: which text of a server is taken into an entry, and how many attributes of a device are kept.
/// </summary>
/// <remarks>
/// The limits are those of the inventory file of <c>NetTiller.Core</c> (1024 characters a field), its rule against control characters and line separators in identifying fields, and a cap of 64 attributes above which the
/// others are dropped.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryFieldRulesTests
{
	private static KeyValuePair<string, string> Attribute(int number) => new($"custom.{number}", $"value {number}");

	/// <summary>
	/// Verifies that ordinary text, an empty text and a text of exactly the longest length are accepted.
	/// </summary>
	/// <param name="value">The text.</param>
	[Theory]
	[InlineData("sw-a")]
	[InlineData("Rack 12, row B")]
	[InlineData("Z\u00fcrich")]
	[InlineData("")]
	public void IsValidText_OfOrdinaryText_IsTrue(string value) => Assert.True(InventoryFieldRules.IsValidText(value));

	/// <summary>
	/// Verifies the edge of the length limit.
	/// </summary>
	[Fact]
	public void IsValidText_AtTheLengthLimit_AcceptsTheLimitAndRefusesOneMore()
	{
		// Act
		bool atLimit = InventoryFieldRules.IsValidText(new string('a', 1024));
		bool overLimit = InventoryFieldRules.IsValidText(new string('a', 1025));

		// Assert
		Assert.True(atLimit);
		Assert.False(overLimit);
	}

	/// <summary>
	/// Verifies that no text, and a text with a control character or a line or paragraph separator, is refused.
	/// </summary>
	/// <param name="value">The text.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("a\nb")]
	[InlineData("a\rb")]
	[InlineData("a\tb")]
	[InlineData("a\u0000b")]
	[InlineData("a\u007fb")]
	[InlineData("a\u0085b")]
	[InlineData("a\u2028b")]
	[InlineData("a\u2029b")]
	public void IsValidText_OfNoTextOrAForbiddenCharacter_IsFalse(string? value) => Assert.False(InventoryFieldRules.IsValidText(value));

	/// <summary>
	/// Verifies that attributes within the cap are all kept and that names are compared exactly, as <see cref="DeviceInventoryEntry.Attributes"/> compares them.
	/// </summary>
	[Fact]
	public void LimitAttributes_WithinTheCap_KeepsThemAll()
	{
		// Act
		IReadOnlyDictionary<string, string> kept = InventoryFieldRules.LimitAttributes([new("site", "lower"), new("Site", "upper")]);

		// Assert
		Assert.Equal(2, kept.Count);
		Assert.Equal("lower", kept["site"]);
		Assert.Equal("upper", kept["Site"]);
	}

	/// <summary>
	/// Verifies that above the cap the first attributes are kept and the others are dropped without a failure.
	/// </summary>
	[Fact]
	public void LimitAttributes_AboveTheCap_KeepsTheFirstOnes()
	{
		// Act
		IReadOnlyDictionary<string, string> kept = InventoryFieldRules.LimitAttributes(Enumerable.Range(0, 70).Select(Attribute));

		// Assert
		Assert.Equal(64, kept.Count);
		Assert.All(Enumerable.Range(0, 64), number => Assert.True(kept.ContainsKey($"custom.{number}")));
	}

	/// <summary>
	/// Verifies that the first of two attributes with one name counts and that the repeat does not use up the cap.
	/// </summary>
	[Fact]
	public void LimitAttributes_WithARepeatedName_KeepsTheFirstValueAndCountsItOnce()
	{
		// Arrange
		KeyValuePair<string, string>[] attributes = [Attribute(0), new("custom.0", "second"), .. Enumerable.Range(1, 63).Select(Attribute)];

		// Act
		IReadOnlyDictionary<string, string> kept = InventoryFieldRules.LimitAttributes(attributes);

		// Assert
		Assert.Equal(64, kept.Count);
		Assert.Equal("value 0", kept["custom.0"]);
		Assert.True(kept.ContainsKey("custom.63"));
	}

	/// <summary>
	/// Verifies that reading stops at the cap, so a source cannot be made to hold an endless list of attributes.
	/// </summary>
	[Fact]
	public void LimitAttributes_OfAnEndlessList_StopsAtTheCap()
	{
		// Arrange
		static IEnumerable<KeyValuePair<string, string>> Endless()
		{
			for (int number = 0; ; number++)
			{
				yield return Attribute(number);
			}
		}

		// Act
		IReadOnlyDictionary<string, string> kept = InventoryFieldRules.LimitAttributes(Endless());

		// Assert
		Assert.Equal(64, kept.Count);
	}

	/// <summary>
	/// Verifies that no list is refused.
	/// </summary>
	[Fact]
	public void LimitAttributes_OfNull_Throws() => Assert.Throws<ArgumentNullException>("attributes", () => InventoryFieldRules.LimitAttributes(null!));
}
