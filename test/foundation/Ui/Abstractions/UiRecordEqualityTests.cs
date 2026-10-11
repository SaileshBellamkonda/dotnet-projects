// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Covers what equality means for the records a module is described by: scalar members compare by value, list members by
/// reference.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UiRecordEqualityTests
{
	[Fact]
	public void CommandsWithListsOfEqualContent_AreNotEqual()
	{
		UiCommand first = new("New report", "reports/new") { Keywords = new List<string> { "create" } };
		UiCommand second = new("New report", "reports/new") { Keywords = new List<string> { "create" } };

		Assert.False(first.Equals(second));
	}

	[Fact]
	public void CommandsWithTheSameListInstance_AreEqual()
	{
		IReadOnlyList<string> keywords = ["create"];
		UiCommand first = new("New report", "reports/new") { Keywords = keywords };
		UiCommand second = new("New report", "reports/new") { Keywords = keywords };

		Assert.True(first.Equals(second));
	}

	[Fact]
	public void NavigationEntriesWithEqualValues_AreEqual()
	{
		UiNavItem first = new("Reports", "reports") { GroupId = "insights", Order = 1, RequiredPermission = "reports.read" };
		UiNavItem second = new("Reports", "reports") { GroupId = "insights", Order = 1, RequiredPermission = "reports.read" };

		Assert.True(first.Equals(second));
	}
}
