// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of the logon outcomes that <see cref="SapGuiMock"/> produces for <see cref="ISapGuiApplication.Logon"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockLogonTests
{
	private const string USER = "JSMITH";
	private const string PASSWORD = "secret-1";

	/// <summary>
	/// Verifies that each state of a user or of the request leads to its logon status.
	/// </summary>
	/// <param name="scenario">The state that is set up.</param>
	/// <param name="expected">The status that the library reports.</param>
	[Theory]
	[InlineData("success", SapGuiLogonStatus.LoggedOn)]
	[InlineData("wrong-password", SapGuiLogonStatus.InvalidLogon)]
	[InlineData("unknown-user", SapGuiLogonStatus.InvalidLogon)]
	[InlineData("locked", SapGuiLogonStatus.UserLocked)]
	[InlineData("client", SapGuiLogonStatus.InvalidClient)]
	[InlineData("missing", SapGuiLogonStatus.MissingInput)]
	[InlineData("must-change", SapGuiLogonStatus.PasswordChangeNeeded)]
	[InlineData("change", SapGuiLogonStatus.LoggedOn)]
	[InlineData("change-rejected", SapGuiLogonStatus.NewPasswordRejected)]
	[InlineData("changed-today", SapGuiLogonStatus.LoggedOnPasswordNotChanged)]
	[InlineData("elsewhere", SapGuiLogonStatus.AlreadyLoggedOn)]
	public void Logon_ReportsTheStatusOfTheScenario(string scenario, SapGuiLogonStatus expected)
	{
		// Arrange
		using SapGuiMock sap = new() { Client = "100" };
		SapGuiMockUser user = sap.AddUser(USER, PASSWORD);
		user.IsLocked = scenario == "locked";
		user.MustChangePassword = scenario == "must-change";
		user.RejectsNewPasswords = scenario == "change-rejected";
		user.HasChangedPasswordToday = scenario == "changed-today";
		user.IsLoggedOnElsewhere = scenario == "elsewhere";
		SapGuiLogonRequest request = new()
		{
			Client = scenario == "client" ? "999" : "100",
			User = scenario == "unknown-user" ? "NOBODY" : USER,
			Password = scenario switch { "wrong-password" => "no", "missing" => string.Empty, _ => PASSWORD },
			NewPassword = scenario.StartsWith("change", StringComparison.Ordinal) ? "secret-2" : null,
		};
		using ISapGuiApplication application = sap.Connector.Connect();

		// Act
		SapGuiLogonResult result = application.Logon("PRD", request);

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(result.Succeeded ? 1 : 0, application.Connections.Count);
		Assert.Equal(scenario == "change", result.PasswordChanged);
		Assert.Equal(scenario == "change" ? "secret-2" : PASSWORD, user.Password);
		sap.Verify(SapGuiMockAction.Logon(USER), result.Succeeded ? SapGuiMockTimes.Once : SapGuiMockTimes.Never);
	}

	/// <summary>
	/// Verifies that the multiple-logon dialog honours the chosen action.
	/// </summary>
	/// <param name="action">What the request asks for.</param>
	/// <param name="allowsMultiple">Whether the system offers to keep the other logons.</param>
	/// <param name="expected">The status that the library reports.</param>
	/// <param name="connections">The connections that stay open.</param>
	[Theory]
	[InlineData(SapGuiMultipleLogonAction.EndOtherLogons, true, SapGuiLogonStatus.LoggedOn, 1)]
	[InlineData(SapGuiMultipleLogonAction.ContinueWithoutEnding, true, SapGuiLogonStatus.LoggedOn, 2)]
	[InlineData(SapGuiMultipleLogonAction.ContinueWithoutEnding, false, SapGuiLogonStatus.AlreadyLoggedOn, 1)]
	public void Logon_AlreadyLoggedOn_FollowsTheRequestedAction(SapGuiMultipleLogonAction action, bool allowsMultiple, SapGuiLogonStatus expected, int connections)
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockUser user = sap.AddUser(USER, PASSWORD);
		SapGuiLogonRequest request = new() { Client = "100", User = USER, Password = PASSWORD, MultipleLogon = action };
		using ISapGuiApplication application = sap.Connector.Connect();
		application.Logon("PRD", request).EnsureLoggedOn();
		user.IsLoggedOnElsewhere = true;
		user.AllowsMultipleLogons = allowsMultiple;

		// Act
		SapGuiLogonResult result = application.Logon("PRD", request);

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.Equal(connections, application.Connections.Count);
	}

	/// <summary>
	/// Verifies that a connection that cannot be opened raises the logon exception with the text of SAP GUI.
	/// </summary>
	[Fact]
	public void Logon_ConnectionError_Throws()
	{
		// Arrange
		using SapGuiMock sap = new() { ConnectionError = "Partner not reached" };
		using ISapGuiApplication application = sap.Connector.Connect();
		SapGuiLogonRequest request = new() { Client = "100", User = USER, Password = PASSWORD };

		// Act
		SapGuiLogonException exception = Assert.Throws<SapGuiLogonException>(() => application.Logon("PRD", request));

		// Assert
		Assert.Equal("Partner not reached", exception.ConnectionErrorText);
	}

	/// <summary>
	/// Verifies that a mock without users accepts any credentials, and that a second logon on the session finds no logon screen.
	/// </summary>
	[Fact]
	public void Logon_WithoutUsers_SucceedsOnce()
	{
		// Arrange
		using SapGuiMock sap = new();
		using ISapGuiApplication application = sap.Connector.Connect();
		SapGuiLogonRequest request = new() { Client = "200", User = "anyone", Password = "x", Language = "de" };

		// Act
		ISapGuiSession session = application.LogonByConnectionString("/H/host/S/3200", request).EnsureLoggedOn();
		SapGuiLogonResult again = session.Logon(request);

		// Assert
		Assert.Equal("ANYONE", session.Info.User);
		Assert.Equal("DE", session.Info.Language);
		Assert.Equal("200", session.Info.Client);
		Assert.Equal(SapGuiLogonStatus.LogonScreenNotDisplayed, again.Status);
	}
}
