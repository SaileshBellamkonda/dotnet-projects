// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Internal;
using GoldBull.Sap.GuiScripting.Testing.Internal;
using Microsoft.Extensions.Options;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// An in-memory SAP GUI for unit tests: code that uses <c>GoldBull.Sap.GuiScripting</c> runs against it unchanged, without SAP GUI and without an SAP system.
/// </summary>
/// <remarks>
/// <para>
/// The connector and the sessions are those of the library, so logon results, popups, table paging and exceptions behave as they do in production. Declare the screens that
/// the code under test meets, say with <see cref="Setup"/> what its actions do, run it, and check with <see cref="Verify"/> what it did.
/// </para>
/// <para>
/// A screen is one object: every session that shows it shares its values. The mock is not thread-safe.
/// </para>
/// </remarks>
/// <example>
/// <code language="csharp">
/// using SapGuiMock sap = new();
/// SapGuiMockScreen display = sap.Transaction("MM03");
/// SapGuiMockElement material = display.TextField("usr/ctxtRMMG1-MATNR", label: "Material");
/// display.Setup(SapGuiMockAction.Key(SapGuiVKey.Enter)).ReportsStatus(SapGuiMessageType.Success, "Material found");
///
/// new MaterialLookup(sap.OpenSession()).Show("4711");
///
/// Assert.Equal("4711", material.Text);
/// sap.Verify(SapGuiMockAction.Transaction("MM03"), SapGuiMockTimes.Once);
/// </code>
/// </example>
public sealed partial class SapGuiMock : IDisposable
{
	private readonly Dictionary<string, SapGuiMockScreen> _screens = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, SapGuiMockScreen> _transactions = new(StringComparer.OrdinalIgnoreCase);
	private readonly Dictionary<string, SapGuiMockUser> _users = new(StringComparer.OrdinalIgnoreCase);
	private readonly SapGuiFailureCaptureOptions _capture;
	private ISapGuiApplication? _application;

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiMock"/> class.
	/// </summary>
	/// <param name="behavior">What an action without a set-up does.</param>
	/// <param name="configure">Changes to the options of the library. The mock shortens the default timeout to one second.</param>
	public SapGuiMock(SapGuiMockBehavior behavior = SapGuiMockBehavior.Loose, Action<SapGuiScriptingOptions>? configure = null)
	{
		Behavior = behavior;

		SapGuiScriptingOptions options = new()
		{
			DefaultTimeout = TimeSpan.FromSeconds(1),
			PollInterval = TimeSpan.FromMilliseconds(10),
		};
		configure?.Invoke(options);
		_capture = options.FailureCapture;

		Application = new MockApplication(this);
		Connector = new SapGuiScriptingConnector(new MockComDispatcher(), new MockRotAccessor(Application), Options.Create(options));
		Dispatcher = new InlineSapGuiStaDispatcher();

		Home = Screen("SESSION_MANAGER");
		Home.Title = "SAP Easy Access";
		Home.Program = "SAPLSMTR_NAVIGATION";
		Home.TransactionCode = "SESSION_MANAGER";
		_transactions["SESSION_MANAGER"] = Home;
	}

	/// <summary>Gets what an action without a set-up does.</summary>
	/// <value>The behaviour.</value>
	public SapGuiMockBehavior Behavior { get; }

	/// <summary>Gets or sets the SAP GUI release that the mock reports.</summary>
	/// <value>The default is 8.00. Releases below 8.00 lack <see cref="ISapGuiSession.GetObjectTree"/>.</value>
	public SapGuiVersion Version { get; set; } = new(8, 0);

	/// <summary>Gets or sets the system ID that sessions report.</summary>
	/// <value>The default is <c>TST</c>.</value>
	public string SystemName { get; set; } = "TST";

	/// <summary>Gets or sets the only client that a logon may name.</summary>
	/// <value>A client number, or <see langword="null"/> to accept every client.</value>
	public string? Client { get; set; }

	/// <summary>Gets or sets the error with which opening a connection fails.</summary>
	/// <value>The text SAP GUI would report, or <see langword="null"/> to open connections.</value>
	public string? ConnectionError { get; set; }

