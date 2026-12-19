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
			.WithMethod("FindById", args => leavesLogonScreen && pressed.Count > 0 && (string)args[0]! == "wnd[0]/usr/pwdRSYST-BCODE" ? null : harness.Components.GetValueOrDefault((string)args[0]!));
		harness.Add("wnd[0]/usr/txtRSYST-MANDT", NewTextField("wnd[0]/usr/txtRSYST-MANDT"));
		harness.Add("wnd[0]/usr/txtRSYST-BNAME", NewTextField("wnd[0]/usr/txtRSYST-BNAME"));
		harness.Add("wnd[0]/usr/pwdRSYST-BCODE", NewTextField("wnd[0]/usr/pwdRSYST-BCODE", SapGuiComponentType.PasswordField));
		harness.Add("wnd[0]/usr/txtRSYST-LANGU", NewTextField("wnd[0]/usr/txtRSYST-LANGU"));
		harness.Add("wnd[0]/sbar", NewStatusBar(statusType, statusType == "E" ? "Name or password is incorrect" : string.Empty));
		return harness;
	}

	private static string TextOf(FakeSessionHarness harness, string id) => (string)harness.Components[id].Get("Text", [])!;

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
	/// Verifies that a session that shows no logon screen raises a logon exception with the lookup failure as its cause.
	/// </summary>
	[Fact]
	public void Logon_NoLogonScreen_ThrowsLogonException()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(() => harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "pw" }));

		// Assert
		Assert.IsType<SapGuiComponentNotFoundException>(exception.InnerException);
	}

	/// <summary>
	/// Verifies that an error in the status bar after logon raises a logon exception that carries the message.
	/// </summary>
	[Fact]
	public void Logon_StatusBarError_ThrowsLogonExceptionWithTheMessage()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _, statusType: "E");

		// Act
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(() => harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "bad" }));

		// Assert
		Assert.Equal("Name or password is incorrect", exception.StatusMessage!.Text);
	}

	/// <summary>
	/// Verifies which option the multiple-logon dialog gets for each action, and that the default action fails the logon.
	/// </summary>
	/// <param name="action">The requested action.</param>
	/// <param name="optionId">The option that is expected to be selected.</param>
	/// <param name="fails">Whether the logon is expected to fail.</param>
	[Theory]
	[InlineData(SapGuiMultipleLogonAction.EndOtherLogons, "wnd[1]/usr/radMULTI_LOGON_OPT1", false)]
	[InlineData(SapGuiMultipleLogonAction.ContinueWithoutEnding, "wnd[1]/usr/radMULTI_LOGON_OPT2", false)]
	[InlineData(SapGuiMultipleLogonAction.Fail, "wnd[1]/usr/radMULTI_LOGON_OPT3", true)]
	public void Logon_MultipleLogonDialog_SelectsTheOptionForTheAction(SapGuiMultipleLogonAction action, string optionId, bool fails)
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out List<int> sent, out List<string> selected);
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT1", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT1", selected));
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT2", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT2", selected));
		harness.Add("wnd[1]/usr/radMULTI_LOGON_OPT3", NewRadio("wnd[1]/usr/radMULTI_LOGON_OPT3", selected));
		SapGuiLogonRequest request = new() { Client = "100", User = "BOB", Password = "pw", MultipleLogon = action };

		// Act
		Exception? failure = Record.Exception(() => harness.Session.Logon(request));

		// Assert
		Assert.Equal([optionId], selected);
		Assert.Equal([0, 0], sent);
		Assert.Equal(fails, failure is SapGuiLogonException);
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
		SapGuiLogonRequest request = new() { Client = "100", User = "BOB", Password = "s3cret!", Language = "EN" };

		// Act
		string text = request.ToString();

		// Assert
		Assert.DoesNotContain("s3cret!", text, StringComparison.Ordinal);
		Assert.Contains("Password = ***", text, StringComparison.Ordinal);
		Assert.Contains("BOB", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a logon that stays on the logon screen without a status error, as a new-password prompt does, is a failure.
	/// </summary>
	[Fact]
	public void Logon_StaysOnTheLogonScreen_ThrowsLogonException()
	{
		// Arrange
		using FakeSessionHarness harness = NewLogonHarness(out _, out _, leavesLogonScreen: false);

		// Act & Assert
		Assert.Throws<SapGuiLogonException>(() => harness.Session.Logon(new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "pw" }));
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
		Assert.Throws<SapGuiLogonException>(() => harness.Session.Logon(request));
		Assert.Equal(["wnd[1]/usr/radMULTI_LOGON_OPT3"], selected);
	}
}
