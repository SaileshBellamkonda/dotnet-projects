// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	// The dialog opens on "New password", or on Enter when SAP forces the change, and closes when the password is accepted or cancelled.
	private static FakeSessionHarness NewPasswordHarness(out List<int> sent, bool accepts, bool forced)
	{
		FakeSessionHarness harness = NewLogonHarness(out sent, out _);
		List<int> keys = sent;
		bool DialogOpen() => keys.Count > 0 && (forced || keys[0] == 5) && !keys.Contains(12) && !(accepts && keys is [5, 0]);
		bool OnLogonScreen() => !(accepts && keys is [5, 0]);

		FakeComNode main = NewWindow(keys);
		FakeComNode modal = NewWindow(keys, type: SapGuiComponentType.ModalWindow).WithValue("Text", "SAP").WithValue("PopupDialogText", "Enter a new password");
		harness.Add("wnd[1]/usr/pwdRSYST-NCODE", NewTextField("wnd[1]/usr/pwdRSYST-NCODE", SapGuiComponentType.PasswordField));
		harness.Add("wnd[1]/usr/pwdRSYST-NCOD2", NewTextField("wnd[1]/usr/pwdRSYST-NCOD2", SapGuiComponentType.PasswordField));
		harness.Node
			.WithGetter("ActiveWindow", _ => DialogOpen() ? modal : main)
			.WithMethod(
				"FindById",
				args =>
				{
					string id = (string)args[0]!;
					bool hidden = (id.StartsWith("wnd[1]", StringComparison.Ordinal) && !DialogOpen()) || (id == "wnd[0]/usr/pwdRSYST-BCODE" && !OnLogonScreen());
					return hidden ? null : harness.Components.GetValueOrDefault(id);
				})
			.WithGetter("Info", _ => NewInfo(OnLogonScreen() ? string.Empty : "BOB"));
		return harness;
	}

	/// <summary>
	/// Verifies that a new-password dialog without a new password is reported and cancelled.
	/// </summary>
	[Fact]
	public void Logon_SapAsksForANewPassword_ReportsItAndCancelsTheDialog()
	{
		// Arrange
		using FakeSessionHarness harness = NewPasswordHarness(out List<int> sent, accepts: true, forced: true);

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest());

		// Assert
		Assert.Equal(SapGuiLogonStatus.PasswordChangeNeeded, result.Status);
		Assert.Equal([0, 12], sent);
	}

	/// <summary>
	/// Verifies that a new password is entered twice in the dialog that SAP shows or that "New password" opens.
	/// </summary>
	/// <param name="forced">Whether SAP asks for the password after Enter.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Logon_WithNewPassword_ChangesThePassword(bool forced)
	{
		// Arrange
		using FakeSessionHarness harness = NewPasswordHarness(out List<int> sent, accepts: true, forced);

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest("n3w-Secret"));

		// Assert
		Assert.Equal(SapGuiLogonStatus.LoggedOn, result.Status);
		Assert.True(result.PasswordChanged);
		Assert.Equal([5, 0], sent);
		Assert.Equal("n3w-Secret", TextOf(harness, "wnd[1]/usr/pwdRSYST-NCODE"));
		Assert.Equal("n3w-Secret", TextOf(harness, "wnd[1]/usr/pwdRSYST-NCOD2"));
	}

	/// <summary>
	/// Verifies that a dialog that stays after the new password was submitted means that SAP rejected it.
	/// </summary>
	[Fact]
	public void Logon_NewPasswordNotAccepted_ReportsTheRejection()
	{
		// Arrange
		using FakeSessionHarness harness = NewPasswordHarness(out List<int> sent, accepts: false, forced: true);

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest("short"));

		// Assert
		Assert.Equal(SapGuiLogonStatus.NewPasswordRejected, result.Status);
		Assert.False(result.PasswordChanged);
		Assert.Equal([5, 0, 12], sent);
	}

	/// <summary>
	/// Verifies that a system message that holds the logon is confirmed, and that a change that SAP did not offer is reported.
	/// </summary>
	[Fact]
	public void Logon_ChangeNotOffered_ConfirmsTheMessageAndReportsIt()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out List<int> sent, out _);
		FakeComNode main = NewWindow(sent);
		FakeComNode popup = NewWindow(sent, type: SapGuiComponentType.ModalWindow).WithValue("Text", "Information").WithValue("PopupDialogText", "Only once a day");
		harness.Node
			.WithGetter("ActiveWindow", _ => sent.Count == 1 ? popup : main)
			.WithMethod("FindById", args => sent.Count > 0 && (string)args[0]! == "wnd[0]/usr/pwdRSYST-BCODE" ? null : harness.Components.GetValueOrDefault((string)args[0]!))
			.WithGetter("Info", _ => NewInfo(sent.Count > 1 ? "BOB" : string.Empty, "SAPMSDYP"));

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest("n3w-Secret"));

		// Assert
		Assert.Equal(SapGuiLogonStatus.LoggedOnPasswordNotChanged, result.Status);
		Assert.True(result.Succeeded);
		Assert.False(result.PasswordChanged);
		Assert.Equal("Only once a day", result.Message);
		Assert.Equal([5, 0], sent);
	}
}