	/// <summary>Gets or sets the user that every new connection signs on without a logon screen, as single sign-on does.</summary>
	/// <value>A user name, or <see langword="null"/> to show the logon screen. <see cref="OpenSession"/> is not affected.</value>
	public string? SingleSignOnUser { get; set; }

	/// <summary>Gets the connector to give to the code under test.</summary>
	/// <value>The library's connector, attached to the mock.</value>
	public ISapGuiConnector Connector { get; }

	/// <summary>Gets a dispatcher that runs work at once on the calling thread.</summary>
	/// <value>The dispatcher.</value>
	public ISapGuiStaDispatcher Dispatcher { get; }

	/// <summary>Gets the SAP Easy Access screen, which a session shows after the logon.</summary>
	/// <value>The screen.</value>
	public SapGuiMockScreen Home { get; }

	internal MockApplication Application { get; }

	internal bool IsOpeningSession { get; private set; }

	/// <summary>Adds a user. Once a mock has users, only they can log on.</summary>
	/// <param name="userName">The user name.</param>
	/// <param name="password">The password.</param>
	/// <returns>The user, whose properties choose the logon outcome.</returns>
	public SapGuiMockUser AddUser(string userName, string password)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(userName);
		ArgumentException.ThrowIfNullOrEmpty(password);

		SapGuiMockUser user = new(userName, password);
		_users[userName] = user;
		return user;
	}

	/// <summary>Gets the screen of a name, creating it on first use.</summary>
	/// <param name="name">A name of your choice.</param>
	/// <returns>The screen.</returns>
	public SapGuiMockScreen Screen(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (!_screens.TryGetValue(name, out SapGuiMockScreen? screen))
		{
			screen = new SapGuiMockScreen(name, isPopup: false);
			_screens.Add(name, screen);
		}

		return screen;
	}

	/// <summary>Gets the screen that a transaction opens, creating it on first use.</summary>
	/// <param name="transactionCode">The transaction code, without the <c>/n</c> prefix.</param>
	/// <returns>The screen.</returns>
	public SapGuiMockScreen Transaction(string transactionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(transactionCode);

		if (!_transactions.TryGetValue(transactionCode, out SapGuiMockScreen? screen))
		{
			screen = Screen(transactionCode);
			screen.TransactionCode = transactionCode.ToUpperInvariant();
			_transactions.Add(transactionCode, screen);
		}

		return screen;
	}

	/// <summary>Creates a popup window, which a set-up opens with <see cref="SapGuiMockSetup.Shows"/>.</summary>
	/// <param name="title">The window title.</param>
	/// <param name="message">The message text.</param>
	/// <returns>The popup. Add its buttons with <see cref="SapGuiMockScreen.Button"/>.</returns>
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Popups are created through the mock, like screens.")]
	public SapGuiMockScreen Popup(string title, string message = "")
	{
		ArgumentNullException.ThrowIfNull(title);
		ArgumentNullException.ThrowIfNull(message);

		return new SapGuiMockScreen(title, isPopup: true) { Title = title, Message = message };
	}

	/// <summary>
	/// Returns a session that is already logged on and shows SAP Easy Access, for code that receives an <see cref="ISapGuiSession"/>.
	/// </summary>
	/// <param name="userName">The user that the session reports.</param>
	/// <param name="client">The client that the session reports.</param>
	/// <returns>The session. The mock disposes it.</returns>
	public ISapGuiSession OpenSession(string userName = "TESTUSER", string client = "100")
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(userName);
		ArgumentException.ThrowIfNullOrWhiteSpace(client);

		_application ??= Connector.Connect();
		ISapGuiConnection connection;
		IsOpeningSession = true;
		try
		{
			connection = _application.OpenConnection("mock");
		}
		finally
		{
			IsOpeningSession = false;
		}

		Application.Connections[^1].Sessions[0].SignIn(userName, client, "EN");
		return connection.Sessions[0];
	}

	/// <summary>Releases the sessions that <see cref="OpenSession"/> handed out.</summary>
	public void Dispose() => _application?.Dispose();

	internal SapGuiMockUser? FindUser(string userName) => _users.GetValueOrDefault(userName);

	internal bool HasUsers => _users.Count > 0;

	internal SapGuiMockScreen? FindTransaction(string transactionCode) => _transactions.GetValueOrDefault(transactionCode);
}
