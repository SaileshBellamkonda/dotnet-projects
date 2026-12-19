// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiApplication"/> and <see cref="SapGuiConnection"/> over a fake object graph: session lookup, connection opening, and the release of the COM
/// objects that they hand out.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The application under test owns and disposes what it hands out.")]
public sealed class SapGuiApplicationTests
{
	private static FakeComNode NewSession(string id, int sessionNumber, string user = "USER") =>
		new FakeComNode(id)
			.WithValue("Id", id)
			.WithGetter(
				"Info",
				_ => new FakeComNode("info")
					.WithValue("SystemName", "S4H")
					.WithValue("Client", "100")
					.WithValue("User", user)
					.WithValue("Language", "EN")
					.WithValue("Transaction", "SESSION_MANAGER")
					.WithValue("Program", "SAPLSMTR_NAVIGATION")
					.WithValue("ScreenNumber", 100)
					.WithValue("SessionNumber", sessionNumber));

	private static FakeComNode NewConnection(string description, bool disabledByServer, params FakeComNode[] sessions) =>
		new FakeComNode(description)
			.WithValue("Description", description)
			.WithValue("DisabledByServer", disabledByServer)
			.WithChildren(sessions);

	private static SapGuiApplication NewApplication(FakeComDispatcher dispatcher, FakeComNode engine)
	{
		SapGuiContext context = new(dispatcher, new SapGuiScriptingOptions(), new SteppingTimeProvider(), NullLogger.Instance);
		return new SapGuiApplication(context, engine, new SapGuiVersion(8, 10));
	}

	/// <summary>
	/// Verifies that the first session that satisfies the predicate is returned, that a disabled connection is skipped, and that the sessions it did not return are released.
	/// </summary>
	[Fact]
	public void FindSession_PredicateMatchesSecondConnection_ReturnsItAndReleasesTheOthers()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode skippedSession = NewSession("ses0", 0);
		FakeComNode wrongSession = NewSession("ses1", 1);
		FakeComNode wantedSession = NewSession("ses2", 2);
		FakeComNode untouchedSession = NewSession("ses3", 3);
		FakeComNode disabled = NewConnection("disabled", disabledByServer: true, skippedSession);
		FakeComNode enabled = NewConnection("enabled", disabledByServer: false, wrongSession, wantedSession, untouchedSession);
		using SapGuiApplication application = NewApplication(dispatcher, new FakeComNode("engine").WithChildren(disabled, enabled));

		// Act
		using ISapGuiSession? found = application.FindSession(static info => info.SessionNumber == 2);

		// Assert
		Assert.NotNull(found);
		Assert.Equal("ses2", found.Id);
		Assert.Equal(1, dispatcher.ReleaseCount(wrongSession));
		Assert.Equal(1, dispatcher.ReleaseCount(untouchedSession));
		Assert.Equal(0, dispatcher.ReleaseCount(wantedSession));
		Assert.Equal(1, dispatcher.ReleaseCount(disabled));
		Assert.Equal(1, dispatcher.ReleaseCount(enabled));
	}

	/// <summary>
	/// Verifies that no match returns <see langword="null"/> and leaves no session unreleased.
	/// </summary>
	[Fact]
	public void FindSession_NoMatch_ReturnsNullAndReleasesEverySession()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode first = NewSession("ses0", 0);
		FakeComNode second = NewSession("ses1", 1);
		using SapGuiApplication application = NewApplication(dispatcher, new FakeComNode("engine").WithChildren(NewConnection("c", disabledByServer: false, first, second)));

		// Act
		ISapGuiSession? found = application.FindSession(static _ => false);

		// Assert
		Assert.Null(found);
		Assert.Equal(1, dispatcher.ReleaseCount(first));
		Assert.Equal(1, dispatcher.ReleaseCount(second));
	}

	/// <summary>
	/// Verifies that a predicate that throws does not leak the session it was inspecting.
	/// </summary>
	[Fact]
	public void FindSession_PredicateThrows_ReleasesTheInspectedSession()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode session = NewSession("ses0", 0);
		using SapGuiApplication application = NewApplication(dispatcher, new FakeComNode("engine").WithChildren(NewConnection("c", disabledByServer: false, session)));

		// Act
		Assert.Throws<InvalidOperationException>(() => application.FindSession(static _ => throw new InvalidOperationException("predicate")));

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(session));
	}

	/// <summary>
	/// Verifies that the application hands out connections and sessions that are released with it.
	/// </summary>
	[Fact]
	public void Connections_AreAdoptedAndReleasedWithTheApplication()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode session = NewSession("ses0", 0);
		FakeComNode connection = NewConnection("con", disabledByServer: false, session);
		SapGuiApplication application = NewApplication(dispatcher, new FakeComNode("engine").WithChildren(connection));

		// Act
		IReadOnlyList<ISapGuiConnection> connections = application.Connections;
		IReadOnlyList<ISapGuiSession> sessions = connections[0].Sessions;

		// Assert
		Assert.Single(connections);
		Assert.Equal("con", connections[0].Description);
		Assert.False(connections[0].IsScriptingDisabledByServer);
		Assert.Single(sessions);
		Assert.Equal(0, dispatcher.ReleaseCount(connection));
		Assert.Equal(0, dispatcher.ReleaseCount(session));

		// Act
		application.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(connection));
		Assert.Equal(1, dispatcher.ReleaseCount(session));
	}

	/// <summary>
	/// Verifies that a wrapper that the caller disposed early is not released a second time with its owner.
	/// </summary>
	[Fact]
	public void Dispose_ChildDisposedEarly_IsReleasedOnce()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode connection = NewConnection("con", disabledByServer: false);
		SapGuiApplication application = NewApplication(dispatcher, new FakeComNode("engine").WithChildren(connection));
		ISapGuiConnection wrapper = application.Connections[0];

		// Act
		wrapper.Dispose();
		application.Dispose();

		// Assert
		Assert.Equal(1, dispatcher.ReleaseCount(connection));
	}

	/// <summary>
	/// Verifies that <see cref="ISapGuiApplication.ActiveSession"/> wraps the active session and returns <see langword="null"/> when there is none.
	/// </summary>
	[Fact]
	public void ActiveSession_ReturnsTheSessionOrNull()
	{
		// Arrange
		FakeComDispatcher dispatcher = new();
		FakeComNode session = NewSession("ses0", 0);
		FakeComNode engine = new FakeComNode("engine").WithValue("ActiveSession", session);
		using SapGuiApplication application = NewApplication(dispatcher, engine);
		using SapGuiApplication empty = NewApplication(dispatcher, new FakeComNode("engine").WithValue("ActiveSession", null));

		// Act
		ISapGuiSession? active = application.ActiveSession;

		// Assert
		Assert.Equal("ses0", active!.Id);
		Assert.Null(empty.ActiveSession);
	}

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
	/// Verifies the argument checks and that a disposed application refuses further use.
	/// </summary>
	[Fact]
	public void Members_InvalidArgumentsOrDisposed_Throw()
	{
		// Arrange
		SapGuiApplication application = NewApplication(new FakeComDispatcher(), new FakeComNode("engine"));

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => application.FindSession(null!));
		Assert.Throws<ArgumentException>(() => application.OpenConnection(" "));

		// Act
		application.Dispose();

		// Assert
		Assert.Throws<ObjectDisposedException>(() => application.Connections);
		Assert.Throws<ObjectDisposedException>(() => application.ActiveSession);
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
