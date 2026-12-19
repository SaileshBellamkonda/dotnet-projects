// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of <see cref="SapGuiMock"/> screens, set-ups and verification, written as a consumer of the package would test its own automation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockTests
{
	/// <summary>
	/// Verifies that code that connects through the registered connector and dispatcher reaches the declared screen, and that what it did can be verified.
	/// </summary>
	/// <returns>A task that completes with the test.</returns>
	[Fact]
	public async Task RegisteredServices_DriveTheCodeUnderTest()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockScreen display = sap.Transaction("VA03");
		SapGuiMockElement order = display.TextField("usr/ctxtVBAK-VBELN", label: "Order");
		display.Setup(SapGuiMockAction.Key(SapGuiVKey.Enter)).ReportsStatus(SapGuiMessageType.Success, "Order found", "V1", "311");
		sap.OpenSession();

		ServiceCollection services = new();
		services.AddSapGuiScripting();
		services.AddSapGuiMock(sap);
		await using ServiceProvider provider = services.BuildServiceProvider();
		ISapGuiConnector connector = provider.GetRequiredService<ISapGuiConnector>();
		ISapGuiStaDispatcher dispatcher = provider.GetRequiredService<ISapGuiStaDispatcher>();

		// Act
		SapGuiStatusMessage status = await dispatcher.InvokeAsync(
			() =>
			{
				using ISapGuiApplication application = connector.Connect();
				ISapGuiSession session = application.FindSession(static info => info.User == "TESTUSER")!;
				session.StartTransaction("/nva03");
				session.FindByLabel<ISapGuiTextField>("Order").Text = "4711";
				session.PressEnter();
				session.ThrowIfStatusError();
				return session.StatusBar;
			},
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Order found", status.Text);
		Assert.Equal("V1", status.MessageId);
		Assert.Equal("4711", order.Text);
		sap.Verify(SapGuiMockAction.Transaction("VA03"), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.Input("usr/ctxtVBAK-VBELN", "4711"), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.Key(SapGuiVKey.Enter), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.Key(SapGuiVKey.F8), SapGuiMockTimes.Never);
	}

	/// <summary>
	/// Verifies that an unknown transaction and a missing component fail as they do with SAP.
	/// </summary>
	[Fact]
	public void UndeclaredTransactionAndComponent_FailAsInSap()
	{
		// Arrange
		using SapGuiMock sap = new();
		ISapGuiSession session = sap.OpenSession();

		// Act
		session.StartTransaction("ZZ99");

		// Assert
		Assert.Throws<SapGuiStatusMessageException>(session.ThrowIfStatusError);
		Assert.Equal("SESSION_MANAGER", session.Info.Transaction);
		Assert.Throws<SapGuiComponentNotFoundException>(() => session.FindById("wnd[0]/usr/txtMISSING"));
		Assert.Throws<SapGuiTimeoutException>(() => session.WaitForComponent<ISapGuiButton>("wnd[0]/usr/btnLATER", TimeSpan.FromMilliseconds(30), TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that a confirmation popup opened by a button can be read, cancelled and confirmed, and that its buttons close it.
	/// </summary>
	[Fact]
	public void Popup_IsReadCancelledAndConfirmed()
	{
		// Arrange
		using SapGuiMock sap = new();
		// SAP's standard confirmation dialog does not allow F12, so Cancel presses its "No" button.
		SapGuiMockScreen popup = sap.Popup("Delete order", "Really delete?").DisallowKey(SapGuiVKey.F12);
		popup.Button("usr/btnSPOP-OPTION1", "Yes");
		popup.Button("usr/btnSPOP-OPTION2", "No");
		sap.Home.Button("tbar[1]/btn[14]", "Delete");
		sap.Home.Setup(SapGuiMockAction.Press("tbar[1]/btn[14]")).Shows(popup);
		popup.Setup(SapGuiMockAction.Press("usr/btnSPOP-OPTION1")).ReportsStatus(SapGuiMessageType.Success, "Deleted");
		ISapGuiSession session = sap.OpenSession();
		ISapGuiButton delete = session.FindById<ISapGuiButton>("wnd[0]/tbar[1]/btn[14]");

		// Act
		delete.Press();
		ISapGuiPopup shown = session.GetPopup()!;
		string title = shown.Title;
		string message = shown.Message;
		IReadOnlyList<string> buttons = shown.ButtonTexts;
		shown.Cancel();
		bool closed = session.GetPopup() is null;
		delete.Press();
		session.GetPopup()!.PressButton("Yes");

		// Assert
		Assert.Equal("Delete order", title);
		Assert.Equal("Really delete?", message);
		Assert.Equal(["Yes", "No"], buttons);
		Assert.True(closed);
		Assert.Null(session.GetPopup());
		Assert.Equal("Deleted", session.StatusBar.Text);
		sap.Verify(SapGuiMockAction.Press("wnd[1]/usr/btnSPOP-OPTION2"), SapGuiMockTimes.Once);
	}

	/// <summary>
	/// Verifies that a system message and a set-up that throws reach the caller of the action.
	/// </summary>
	[Fact]
	public void SystemMessageAndException_ReachTheCaller()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.Setup(SapGuiMockAction.Transaction("SU01")).ReportsSystemMessage("You are not authorized to use transaction SU01");
		sap.Setup(SapGuiMockAction.Transaction("SM50")).Throws(new SapGuiException("connection lost"));
		ISapGuiSession session = sap.OpenSession();

		// Act
		SapGuiPopupException refused = Assert.Throws<SapGuiPopupException>(() => session.StartTransaction("SU01"));
		session.GetPopup()!.Confirm();
		SapGuiException thrown = Assert.Throws<SapGuiException>(() => session.StartTransaction("SM50"));

		// Assert
		Assert.Contains("not authorized", refused.PopupMessage, StringComparison.Ordinal);
		Assert.Equal("connection lost", thrown.Message);
	}

	/// <summary>
	/// Verifies that commands navigate, open sessions and log off.
	/// </summary>
	[Fact]
	public void Commands_NavigateAndLogOff()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.Transaction("MM03");
		ISapGuiSession session = sap.OpenSession();
		ISapGuiTextField command = session.FindById<ISapGuiTextField>("wnd[0]/tbar[0]/okcd");

		// Act
		command.Text = "/nmm03";
		session.PressEnter();
		string typed = session.Info.Transaction;
		session.SendCommand("/n");
		ISapGuiSession second = session.CreateSession();
		int secondNumber = second.Info.SessionNumber;
		second.Close();
		session.Logoff();

		// Assert
		Assert.Equal("MM03", typed);
		Assert.Equal(2, secondNumber);
		Assert.Throws<SapGuiException>(() => session.Info);
		sap.Verify(SapGuiMockAction.Command("/nmm03"), SapGuiMockTimes.Once);
	}

	/// <summary>
	/// Verifies that a failed verification says what did happen, and leaves passwords out.
	/// </summary>
	[Fact]
	public void Verify_Failure_ListsTheActionsWithoutPasswords()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.Home.PasswordField("usr/pwdSECRET");
		ISapGuiSession session = sap.OpenSession();
		session.FindById<ISapGuiTextField>("wnd[0]/usr/pwdSECRET").Text = "hunter2";

		// Act
		SapGuiMockException exception = Assert.Throws<SapGuiMockException>(() => sap.Verify(SapGuiMockAction.Transaction("VA01"), SapGuiMockTimes.Once));

		// Assert
		Assert.Contains("Input wnd[0]/usr/pwdSECRET [***]", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a strict mock refuses a round-trip that was not set up, and allows what was.
	/// </summary>
	[Fact]
	public void StrictMock_RefusesActionsWithoutSetUp()
	{
		// Arrange
		using SapGuiMock sap = new(SapGuiMockBehavior.Strict);
		sap.Home.Setup(SapGuiMockAction.Key(SapGuiVKey.F8));
		ISapGuiSession session = sap.OpenSession();

		// Act & Assert
		session.PressExecute();
		Assert.Throws<SapGuiMockException>(session.PressEnter);
	}

	/// <summary>
	/// Verifies that the mock reports the release it is given, so that release-dependent behaviour can be tested.
	/// </summary>
	[Fact]
	public void Version_DecidesWhatTheSessionSupports()
	{
		// Arrange
		using SapGuiMock older = new() { Version = new SapGuiVersion(7, 40) };
		using SapGuiMock unsupported = new() { Version = new SapGuiVersion(7, 30) };
		using SapGuiMock current = new();

		// Act & Assert
		Assert.Throws<SapGuiException>(() => older.OpenSession().GetObjectTree());
		Assert.Throws<UnsupportedSapGuiVersionException>(() => unsupported.OpenSession());
		Assert.Contains("SAPMOCK", current.OpenSession().GetObjectTree("SAPMOCK"), StringComparison.Ordinal);
		Assert.NotEmpty(current.OpenSession().MainWindow.HardCopy());
	}
}
