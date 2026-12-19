// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that the message type letter is mapped without looking at the text.
	/// </summary>
	/// <param name="letter">The letter that SAP GUI reports.</param>
	/// <param name="expected">The expected message type.</param>
	[Theory]
	[InlineData("S", SapGuiMessageType.Success)]
	[InlineData("W", SapGuiMessageType.Warning)]
	[InlineData("E", SapGuiMessageType.Error)]
	[InlineData("I", SapGuiMessageType.Information)]
	[InlineData("A", SapGuiMessageType.Abort)]
	[InlineData(" e ", SapGuiMessageType.Error)]
	[InlineData("", SapGuiMessageType.None)]
	[InlineData("?", SapGuiMessageType.None)]
	public void StatusBar_MapsTheMessageType(string letter, SapGuiMessageType expected)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/sbar", NewStatusBar(letter, "text"));

		// Act
		SapGuiStatusMessage status = harness.Session.StatusBar;

		// Assert
		Assert.Equal(expected, status.Type);
	}

	/// <summary>
	/// Verifies that every field of the status bar is read, that blank trailing parameters are dropped, and that the status bar object is released.
	/// </summary>
	[Fact]
	public void StatusBar_ReadsEveryFieldAndDropsBlankTrailingParameters()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode bar = harness.Add("wnd[0]/sbar", NewStatusBar("E", "Material 4711 is locked", "M3", "305", popup: true, parameters: ["4711", "", "BOB", ""]));

		// Act
		SapGuiStatusMessage status = harness.Session.StatusBar;

		// Assert
		Assert.Equal("Material 4711 is locked", status.Text);
		Assert.Equal("M3", status.MessageId);
		Assert.Equal("305", status.MessageNumber);
		Assert.Equal(["4711", string.Empty, "BOB"], status.Parameters);
		Assert.True(status.IsPopup);
		Assert.True(status.IsError);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(bar));
	}

	/// <summary>
	/// Verifies that a status bar that has fewer parameters than the four that are probed stops at the first read that fails.
	/// </summary>
	[Fact]
	public void StatusBar_FewerParametersThanProbed_StopsAtTheFailingRead()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/sbar", NewStatusBar("S", "saved", parameters: ["one", "two"]));

		// Act
		SapGuiStatusMessage status = harness.Session.StatusBar;

		// Assert
		Assert.Equal(["one", "two"], status.Parameters);
	}

	/// <summary>
	/// Verifies that a screen without a status bar reads as an empty message.
	/// </summary>
	[Fact]
	public void StatusBar_NoStatusBar_ReturnsAnEmptyMessage()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiStatusMessage status = harness.Session.StatusBar;

		// Assert
		Assert.Equal(SapGuiMessageType.None, status.Type);
		Assert.Equal(string.Empty, status.Text);
		Assert.Empty(status.Parameters);
		Assert.False(status.IsError);
	}

	/// <summary>
	/// Verifies that an error or abort message raises an exception that carries the message, and that other messages do not.
	/// </summary>
	/// <param name="letter">The message type letter.</param>
	/// <param name="throws">Whether an exception is expected.</param>
	[Theory]
	[InlineData("E", true)]
	[InlineData("A", true)]
	[InlineData("W", false)]
	[InlineData("S", false)]
	[InlineData("", false)]
	public void ThrowIfStatusError_RaisesOnlyForErrorAndAbort(string letter, bool throws)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/sbar", NewStatusBar(letter, "message text", "V1", "311"));

		// Act
		Exception? failure = Record.Exception(harness.Session.ThrowIfStatusError);

		// Assert
		Assert.Equal(throws, failure is not null);
		if (failure is SapGuiStatusMessageException exception)
		{
			Assert.Equal("message text", exception.StatusMessage!.Text);
			Assert.Contains("V1 311", exception.Message, StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies that the session information is read and that the information object is released.
	/// </summary>
	[Fact]
	public void Info_ReadsTheSessionInformationAndReleasesTheInfoObject()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode info = new FakeComNode("info")
			.WithValue("SystemName", "S4H")
			.WithValue("Client", "100")
			.WithValue("User", "BOB")
			.WithValue("Language", "EN")
			.WithValue("Transaction", "SE16N")
			.WithValue("Program", "SAPLSE16N")
			.WithValue("ScreenNumber", 100)
			.WithValue("SessionNumber", (short)2);
		harness.Node.WithValue("Info", info);

		// Act
		SapGuiSessionInfo result = harness.Session.Info;

		// Assert
		Assert.Equal("S4H", result.SystemName);
		Assert.Equal("BOB", result.User);
		Assert.Equal("SE16N", result.Transaction);
		Assert.Equal(2, result.SessionNumber);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(info));
	}

	/// <summary>
	/// Verifies that the object tree is requested for the main window by default and for a given ID on request.
	/// </summary>
	[Fact]
	public void GetObjectTree_DefaultsToTheMainWindow()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Node.WithMethod("GetObjectTree", args => $"tree of {args[0]}");

		// Act & Assert
		Assert.Equal("tree of wnd[0]", harness.Session.GetObjectTree());
		Assert.Equal("tree of wnd[1]", harness.Session.GetObjectTree("wnd[1]"));
	}
}
