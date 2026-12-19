// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

public sealed partial class SapGuiApplicationTests
{
	/// <summary>
	/// Verifies that the connection is opened synchronously, without a new window, and adopted.
	/// </summary>
	[Fact]
	public void OpenConnection_OpensTheLogonEntrySynchronously()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode connection = NewConnection("con", disabledByServer: false);
		object?[]? captured = null;
		FakeComNode engine = new FakeComNode("engine").WithMethod(
			"OpenConnection",
			args =>
			{
				captured = args;
				return connection;
			});
		SapGuiApplication application = NewApplication(dispatcher, engine);

		// Act
		ISapGuiConnection opened = application.OpenConnection("S4H DEV");

		// Assert
		Assert.Equal(["S4H DEV", true, false], captured);
		Assert.Equal("con", opened.Description);

		// Act
		application.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(connection));
	}

	/// <summary>
	/// Verifies that a connection that SAP GUI could not open is reported with the connection error text.
	/// </summary>
	[Fact]
	public void OpenConnection_NoConnection_ThrowsLogonExceptionWithErrorText()
	{
		// Arrange
		FakeComNode engine = new FakeComNode("engine").WithMethod("OpenConnection", _ => null).WithValue("ConnectionErrorText", "host unknown");
		using SapGuiApplication application = NewApplication(new FakeComDispatcher(), engine);

		// Act
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(() => application.OpenConnection("nowhere"));

		// Assert
		Assert.Equal("host unknown", exception.ConnectionErrorText);
		Assert.Contains("host unknown", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a connection string is opened synchronously and that the connection can be closed.
	/// </summary>
	[Fact]
	public void OpenConnectionByConnectionString_OpensSynchronously_AndCloseClosesIt()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		int closed = 0;
		FakeComNode connection = NewConnection("con", disabledByServer: false).WithMethod(
			"CloseConnection",
			_ =>
			{
				closed++;
				return null;
			});
		object?[]? captured = null;
		FakeComNode engine = new FakeComNode("engine").WithMethod(
			"OpenConnectionByConnectionString",
			args =>
			{
				captured = args;
				return connection;
			});
		using SapGuiApplication application = NewApplication(dispatcher, engine);

		// Act
		application.OpenConnectionByConnectionString("/H/sap.example.com/S/3200").Close();

		// Assert
		Assert.Equal(["/H/sap.example.com/S/3200", true, false], captured);
		Assert.Equal(1, closed);
	}

	/// <summary>
	/// Verifies that the windows of a new connection are minimized when the options ask for it.
	/// </summary>
	[Fact]
	public void OpenConnection_IconifyNewWindows_MinimizesTheWindow()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		int minimized = 0;
		FakeComNode window = FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow).WithMethod(
			"Iconify",
			_ =>
			{
				minimized++;
				return null;
			});
		FakeComNode session = NewSession("ses0", 0).WithMethod("FindById", _ => window);
		FakeComNode engine = new FakeComNode("engine").WithMethod("OpenConnection", _ => NewConnection("con", disabledByServer: false, session));
		SapGuiContext context = new(dispatcher, new SapGuiScriptingOptions { IconifyNewWindows = true }, new SteppingTimeProvider(), NullLogger.Instance);
		using SapGuiApplication application = new(context, engine, new SapGuiVersion(8, 10));

		// Act
		application.OpenConnection("S4H DEV");

		// Assert
		Assert.Equal(1, minimized);
	}

	/// <summary>
	/// Verifies that a logon that fails closes the connection that it opened.
	/// </summary>
	[Fact]
	public void Logon_Fails_ClosesTheNewConnection()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		int closed = 0;
		FakeComNode session = NewSession("ses0", 0).WithValue("Busy", false).WithMethod("FindById", _ => null);
		FakeComNode connection = NewConnection("con", disabledByServer: false, session).WithMethod(
			"CloseConnection",
			_ =>
			{
				closed++;
				return null;
			});
		FakeComNode engine = new FakeComNode("engine").WithMethod("OpenConnection", _ => connection);
		using SapGuiApplication application = NewApplication(dispatcher, engine);

		// Act & Assert
		SapGuiLogonResult result = application.Logon("S4H DEV", new SapGuiLogonRequest { Client = "100", User = "BOB", Password = "pw" });
		Assert.Equal(SapGuiLogonStatus.LogonScreenNotDisplayed, result.Status);
		Assert.Null(result.Session);
		Assert.Equal(1, closed);
		Assert.Equal(1, dispatcher.ReleaseCount(connection));
	}
}
