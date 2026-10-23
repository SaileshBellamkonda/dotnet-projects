// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="ReasonCodeList"/>: the read-only, validated, value-compared list of reason codes that the approval types hold.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReasonCodeListTests
{
	/// <summary>
	/// Verifies that the default list and <see cref="ReasonCodeList.Empty"/> are empty.
	/// </summary>
	[Fact]
	public void DefaultAndEmpty_AreEmpty()
	{
		// Act
		ReasonCodeList fromDefault = default;

		// Assert
		Assert.Empty(fromDefault.Items);
		Assert.Empty(ReasonCodeList.Empty.Items);
		Assert.Equal(fromDefault, ReasonCodeList.Empty);
	}

	/// <summary>
	/// Verifies that a list is a copy of what it was made from, without a repeated code and in the order of the first appearance, so that a caller that changes its own list afterwards changes nothing.
	/// </summary>
	[Fact]
	public void Of_CopiesTheCodes_WithoutRepeats_InOrder()
	{
		// Arrange
		List<string> source = ["b.two", "a.one", "b.two"];

		// Act
		ReasonCodeList list = ReasonCodeList.Of(source);
		source.Add("c.three");
		source[0] = "z.changed";

		// Assert
		Assert.Equal(["b.two", "a.one"], list.Items);
	}

	/// <summary>
	/// Verifies that the list a caller reads cannot be written to, neither as an array nor as a list nor as a collection.
	/// </summary>
	[Fact]
	public void Items_AreReadOnly_ForACallerThatCastsThem()
	{
		// Arrange
		ReasonCodeList list = ReasonCodeList.Of(["a.one"]);

		// Assert
		Assert.False(list.Items is string[] or List<string>);
		Assert.True(((ICollection<string>)list.Items).IsReadOnly);
	}

	/// <summary>
	/// Verifies that a null list, a null code and a code outside the grammar are refused, and that the message does not repeat the code.
	/// </summary>
	[Fact]
	public void Of_RefusesNullAndCodesOutsideTheGrammar_WithoutRepeatingTheCode()
	{
		// Act
		ArgumentException invalid = Assert.Throws<ArgumentException>(static () => ReasonCodeList.Of(["a.one", "Not A Code 4711"]));

		// Assert
		_ = Assert.Throws<ArgumentNullException>(static () => ReasonCodeList.Of(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => ReasonCodeList.Of(["a.one", null!]));
		Assert.DoesNotContain("4711", invalid.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that two lists are equal when they hold the same codes in the same order, whatever their instances, and that a different code, a different order, a different length and an empty list each make them unequal.
	/// </summary>
	[Fact]
	public void Equals_ComparesTheCodesInOrderAsValues()
	{
		// Arrange
		ReasonCodeList first = ReasonCodeList.Of(["a.one", "b.two"]);
		ReasonCodeList same = ReasonCodeList.Of(["a.one", "b.two"]);

		// Assert
		Assert.Equal(first, same);
		Assert.True(first.Equals((object)same));
		Assert.True(first == same);
		Assert.False(first != same);
		Assert.True(first != ReasonCodeList.Of(["a.one"]));
		Assert.False(first == ReasonCodeList.Empty);
		Assert.Equal(first.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(first, ReasonCodeList.Of(["a.one", "b.three"]));
		Assert.NotEqual(first, ReasonCodeList.Of(["b.two", "a.one"]));
		Assert.NotEqual(first, ReasonCodeList.Of(["a.one"]));
		Assert.NotEqual(first, ReasonCodeList.Of(["a.one", "b.two", "c.three"]));
		Assert.NotEqual(first, ReasonCodeList.Empty);
		Assert.False(first.Equals("a.one"));
		Assert.False(first.Equals((object?)null));
		Assert.Equal(ReasonCodeList.Empty.GetHashCode(), default(ReasonCodeList).GetHashCode());
	}
}
