// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiSession"/> over a fake object graph: navigation, virtual keys, the status bar, component lookup, waiting, popups, logon, and the release of
/// the COM objects that the session tracks.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the session and disposes it.")]
[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "COMException is the failure that SAP GUI raises, so the tests raise it.")]
public sealed class SapGuiSessionTests
{
	private static FakeComNode NewWindow(List<int> sent, bool allowed = true, SapGuiComponentType type = SapGuiComponentType.MainWindow) =>
		FakeComNode.Component("wnd[0]", type)
			.WithMethod("IsVKeyAllowed", _ => allowed)
			.WithMethod(
				"SendVKey",
				args =>
				{
					sent.Add((int)args[0]!);
					return null;
				});

	private static FakeComNode NewStatusBar(string type, string text, string messageId = "", string messageNumber = "", bool popup = false, IReadOnlyList<string>? parameters = null)
	{
		IReadOnlyList<string> values = parameters ?? [];
		return FakeComNode.Component("wnd[0]/sbar", SapGuiComponentType.Statusbar)
			.WithValue("MessageType", type)
			.WithValue("Text", text)
			.WithValue("MessageId", messageId)
			.WithValue("MessageNumber", messageNumber)
			.WithValue("MessageAsPopup", popup)
			.WithGetter("MessageParameter", args => (int)args[0]! < values.Count ? values[(int)args[0]!] : throw new SapGuiException("No such parameter."));
	}

	private static FakeComNode NewTextField(string id, SapGuiComponentType type = SapGuiComponentType.TextField) => FakeComNode.Component(id, type).WithProperty("Text", string.Empty);

	private static FakeComNode NewRadio(string id, List<string> selected) =>
		FakeComNode.Component(id, SapGuiComponentType.RadioButton)
			.WithMethod(
				"Select",
				_ =>
				{
					selected.Add(id);
					return null;
				});

	/// <summary>
	/// Verifies that a leading <c>/n</c> is removed in either case and that the code is trimmed.
	/// </summary>
	/// <param name="input">The code as the caller wrote it.</param>
	/// <param name="expected">The bare code.</param>
	[Theory]
	[InlineData("VA01", "VA01")]
	[InlineData("/nVA01", "VA01")]
	[InlineData("/NVA01", "VA01")]
	[InlineData("  /n va01 ", "va01")]
	[InlineData("/o VA01", "/o VA01")]
	public void NormalizeTransactionCode_RemovesTheLeadingNewSessionSwitch(string input, string expected) => Assert.Equal(expected, SapGuiSession.NormalizeTransactionCode(input));

	/// <summary>
	/// Verifies that a code that is empty, blank or only <c>/n</c> is rejected.
	/// </summary>
	/// <param name="input">The code.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("/n")]
	[InlineData("/N  ")]
	public void NormalizeTransactionCode_EmptyCode_Throws(string input) => Assert.ThrowsAny<ArgumentException>(() => SapGuiSession.NormalizeTransactionCode(input));

	/// <summary>
	/// Verifies that a transaction is started with the normalized code and that the session waits until it is ready.
	/// </summary>
	[Fact]
	public void StartTransaction_SendsTheNormalizedCodeAndWaitsUntilReady()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		string? code = null;
		harness.Node.WithMethod(
			"StartTransaction",
			args =>
			{
				code = (string?)args[0];
				return null;
			});
		harness.BusyFor(2);

		// Act
		harness.Session.StartTransaction("/nVA01");

