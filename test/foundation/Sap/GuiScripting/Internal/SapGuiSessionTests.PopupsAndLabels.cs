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

	private static FakeComNode At(FakeComNode node, int row, int column, string text = "") =>
		node.WithValue("CharTop", row).WithValue("CharLeft", column).WithValue("Text", text).WithValue("ContainerType", false);

	private static FakeSessionHarness NewScreen(params FakeComNode[] children)
	{
		FakeSessionHarness harness = new();
		harness.Add("wnd[0]/usr", FakeComNode.Component("wnd[0]/usr", SapGuiComponentType.UserArea).WithChildren(children));
		return harness;
	}

	/// <summary>
	/// Verifies that the field nearest to the right of the label is returned, although a text of the same type that comes first in a subscreen is on the same line.
	/// </summary>
	[Fact]
	public void FindByLabel_TakesTheNearestFieldOnTheLineOfTheLabel()
	{
		// Arrange
		FakeComNode text = At(FakeComNode.Component("wnd[0]/usr/sub/txtINFO", SapGuiComponentType.TextField), 3, 36, "Welcome");
		FakeComNode subscreen = At(FakeComNode.Component("wnd[0]/usr/sub", SapGuiComponentType.SimpleContainer), 1, 36)
			.WithValue("ContainerType", true)
			.WithChildren(text);
		FakeComNode label = At(FakeComNode.Component("wnd[0]/usr/lblCODE", SapGuiComponentType.Label), 3, 1, "Password");
		FakeComNode otherLine = At(FakeComNode.Component("wnd[0]/usr/txtUSER", SapGuiComponentType.TextField), 2, 20);
		FakeComNode password = At(FakeComNode.Component("wnd[0]/usr/pwdCODE", SapGuiComponentType.PasswordField), 3, 20);
		using FakeSessionHarness harness = NewScreen(subscreen, label, otherLine, password);

		// Act
		ISapGuiTextField field = harness.Session.FindByLabel<ISapGuiTextField>("Password");

		// Assert
		Assert.Equal("wnd[0]/usr/pwdCODE", field.Id);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(text));
		Assert.Equal(0, harness.Dispatcher.ReleaseCount(password));
	}

	/// <summary>
	/// Verifies that a check box is found by its own text, and by a label to its right.
	/// </summary>
	[Fact]
	public void FindByLabel_CheckBox_IsFoundByItsTextOrByALabelAfterIt()
	{
		// Arrange
		FakeComNode titled = At(FakeComNode.Component("wnd[0]/usr/chkA", SapGuiComponentType.CheckBox), 1, 1, "Test run");
		FakeComNode leading = At(FakeComNode.Component("wnd[0]/usr/chkB", SapGuiComponentType.CheckBox), 2, 1);
		FakeComNode label = At(FakeComNode.Component("wnd[0]/usr/lblB", SapGuiComponentType.Label), 2, 4, "Archive ");
		using FakeSessionHarness harness = NewScreen(titled, leading, label);

		// Act & Assert
		Assert.Equal("wnd[0]/usr/chkA", harness.Session.FindByLabel<ISapGuiCheckBox>("Test run").Id);
		Assert.Equal("wnd[0]/usr/chkB", harness.Session.FindByLabel<ISapGuiCheckBox>("Archive").Id);
	}

	/// <summary>
	/// Verifies that a label without a field, or no such label, raises a not-found exception.
	/// </summary>
	[Fact]
	public void FindByLabel_NoMatch_ThrowsNotFound()
	{
		// Arrange
		using FakeSessionHarness harness = NewScreen(At(FakeComNode.Component("wnd[0]/usr/lbl", SapGuiComponentType.Label), 1, 1, "Material"));

		// Act & Assert
		Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindByLabel<ISapGuiTextField>("Material"));
		Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindByLabel<ISapGuiTextField>("Plant"));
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
		Assert.Equal(0, harness.Dispatcher.CallCount("get Children"));
	}
}
