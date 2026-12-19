// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that a new session is the child that was not there before, and that the session waits until it is ready.
	/// </summary>
	[Fact]
	public void CreateSession_ReturnsTheNewChildOfTheConnection()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode created = new FakeComNode("new").WithValue("Id", "/app/con[0]/ses[1]").WithGetter("Busy", _ => false);
		List<FakeComNode> children = [harness.Node];
		FakeComNode connection = new FakeComNode("con").WithGetter("Children", _ => FakeComNode.Collection([.. children]));
		harness.Node
			.WithValue("Parent", connection)
			.WithMethod(
				"CreateSession",
				_ =>
				{
					children.Add(created);
					return null;
				});

		// Act
		using ISapGuiSession session = harness.Session.CreateSession();

		// Assert
		Assert.Equal("/app/con[0]/ses[1]", session.Id);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(connection));
	}

	/// <summary>
	/// Verifies that a session that does not appear raises a timeout.
	/// </summary>
	[Fact]
	public void CreateSession_SessionNeverAppears_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode connection = new FakeComNode("con").WithGetter("Children", _ => FakeComNode.Collection([harness.Node]));
		harness.Node.WithValue("Parent", connection).WithMethod("CreateSession", _ => null);

		// Act & Assert
		Assert.Throws<SapGuiTimeoutException>(() => harness.Session.CreateSession(TimeSpan.FromSeconds(1)));
	}

	private static FakeSessionHarness NewLogonHarness(out List<int> sent, out List<string> selected, string statusType = "S", ILogger? logger = null, bool leavesLogonScreen = true)
	{
		FakeSessionHarness harness = new(logger: logger);
		List<int> pressed = [];
		sent = pressed;
		selected = [];
		harness.Node
			.WithValue("ActiveWindow", NewWindow(sent))
			.WithMethod("FindById", args => leavesLogonScreen && pressed.Count > 0 && (string)args[0]! == "wnd[0]/usr/pwdRSYST-BCODE" ? null : harness.Components.GetValueOrDefault((string)args[0]!))
			.WithGetter("Info", _ => NewInfo(leavesLogonScreen && pressed.Count > 0 ? "BOB" : string.Empty));
		harness.Add("wnd[0]/usr/txtRSYST-MANDT", NewTextField("wnd[0]/usr/txtRSYST-MANDT"));
		harness.Add("wnd[0]/usr/txtRSYST-BNAME", NewTextField("wnd[0]/usr/txtRSYST-BNAME"));
		harness.Add("wnd[0]/usr/pwdRSYST-BCODE", NewTextField("wnd[0]/usr/pwdRSYST-BCODE", SapGuiComponentType.PasswordField));
		harness.Add("wnd[0]/usr/txtRSYST-LANGU", NewTextField("wnd[0]/usr/txtRSYST-LANGU"));
		harness.Add("wnd[0]/sbar", NewStatusBar(statusType, statusType == "E" ? "Name or password is incorrect" : string.Empty));
		return harness;
	}

	private static string TextOf(FakeSessionHarness harness, string id) => (string)harness.Components[id].Get("Text", [])!;

	private static FakeComNode NewInfo(string user, string program = "SAPMSYST") =>
		new FakeComNode("info")
			.WithValue("SystemName", "S4H")
			.WithValue("Client", "100")
			.WithValue("User", user)
			.WithValue("Language", "EN")
			.WithValue("Transaction", "S000")
			.WithValue("Program", program)
			.WithValue("ScreenNumber", 20)
			.WithValue("SessionNumber", 1);

	private static SapGuiLogonRequest NewRequest(string? newPassword = null) => new() { Client = "100", User = "BOB", Password = "pw", NewPassword = newPassword };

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
	/// Verifies that logon fills the client, user, password and language, then presses Enter.
	/// </summary>
	[Fact]
	public void Logon_FillsTheLogonScreenAndPressesEnter()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out List<int> sent, out _);

		// Act
		harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "s3cret!", Language = "EN" });

		// Assert
		Assert.Equal("100", TextOf(harness, "wnd[0]/usr/txtRSYST-MANDT"));
		Assert.Equal("BOB", TextOf(harness, "wnd[0]/usr/txtRSYST-BNAME"));
		Assert.Equal("s3cret!", TextOf(harness, "wnd[0]/usr/pwdRSYST-BCODE"));
		Assert.Equal("EN", TextOf(harness, "wnd[0]/usr/txtRSYST-LANGU"));
		Assert.Equal([0], sent);
	}

	/// <summary>
	/// Verifies that the language field is left alone when the request names no language.
	/// </summary>
	[Fact]
	public void Logon_NoLanguage_LeavesTheLanguageFieldUntouched()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _);

		// Act
		harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "pw" });

		// Assert
		Assert.Equal(string.Empty, TextOf(harness, "wnd[0]/usr/txtRSYST-LANGU"));
	}

	/// <summary>
	/// Verifies that a logon that leaves the logon screen succeeds and returns the session.
	/// </summary>
	[Fact]
	public void Logon_LeavesTheLogonScreen_Succeeds()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _);

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest());

		// Assert
		Assert.Equal(SapGuiLogonStatus.LoggedOn, result.Status);
		Assert.False(result.PasswordChanged);
		Assert.Same(harness.Session, result.EnsureLoggedOn());
	}

	/// <summary>
	/// Verifies that a session that shows no logon screen is reported.
	/// </summary>
	[Fact]
	public void Logon_NoLogonScreen_ReportsIt()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest());

		// Assert
		Assert.Equal(SapGuiLogonStatus.LogonScreenNotDisplayed, result.Status);
		Assert.False(result.Succeeded);
	}

	/// <summary>
	/// Verifies that the status follows the number of SAP's logon message, and that turning a refusal into an exception keeps the status and the message.
	/// </summary>
	/// <param name="messageNumber">The number in message class 00.</param>
	/// <param name="expected">The expected status.</param>
	[Theory]
	[InlineData("152", SapGuiLogonStatus.InvalidLogon)]
	[InlineData("158", SapGuiLogonStatus.UserLocked)]
	[InlineData("200", SapGuiLogonStatus.UserLocked)]
	[InlineData("153", SapGuiLogonStatus.PasswordChangeNeeded)]
	[InlineData("187", SapGuiLogonStatus.NewPasswordRejected)]
	[InlineData("163", SapGuiLogonStatus.InvalidClient)]
	[InlineData("055", SapGuiLogonStatus.MissingInput)]
	[InlineData("278", SapGuiLogonStatus.MissingInput)]
	[InlineData("999", SapGuiLogonStatus.Failed)]
	public void Logon_Refused_ReportsTheStatusOfTheMessage(string messageNumber, SapGuiLogonStatus expected)
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _, leavesLogonScreen: false);
		harness.Add("wnd[0]/sbar", NewStatusBar("E", "Refused", "00", messageNumber));

		// Act
		SapGuiLogonResult result = harness.Session.Logon(NewRequest());
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(result.EnsureLoggedOn);

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal("Refused", result.Message);
		Assert.Null(result.Session);
		Assert.Equal(expected, exception.Status);
		Assert.Equal("Refused", exception.StatusMessage!.Text);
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

	/// <summary>
	/// Verifies which option the multiple-logon dialog gets for each action, and that the default action fails the logon.
	/// </summary>
	/// <param name="action">The requested action.</param>
	/// <param name="optionId">The option that is expected to be selected.</param>
	/// <param name="expected">The expected status.</param>
	[Theory]
	[InlineData(SapGuiMultipleLogonAction.EndOtherLogons, "wnd[1]/usr/radMULTI_LOGON_OPT1", SapGuiLogonStatus.LoggedOn)]
	[InlineData(SapGuiMultipleLogonAction.ContinueWithoutEnding, "wnd[1]/usr/radMULTI_LOGON_OPT2", SapGuiLogonStatus.LoggedOn)]
	[InlineData(SapGuiMultipleLogonAction.Fail, "wnd[1]/usr/radMULTI_LOGON_OPT3", SapGuiLogonStatus.AlreadyLoggedOn)]
	public void Logon_MultipleLogonDialog_SelectsTheOptionForTheAction(SapGuiMultipleLogonAction action, string optionId, SapGuiLogonStatus expected)
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out List<int> sent, out List<string> selected);
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT1", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT1", selected));
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT2", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT2", selected));
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT3", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT3", selected));
		SapGuiLogonRequest request = new() { Client = "100", User = "BOB", Password = "pw", MultipleLogon = action };

		// Act
		SapGuiLogonResult result = harness.Session.Logon(request);

		// Assert
		Assert.Equal([optionId], selected);
		Assert.Equal([0, 0], sent);
		Assert.Equal(expected, result.Status);
	}

	/// <summary>
	/// Verifies that neither the password nor the user reaches a log entry.
	/// </summary>
	[Fact]
	public void Logon_DoesNotLogTheCredentials()
	{
		// Arrange
		CapturingLogger logger = new();
		using FakeSessionHarness harness = NewLogonHarness(out _, out _, logger: logger);

		// Act
		harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOBTHEUSER", Password = "s3cret!" });

		// Assert
		Assert.NotEmpty(logger.Entries);
		Assert.DoesNotContain(logger.Entries, static entry => entry.Contains("s3cret!", StringComparison.Ordinal));
		Assert.DoesNotContain(logger.Entries, static entry => entry.Contains("BOBTHEUSER", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the text form of a logon request replaces the password.
	/// </summary>
	[Fact]
	public void SapGuiLogonRequest_ToString_RedactsThePassword()
	{
		// Arrange
		SapGuiLogonRequest request = new() { Client = "100", User = "BOB", Password = "s3cret!", NewPassword = "n3w-Secret", Language = "EN" };

		// Act
		string text = request.ToString();

		// Assert
		Assert.DoesNotContain("s3cret!", text, StringComparison.Ordinal);
		Assert.Contains("Password = ***", text, StringComparison.Ordinal);
		Assert.DoesNotContain("n3w-Secret", text, StringComparison.Ordinal);
		Assert.Contains("BOB", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a logon that stays on the logon screen without a status error is a failure.
	/// </summary>
	[Fact]
	public void Logon_StaysOnTheLogonScreen_Fails()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _, leavesLogonScreen: false);

		// Act & Assert
		Assert.Equal(SapGuiLogonStatus.Failed, harness.Session.Logon(NewRequest()).Status);
	}

	/// <summary>
	/// Verifies that the logon is terminated, not answered with another option, when the system does not offer to keep the other logons.
	/// </summary>
	[Fact]
	public void Logon_KeepingOtherLogonsNotOffered_TerminatesAndThrows()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out List<string> selected);
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT1", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT1", selected));
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT3", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT3", selected));
		SapGuiLogonRequest request = new() { Client = "100", User = "BOB", Password = "pw", MultipleLogon = SapGuiMultipleLogonAction.ContinueWithoutEnding };

		// Act & Assert
		Assert.Equal(SapGuiLogonStatus.AlreadyLoggedOn, harness.Session.Logon(request).Status);
		Assert.Equal(["wnd[1]/usr/radMULTI_LOGON_OPT3"], selected);
	}
}
