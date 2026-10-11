// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers the header item a module declares: what it holds, what makes two equal, and that a module has none until it says so.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiHeaderItemTests
{
	[Fact]
	public void TheItem_HoldsItsTypeAndItsOrder()
	{
		UiHeaderItem item = new(typeof(string), 3);

		Assert.Equal(typeof(string), item.Component);
		Assert.Equal(3, item.Order);
	}

	[Fact]
	public void TheItem_IsAnyTypeToTheContract_ItRefusesNothingAboutIt()
	{
		Assert.Equal(typeof(IDisposable), new UiHeaderItem(typeof(IDisposable), 0).Component);
	}

	[Fact]
	public void ItemsWithTheSameTypeAndOrder_AreEqual_AndOthersAreNot()
	{
		UiHeaderItem item = new(typeof(string), 1);

		Assert.Equal(item, new UiHeaderItem(typeof(string), 1));
		Assert.NotEqual(item, new UiHeaderItem(typeof(string), 2));
		Assert.NotEqual(item, new UiHeaderItem(typeof(int), 1));
	}

	[Fact]
	public void ANullType_IsRefused()
		=> Assert.Throws<ArgumentNullException>(() => new UiHeaderItem(null!, 0));

	[Fact]
	public void AModule_HasNoHeaderItemsUntilItDeclaresSome()
	{
		UiModule module = new("sample", typeof(UiHeaderItemTests).Assembly);
		UiHeaderItem item = new(typeof(string), 0);

		Assert.Empty(module.HeaderItems);
		Assert.Equal([item], new UiModule("other", typeof(UiHeaderItemTests).Assembly) { HeaderItems = [item] }.HeaderItems);
	}
}
