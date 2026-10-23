// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// Tests of the logout command of a platform description: the command that ends the session on the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalLogoutTests
{
	private static IReadOnlyList<PlatformViolation> Validate(string logout) =>
		(VendorDescriptors.CiscoIos() with { Terminal = new TerminalSpec { LogoutCommand = logout } }).Validate();

	/// <summary>
	/// Verifies that the logout command is <c>exit</c> unless the platform says otherwise.
	/// </summary>
	[Fact]
	public void LogoutCommand_ByDefault_IsExit()
	{
		// Arrange
		// Act
		TerminalSpec terminal = new();

		// Assert
		Assert.Equal("exit", terminal.LogoutCommand);
	}

	/// <summary>
	/// Verifies that a single line is a valid logout command and that the empty string is too: a platform that is left by closing the connection has none.
	/// </summary>
	[Theory]
	[InlineData("exit")]
	[InlineData("logout")]
	[InlineData("quit")]
	[InlineData("")]
	public void Validate_WithASingleLineOrNone_FindsNoProblem(string logout)
	{
		// Arrange
		// Act
		IReadOnlyList<PlatformViolation> violations = Validate(logout);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Verifies that a logout command with a line break or a control character is a problem at the path of the setting, and that the message does not quote it.
	/// </summary>
	[Theory]
	[InlineData("exit\nreload")]
	[InlineData("exit\r\nreload")]
	[InlineData("exit\u001b[2J")]
	public void Validate_WithALineBreakOrControlCharacter_NamesThePathWithoutQuotingIt(string logout)
	{
		// Arrange
		// Act
		IReadOnlyList<PlatformViolation> violations = Validate(logout);

		// Assert
		PlatformViolation violation = Assert.Single(violations);
		Assert.Equal("Terminal.LogoutCommand", violation.Path);
		Assert.DoesNotContain("reload", violation.Message, StringComparison.Ordinal);
	}
}
