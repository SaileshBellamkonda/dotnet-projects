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
public sealed partial class SapGuiSessionTests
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
}
