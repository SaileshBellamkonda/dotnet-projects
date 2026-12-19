// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	private static FakeSessionHarness NewMessageHarness(string program)
	{
		FakeSessionHarness harness = new();
		harness.Node
			.WithValue("ActiveWindow", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow).WithValue("Text", "Information").WithValue("PopupDialogText", "Cannot start transaction"))
			.WithMethod("StartTransaction", _ => null)
			.WithMethod("SendCommand", _ => null)
			.WithGetter(
				"Info",
				_ => new FakeComNode("info")
					.WithValue("SystemName", "S4H")
					.WithValue("Client", "100")
					.WithValue("User", "USER")
					.WithValue("Language", "EN")
					.WithValue("Transaction", "VA01")
					.WithValue("Program", program)
					.WithValue("ScreenNumber", 10)
					.WithValue("SessionNumber", 1));
		return harness;
	}

	/// <summary>
	/// Verifies that a system message popup after a transaction or command raises an exception that carries its text.
	/// </summary>
	[Fact]
	public void StartTransactionAndSendCommand_SystemMessagePopup_Throw()
	{
		// Arrange
		using FakeSessionHarness harness = NewMessageHarness("SAPMSDYP");

		// Act & Assert
		SapGuiPopupException started = Assert.Throws<SapGuiPopupException>(() => harness.Session.StartTransaction("VA01"));
		Assert.Equal("Cannot start transaction", started.PopupMessage);
		Assert.Equal("Information", started.Title);
		Assert.Throws<SapGuiPopupException>(() => harness.Session.SendCommand("/nVA01"));
	}

	/// <summary>
	/// Verifies that a popup of the transaction itself is left to the caller.
	/// </summary>
	[Fact]
	public void StartTransaction_PopupOfTheTransaction_DoesNotThrow()
	{
		// Arrange
		using FakeSessionHarness harness = NewMessageHarness("SAPLSPO4");

		// Act
		harness.Session.StartTransaction("VA01");

		// Assert
		Assert.NotNull(harness.Session.GetPopup());
	}

	/// <summary>
	/// Verifies that a popup that does not allow F12 is cancelled by its Cancel button, else by its No button, and otherwise reports that it cannot be cancelled.
	/// </summary>
	/// <param name="buttonId">The only cancelling button of the popup, or an empty string for none.</param>
	[Theory]
	[InlineData("usr/btnSPOP-OPTION_CAN")]
	[InlineData("usr/btnSPOP-OPTION2")]
	[InlineData("")]
	public void Popup_Cancel_WithoutF12_PressesTheCancellingButton(string buttonId)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		int pressed = 0;
		FakeComNode button = FakeComNode.Component("wnd[1]/usr/btn", SapGuiComponentType.Button).WithMethod(
			"Press",
			_ =>
			{
				pressed++;
				return null;
			});
		harness.Node.WithValue(
			"ActiveWindow",
			FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow)
				.WithMethod("IsVKeyAllowed", _ => false)
				.WithMethod("FindById", args => (string)args[0]! == buttonId ? button : null));
		ISapGuiPopup popup = harness.Session.GetPopup()!;

		// Act
		Exception? failure = Record.Exception(popup.Cancel);

		// Assert
		Assert.Equal(string.IsNullOrEmpty(buttonId) ? 0 : 1, pressed);
		Assert.Equal(string.IsNullOrEmpty(buttonId), failure is SapGuiException);
	}
}
