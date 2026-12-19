// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiSessionTests
{
	/// <summary>
	/// Verifies that each standard command is sent as the virtual key that SAP assigns to it.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="vKey">The expected virtual key number.</param>
	[Theory]
	[InlineData(SapGuiCommand.Save, 11)]
	[InlineData(SapGuiCommand.Back, 3)]
	[InlineData(SapGuiCommand.Exit, 15)]
	[InlineData(SapGuiCommand.Cancel, 12)]
	[InlineData(SapGuiCommand.Print, 86)]
	[InlineData(SapGuiCommand.Find, 71)]
	[InlineData(SapGuiCommand.FindNext, 84)]
	[InlineData(SapGuiCommand.FirstPage, 80)]
	[InlineData(SapGuiCommand.PreviousPage, 81)]
	[InlineData(SapGuiCommand.NextPage, 82)]
	[InlineData(SapGuiCommand.LastPage, 83)]
	public void Execute_SendsTheVirtualKeyOfTheCommand(SapGuiCommand command, int vKey)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent));

		// Act
		harness.Session.Execute(command);

		// Assert
		Assert.Equal([vKey], sent);
	}

	/// <summary>
	/// Verifies that a command that the screen does not allow is reported as unavailable, raises on execution and sends nothing.
	/// </summary>
	[Fact]
	public void Execute_CommandNotAllowed_ThrowsAndSendsNothing()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<int> sent = [];
		harness.Node.WithValue("ActiveWindow", NewWindow(sent, allowed: false));

		// Act & Assert
		Assert.False(harness.Session.CanExecute(SapGuiCommand.NextPage));
		Assert.Throws<SapGuiException>(() => harness.Session.Execute(SapGuiCommand.NextPage));
		Assert.Empty(sent);
	}

	/// <summary>
	/// Verifies that a value outside the enumeration is rejected.
	/// </summary>
	[Fact]
	public void Execute_UndefinedCommand_Throws()
	{
		// Arrange
		using FakeSessionHarness harness = new();

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => harness.Session.Execute((SapGuiCommand)99));
	}

	/// <summary>
	/// Verifies that logging off closes the connection of the session.
	/// </summary>
	[Fact]
	public void Logoff_ClosesTheConnection()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		int closed = 0;
		FakeComNode connection = new FakeComNode("con").WithMethod(
			"CloseConnection",
			_ =>
			{
				closed++;
				return null;
			});
		harness.Node.WithValue("Parent", connection);

		// Act
		harness.Session.Logoff();

		// Assert
		Assert.Equal(1, closed);
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(connection));
	}

	/// <summary>
	/// Verifies that closing a session names that session to the connection.
	/// </summary>
	[Fact]
	public void Close_ClosesOnlyThisSession()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		object? closed = null;
		FakeComNode connection = new FakeComNode("con").WithMethod(
			"CloseSession",
			args =>
			{
				closed = args[0];
				return null;
			});
		harness.Node.WithValue("Parent", connection);

		// Act
		harness.Session.Close();

		// Assert
		Assert.Equal("/app/con[0]/ses[0]", closed);
	}

	/// <summary>
	/// Verifies that a screenshot of a minimized window restores it for the capture and minimizes it again.
	/// </summary>
	/// <param name="iconified">Whether the window starts minimized.</param>
	/// <param name="expected">The window calls in order.</param>
	[Theory]
	[InlineData(true, "Restore,HardCopyToMemory,Iconify")]
	[InlineData(false, "HardCopyToMemory")]
	public void HardCopy_MinimizedWindow_IsRestoredForTheCapture(bool iconified, string expected)
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> calls = [];
		FakeComNode window = harness.Add("wnd[0]", FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow).WithValue("Iconic", iconified));
		foreach (string member in new[] { "Restore", "Iconify", "HardCopyToMemory" })
		{
			window.WithMethod(
				member,
				_ =>
				{
					calls.Add(member);
					return new byte[] { 1 };
				});
		}

		// Act
		harness.Session.MainWindow.HardCopy();

		// Assert
		Assert.Equal(expected, string.Join(',', calls));
	}

	/// <summary>
	/// Verifies that a new session is minimized when the options ask for it.
	/// </summary>
	[Fact]
	public void CreateSession_IconifyNewWindows_MinimizesTheNewWindow()
	{
		// Arrange
		using FakeSessionHarness harness = new(new SapGuiScriptingOptions { IconifyNewWindows = true });
		int minimized = 0;
		FakeComNode window = FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow).WithMethod(
			"Iconify",
			_ =>
			{
				minimized++;
				return null;
			});
		FakeComNode created = new FakeComNode("new").WithValue("Id", "/app/con[0]/ses[1]").WithValue("Busy", false).WithMethod("FindById", _ => window);
		List<FakeComNode> children = [harness.Node];
		FakeComNode connection = new FakeComNode("con").WithGetter("Children", _ => FakeComNode.Collection([.. children]));
		harness.Node.WithValue("Parent", connection).WithMethod(
			"CreateSession",
			_ =>
			{
				children.Add(created);
				return null;
			});

		// Act
		using ISapGuiSession session = harness.Session.CreateSession();

		// Assert
		Assert.Equal(1, minimized);
	}
}