		// Assert
		Assert.Equal("VA01", code);
		Assert.Equal(2, harness.Time.Delays.Count);
	}

	/// <summary>
	/// Verifies that <c>EndTransaction</c> and <c>SendCommand</c> call SAP GUI and wait until the session is ready.
	/// </summary>
	[Fact]
	public void EndTransaction_And_SendCommand_CallSapGuiAndWait()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		string? command = null;
		int ended = 0;
		harness.Node
			.WithMethod("EndTransaction", _ => ++ended)
			.WithMethod(
				"SendCommand",
				args =>
				{
					command = (string?)args[0];
					return null;
				});
		harness.BusyFor(1);

		// Act
		harness.Session.EndTransaction();
		harness.Session.SendCommand("/nEX");

		// Assert
		Assert.Equal(1, ended);
		Assert.Equal("/nEX", command);
		Assert.Single(harness.Time.Delays);
	}

	/// <summary>
	/// Verifies that <see cref="ISapGuiSession.WaitReady"/> raises a timeout when the session stays busy.
	/// </summary>
	[Fact]
	public void WaitReady_SessionStaysBusy_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.BusyFor(int.MaxValue);

		// Act
		SapGuiTimeoutException exception = Assert.Throws<SapGuiTimeoutException>(() => harness.Session.WaitReady(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(2), exception.Timeout);
		Assert.Equal(TimeSpan.FromSeconds(2), harness.Time.Elapsed);
	}

	/// <summary>
	/// Verifies that an allowed key is sent as its virtual key number to the active window.
	/// </summary>
	[Fact]
	public void SendVKey_AllowedKey_SendsTheVirtualKeyNumber()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		FakeComNode window = NewWindow(sent);
		harness.Node.WithValue("ActiveWindow", window);

		// Act
		harness.Session.SendVKey(SapGuiVKey.F8);

		// Assert
		Assert.Equal([8], sent);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(window));
	}

	/// <summary>
	/// Verifies that a key that the active screen does not allow is refused without being sent.
	/// </summary>
	[Fact]
	public void SendVKey_KeyNotAllowed_ThrowsAndDoesNotSend()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent, allowed: false));

		// Act
		SapGuiException exception = Assert.Throws<SapGuiException>(() => harness.Session.SendVKey(SapGuiVKey.F8));

		// Assert
		Assert.Empty(sent);
		Assert.Contains("F8", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session without an active window refuses to send a key.
	/// </summary>
	[Fact]
	public void SendVKey_NoActiveWindow_Throws()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Node.WithValue("ActiveWindow", null);

		// Act & Assert
		Assert.Throws<SapGuiException>(() => harness.Session.SendVKey(SapGuiVKey.Enter));
	}

	/// <summary>
	/// Verifies the key that each shortcut sends.
	/// </summary>
	/// <param name="shortcut">The name of the shortcut method.</param>
	/// <param name="expectedKey">The expected virtual key number.</param>
	[Theory]
	[InlineData("PressEnter", 0)]
	[InlineData("PressBack", 3)]
	[InlineData("PressExecute", 8)]
	[InlineData("PressSave", 11)]
	[InlineData("PressCancel", 12)]
	public void PressShortcuts_SendTheirVirtualKey(string shortcut, int expectedKey)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent));

		// Act
		switch (shortcut)
		{
			case "PressEnter":
				harness.Session.PressEnter();
				break;
			case "PressBack":
				harness.Session.PressBack();
				break;
			case "PressExecute":
				harness.Session.PressExecute();
				break;
			case "PressSave":
				harness.Session.PressSave();
				break;
			default:
				harness.Session.PressCancel();
				break;
		}

		// Assert
		Assert.Equal([expectedKey], sent);
	}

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

	/// <summary>
	/// Verifies that a component is found by ID and wrapped in the typed interface that its type maps to.
	/// </summary>
	[Fact]
	public void FindById_ExistingComponent_ReturnsTheTypedWrapper()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[0]/usr/txtA", NewTextField("wnd[0]/usr/txtA"));

		// Act
		ISapGuiTextField field = harness.Session.FindById<ISapGuiTextField>("wnd[0]/usr/txtA");
		field.Text = "hello";

		// Assert
		Assert.Equal("wnd[0]/usr/txtA", field.Id);
		Assert.Equal("hello", field.Text);
		Assert.Equal(SapGuiComponentType.TextField, field.ComponentType);
	}

	/// <summary>
	/// Verifies that an ID that does not exist raises a not-found exception that names the ID.
	/// </summary>
	[Fact]
	public void FindById_MissingComponent_ThrowsNotFound()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiComponentNotFoundException exception = Assert.Throws<SapGuiComponentNotFoundException>(() => harness.Session.FindById("wnd[0]/usr/nothing"));

		// Assert
		Assert.Equal("wnd[0]/usr/nothing", exception.ComponentId);
	}

	/// <summary>
	/// Verifies that a component of another type raises a mismatch exception that carries both types and that the component is released at once.
	/// </summary>
	[Fact]
	public void FindById_WrongType_ThrowsTypeMismatchAndReleasesTheComponent()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode button = harness.Add("wnd[0]/tbar[1]/btn[8]", FakeComNode.Component("wnd[0]/tbar[1]/btn[8]", SapGuiComponentType.Button));

		// Act
		SapGuiComponentTypeMismatchException exception = Assert.Throws<SapGuiComponentTypeMismatchException>(() => harness.Session.FindById<ISapGuiTextField>("wnd[0]/tbar[1]/btn[8]"));

		// Assert
		Assert.Equal("wnd[0]/tbar[1]/btn[8]", exception.ComponentId);
		Assert.Equal(typeof(ISapGuiTextField), exception.ExpectedType);
		Assert.Equal(SapGuiComponentType.Button, exception.ActualType);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(button));
	}

	/// <summary>
	/// Verifies that <c>TryFindById</c> reports a match, a missing component and a wrong type without throwing.
	/// </summary>
	[Fact]
	public void TryFindById_ReportsMatchMissingAndWrongType()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("txt", NewTextField("txt"));
		FakeComNode button = harness.Add("btn", FakeComNode.Component("btn", SapGuiComponentType.Button));

		// Act
		bool found = harness.Session.TryFindById("txt", out ISapGuiTextField? field);
		bool missing = harness.Session.TryFindById("none", out ISapGuiTextField? none);
		bool wrong = harness.Session.TryFindById("btn", out ISapGuiTextField? mismatch);

		// Assert
		Assert.True(found);
		Assert.NotNull(field);
		Assert.False(missing);
		Assert.Null(none);
		Assert.False(wrong);
		Assert.Null(mismatch);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(button));
	}

	/// <summary>
	/// Verifies that waiting for a component polls until it exists.
	/// </summary>
	[Fact]
	public void WaitForComponent_ComponentAppearsLater_ReturnsIt()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode field = NewTextField("late");
		int lookups = 0;
		harness.Node.WithMethod("FindById", _ => ++lookups > 3 ? field : null);

		// Act
		ISapGuiTextField result = harness.Session.WaitForComponent<ISapGuiTextField>("late", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("late", result.Id);
		Assert.Equal(4, lookups);
		Assert.Equal(3, harness.Time.Delays.Count);
	}

	/// <summary>
	/// Verifies that waiting for a component that never appears raises a timeout that names it.
	/// </summary>
	[Fact]
	public void WaitForComponent_ComponentNeverAppears_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act
		SapGuiTimeoutException exception = Assert.Throws<SapGuiTimeoutException>(() => harness.Session.WaitForComponent<ISapGuiTextField>("never", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));

		// Assert
		Assert.Contains("never", exception.Condition, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that waiting for a component to disappear polls until it is gone, and that the components it saw are released.
	/// </summary>
	[Fact]
	public void WaitUntilGone_ComponentDisappears_ReturnsAndReleasesWhatItSaw()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode popup = FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow);
		int lookups = 0;
		harness.Node.WithMethod("FindById", _ => ++lookups <= 2 ? popup : null);

		// Act
		harness.Session.WaitUntilGone("wnd[1]", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, harness.Dispatcher.ReleaseCount(popup));
		Assert.Equal(2, harness.Time.Delays.Count);
	}

	/// <summary>
	/// Verifies that waiting for a component that never disappears raises a timeout.
	/// </summary>
	[Fact]
	public void WaitUntilGone_ComponentStays_ThrowsTimeout()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[1]", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow));

		// Act & Assert
		Assert.Throws<SapGuiTimeoutException>(() => harness.Session.WaitUntilGone("wnd[1]", TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
	}

	/// <summary>
	/// Verifies that each wait of the session ends with a cancellation when its token is cancelled.
	/// </summary>
	[Fact]
	public void Waits_TokenCancelled_ThrowCancellation()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		harness.Add("wnd[1]", FakeComNode.Component("wnd[1]", SapGuiComponentType.ModalWindow));
		harness.BusyFor(int.MaxValue);
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act & Assert
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitReady(cancellationToken: cancellation.Token));
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitForComponent<ISapGuiTextField>("never", cancellationToken: cancellation.Token));
		Assert.ThrowsAny<OperationCanceledException>(() => harness.Session.WaitUntilGone("wnd[1]", cancellationToken: cancellation.Token));
	}

	/// <summary>
	/// Verifies that the tracked component objects are released once by <c>ReleaseComponents</c> and not again on disposal.
	/// </summary>
	[Fact]
	public void ReleaseComponents_ReleasesEachTrackedObjectOnce()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode first = harness.Add("a", NewTextField("a"));
		FakeComNode second = harness.Add("b", NewTextField("b"));
		harness.Session.FindById("a");
		harness.Session.FindById("b");

		// Act
		harness.Session.ReleaseComponents();
		harness.Session.ReleaseComponents();
		harness.Session.Dispose();

		// Assert
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(first));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(second));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(harness.Node));
	}

	/// <summary>
	/// Verifies that disposal releases the tracked components and the session object, once, however often it is called, and that later use is refused.
	/// </summary>
	[Fact]
	public void Dispose_ReleasesTrackedComponentsAndTheSessionOnce()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode field = harness.Add("a", NewTextField("a"));
		harness.Session.FindById("a");

		// Act
		harness.Session.Dispose();
		harness.Session.Dispose();

		// Assert
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(field));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(harness.Node));
		Assert.Throws<ObjectDisposedException>(() => harness.Session.StartTransaction("VA01"));
		Assert.Throws<ObjectDisposedException>(() => harness.Session.FindById("a"));
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public void Members_InvalidArguments_Throw()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act & Assert
		Assert.Throws<ArgumentException>(() => harness.Session.StartTransaction(" "));
		Assert.Throws<ArgumentException>(() => harness.Session.SendCommand(string.Empty));
		Assert.Throws<ArgumentException>(() => harness.Session.FindById(" "));
		Assert.Throws<ArgumentNullException>(() => harness.Session.Logon(null!));
	}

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

	private static FakeSessionHarness NewLogonHarness(out List<int> sent, out List<string> selected, string statusType = "S", ILogger? logger = null)
	{
		FakeSessionHarness harness = new(logger: logger);
		sent = [];
		selected = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent));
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
	[InlineData(SapGuiMultipleLogonAction.EndOtherLogons, "wnd[1]/usr/radMULTI_LOGON_OPT2", false)]
	[InlineData(SapGuiMultipleLogonAction.ContinueWithoutEnding, "wnd[1]/usr/radMULTI_LOGON_OPT1", false)]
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
}
