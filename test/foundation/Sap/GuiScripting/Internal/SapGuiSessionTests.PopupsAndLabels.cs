// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that a modal or message window is returned as a popup and that a main window or the lack of a window is not.
	/// </summary>
	[Fact]
	public void GetPopup_ReturnsAPopupOnlyForAModalOrMessageWindow()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode modal = FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow);
		FakeComNode main = FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow);
		FakeComNode active = modal;
		harness.Node.WithGetter("ActiveWindow", _ => active);

		// Act
		ISapGuiPopup? popup = harness.Session.GetPopup();
		active = main;
		ISapGuiPopup? none = harness.Session.GetPopup();

		// Assert
		Assert.NotNull(popup);
		Assert.Null(none);
		Assert.Equal(0, harness.Dispatcher.ReleaseCount(modal));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(main));

		// Act
		harness.Node.WithValue("ActiveWindow", null);

		// Assert
		Assert.Null(harness.Session.GetPopup());
	}

	/// <summary>
	/// Verifies that confirming a popup sends Enter and cancelling it sends F12.
	/// </summary>
	[Fact]
	public void Popup_ConfirmAndCancel_SendEnterAndF12()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent, type: SapGuiComponentType.ModalWindow));
		ISapGuiPopup popup = harness.Session.GetPopup()!;

		// Act
		popup.Confirm();
		popup.Cancel();

		// Assert
		Assert.Equal([0, 12], sent);
	}

	/// <summary>
	/// Verifies that the popup message comes from the dialog text when SAP GUI provides it.
	/// </summary>
	[Fact]
	public void Popup_Message_PrefersTheDialogText()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Node.WithValue("ActiveWindow", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow).WithValue("PopupDialogText", "Save changes?"));

		// Act
		string message = harness.Session.GetPopup()!.Message;

		// Assert
		Assert.Equal("Save changes?", message);
	}

	/// <summary>
	/// Verifies that the popup message falls back to the message fields of the user area when the dialog text is not available.
	/// </summary>
	[Fact]
	public void Popup_Message_FallsBackToTheMessageFields()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode first = FakeComNode.Component("usr/txtMESSTXT1", SapGuiComponentType.Label).WithValue("Text", "line one");
		FakeComNode second = FakeComNode.Component("usr/txtMESSTXT2", SapGuiComponentType.Label).WithValue("Text", "line two");
		harness.Node.WithValue(
			"ActiveWindow",
			FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow).WithMethod(
				"FindById",
				args => (string)args[0]! switch
				{
					"usr/txtMESSTXT1" => first,
					"usr/txtMESSTXT2" => second,
					_ => null,
				}));

		// Act
		string message = harness.Session.GetPopup()!.Message;

		// Assert
		Assert.Equal($"line one{Environment.NewLine}line two", message);
	}

	/// <summary>
	/// Verifies that the popup buttons are read by type, with the tooltip as the text of a button that has none, and that a button is pressed by its text.
	/// </summary>
	[Fact]
	public void Popup_Buttons_AreListedAndPressedByText()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> pressed = [];
		FakeComNode Button(string id, string text, string tooltip) =>
			FakeComNode.Component(id, SapGuiComponentType.Button)
				.WithValue("Text", text)
				.WithValue("Tooltip", tooltip)
				.WithMethod(
					"Press",
					_ =>
					{
						pressed.Add(id);
						return null;
					});
		FakeComNode yes = harness.Add("wnd[1]/usr/btnSPOP-OPTION1", Button("wnd[1]/usr/btnSPOP-OPTION1", "Yes", string.Empty));
		FakeComNode cancel = harness.Add("wnd[1]/tbar[0]/btn[12]", Button("wnd[1]/tbar[0]/btn[12]", string.Empty, "Cancel"));
		FakeComNode label = FakeComNode.Component("wnd[1]/usr/lbl", SapGuiComponentType.Label);
		harness.Node.WithValue(
			"ActiveWindow",
			FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow).WithMethod(
				"FindById",
				args => (string)args[0]! switch
				{
					"tbar[0]" => new FakeComNode("tbar").WithChildren(cancel),
					"usr" => new FakeComNode("usr").WithChildren(label, yes),
					_ => null,
				}));
		ISapGuiPopup popup = harness.Session.GetPopup()!;

		// Act
		IReadOnlyList<string> texts = popup.ButtonTexts;
		popup.PressButton("yes");

		// Assert
		Assert.Equal(["Cancel", "Yes"], texts);
		Assert.Equal(["wnd[1]/usr/btnSPOP-OPTION1"], pressed);
		Assert.Throws<SapGuiComponentNotFoundException>(() => popup.PressButton("Maybe"));
	}

	/// <summary>
	/// Verifies that a label lookup tries each text-field type in turn, skips a type that SAP GUI reports as not found, and returns the first match.
	/// </summary>
	[Fact]
	public void FindByLabel_TriesEachTypeAndSkipsNotFound()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> asked = [];
		FakeComNode match = NewTextField("wnd[0]/usr/ctxtMATNR", SapGuiComponentType.CTextField);
		harness.Add(
			"wnd[0]/usr",
			FakeComNode.Component("wnd[0]/usr", SapGuiComponentType.UserArea).WithMethod(
				"FindByLabel",
				args =>
				{
					asked.Add((string)args[1]!);
					return (string)args[1]! == "GuiTextField" ? throw new SapGuiException("not found", new COMException("not found", 619)) : match;
				}));

		// Act
		ISapGuiTextField field = harness.Session.FindByLabel<ISapGuiTextField>("Material");

		// Assert
		Assert.Equal(["GuiTextField", "GuiCTextField"], asked);
		Assert.Equal("wnd[0]/usr/ctxtMATNR", field.Id);
	}

	/// <summary>
	/// Verifies that a label that matches nothing raises a not-found exception, and that another failure is not swallowed.
	/// </summary>
	[Fact]
	public void FindByLabel_NoMatch_ThrowsNotFoundAndOtherFailuresPropagate()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		bool fail = false;
		harness.Add(
			"wnd[0]/usr",
			FakeComNode.Component("wnd[0]/usr", SapGuiComponentType.UserArea).WithMethod("FindByLabel", _ => fail ? throw new SapGuiException("broken") : null));

		// Act & Assert
		Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindByLabel<ISapGuiTextField>("Material"));
		fail = true;
		Assert.Equal("broken", Assert.Throws<SapGuiException>(() => harness.Session.FindByLabel<ISapGuiTextField>("Material")).Message);
	}

	/// <summary>
	/// Verifies that a type that has no label-addressed input is not searched.
	/// </summary>
	[Fact]
	public void FindByLabel_TypeWithoutLabelInput_ThrowsNotFoundWithoutSearching()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/usr", FakeComNode.Component("wnd[0]/usr", SapGuiComponentType.UserArea));

		// Act & Assert
		Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindByLabel<ISapGuiButton>("Material"));
		Assert.Equal(0, harness.Dispatcher.CallCount("invoke FindByLabel"));
	}
}
