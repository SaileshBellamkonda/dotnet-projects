// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Integration;

/// <summary>
/// Integration tests of the convenience layer against a session that is already logged on. They skip when SAP GUI is not running or no session is logged on.
/// </summary>
/// <remarks>
/// <para>
/// The tests only navigate to the Easy Access menu, read, and cancel a confirmation; no data-changing transaction is used. Popup confirmation is covered by the unit tests,
/// because confirming the only popup that the Easy Access menu can raise logs the user off. The grid test runs only when <c>SAPGUI_TEST_GRID_TRANSACTION</c> names a
/// display-only transaction that shows an ALV grid and <c>SAPGUI_TEST_GRID_ID</c> holds the component ID of that grid.
/// </para>
/// </remarks>
[Trait("Category", "SapGui")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiSessionIntegrationTests
{
	private const string NO_SESSION = "SAP GUI is not running, or no session is logged on.";
	private const string EASY_ACCESS = "SESSION_MANAGER";
	private const string COMMAND_FIELD = "wnd[0]/tbar[0]/okcd";
	private const string GRID_TRANSACTION_VARIABLE = "SAPGUI_TEST_GRID_TRANSACTION";
	private const string GRID_ID_VARIABLE = "SAPGUI_TEST_GRID_ID";

	/// <summary>
	/// Verifies that a logged-on session is selected by its information.
	/// </summary>
	[Fact]
	public void FindSession_ReturnsALoggedOnSession()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NO_SESSION);
		ISapGuiSession? session = live.FindLoggedOnSession();
		Assert.SkipUnless(session is not null, NO_SESSION);

		// Act
		SapGuiSessionInfo info = session.Info;

		// Assert
		Assert.NotEmpty(info.SystemName);
		Assert.NotEmpty(info.User);
		Assert.StartsWith("/app/con[", session.Id, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a transaction is started, that the session is ready afterwards, and that the status bar can be read.
	/// </summary>
	[Fact]
	public void StartTransaction_NavigatesToTheEasyAccessMenu()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NO_SESSION);
		ISapGuiSession? session = live.FindLoggedOnSession();
		Assert.SkipUnless(session is not null, NO_SESSION);

		// Act
		session.StartTransaction($"/n{EASY_ACCESS}");
		SapGuiStatusMessage status = session.StatusBar;

		// Assert
		Assert.False(session.IsBusy);
		Assert.Equal(EASY_ACCESS, session.Info.Transaction);
		Assert.NotNull(status.Text);
	}

	/// <summary>
	/// Verifies typed access to the command field: the component is a text field of the command-field type, and a value written to it reads back.
	/// </summary>
	[Fact]
	public void TypedFields_CommandFieldReadsBackWhatWasWritten()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NO_SESSION);
		ISapGuiSession? session = live.FindLoggedOnSession();
		Assert.SkipUnless(session is not null, NO_SESSION);
		session.StartTransaction($"/n{EASY_ACCESS}");
		ISapGuiTextField field = session.FindById<ISapGuiTextField>(COMMAND_FIELD);

		// Act
		field.Text = "/nSESSION_MANAGER";
		string written = field.Text;
		field.Text = string.Empty;

		// Assert
		Assert.Equal(SapGuiComponentType.OkCodeField, field.ComponentType);
		Assert.Equal("/nSESSION_MANAGER", written);
		Assert.Equal(string.Empty, field.Text);
	}

	/// <summary>
	/// Verifies that the log-off confirmation of the Easy Access menu is detected as a popup and that cancelling it closes it without leaving the session.
	/// </summary>
	[Fact]
	public void Popup_CancelClosesTheLogOffConfirmation()
	{
		// Arrange
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NO_SESSION);
		ISapGuiSession? session = live.FindLoggedOnSession();
		Assert.SkipUnless(session is not null, NO_SESSION);
		session.StartTransaction($"/n{EASY_ACCESS}");
		session.Execute(SapGuiCommand.Exit);
		ISapGuiPopup? popup = session.GetPopup();
		Assert.SkipUnless(popup is not null, "The Easy Access menu did not raise the log-off confirmation.");

		// Act
		popup.Cancel();
		session.WaitUntilGone("wnd[1]", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(session.GetPopup());
		Assert.Equal(EASY_ACCESS, session.Info.Transaction);
	}

	/// <summary>
	/// Verifies that every row of an ALV grid is read, for a display-only transaction that the environment names.
	/// </summary>
	[Fact]
	public void GridView_ReadRows_ReturnsEveryRowWithEveryColumn()
	{
		// Arrange
		string? transaction = Environment.GetEnvironmentVariable(GRID_TRANSACTION_VARIABLE);
		string? gridId = Environment.GetEnvironmentVariable(GRID_ID_VARIABLE);
		Assert.SkipUnless(!string.IsNullOrWhiteSpace(transaction) && !string.IsNullOrWhiteSpace(gridId), $"Set {GRID_TRANSACTION_VARIABLE} and {GRID_ID_VARIABLE} to run the grid test.");
		using SapGuiLiveEnvironment? live = SapGuiLiveEnvironment.TryAttach();
		Assert.SkipUnless(live is not null, NO_SESSION);
		ISapGuiSession? session = live.FindLoggedOnSession();
		Assert.SkipUnless(session is not null, NO_SESSION);
		session.StartTransaction(transaction!);
		ISapGuiGridView grid = session.WaitForComponent<ISapGuiGridView>(gridId!, cancellationToken: TestContext.Current.CancellationToken);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = grid.ReadRows();

		// Assert
		Assert.Equal(grid.RowCount, rows.Count);
		Assert.All(rows, row => Assert.Equal(grid.ColumnNames.Count, row.Count));
	}
}
