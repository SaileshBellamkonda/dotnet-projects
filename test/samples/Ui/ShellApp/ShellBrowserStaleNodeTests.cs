// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Which unknown error of the driver <see cref="ShellBrowser"/> treats as a stale element, without a browser.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellBrowserStaleNodeTests
{
	[Theory]
	[InlineData("unknown error: unknown error: Node with given id does not belong to the document\n  (Session info: chrome=143.0.0.0)", true)]
	[InlineData("unknown error: Cannot find context with specified id\n  (Session info: chrome=143.0.0.0)", false)]
	[InlineData("unknown error: an unrelated failure", false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IsNodeOfAnotherDocument_ForTheMessageOfAnUnknownError_SaysWhetherTheDocumentWasReplacedUnderTheRead(string message, bool expected)
	{
		UnknownErrorException exception = new(message);

		bool actual = ShellBrowser.IsNodeOfAnotherDocument(exception);

		Assert.Equal(expected, actual);
	}
}
