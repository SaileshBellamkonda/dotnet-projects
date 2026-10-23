// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of what the cleanup of a session leaves alone: a privileged mode that the session found itself in is not left, and any other configuration mode is looked for before it is left.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionCleanupEdgeTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a platform whose configuration mode is the privileged mode, on a session that started in the privileged mode, only logs out: there is no mode to leave and no prompt to read.
	/// </summary>
	[Fact]
	public async Task CleanupAsync_WhenTheSessionStartedInThePrivilegedConfigurationMode_OnlyLogsOut()
	{
		// Arrange
		PlatformDescriptor descriptor = new() { Name = "acme_os", Config = new ConfigSpec { IsEnableMode = true }, Terminal = new TerminalSpec { LogoutCommand = "logout" } };
		FakeDriverContext context = new(descriptor);

		// Act
		await DescriptorFlows.CleanupAsync(context, Ct);

		// Assert
		Assert.Equal(["line:logout"], context.Actions);
	}

	/// <summary>
	/// Verifies that a platform with a configuration mode of its own reads the prompt before it leaves the mode, and that it does not leave the mode when the prompt shows another one.
	/// </summary>
	[Fact]
	public async Task CleanupAsync_WithAConfigurationModeOfItsOwn_ReadsThePromptAndLeavesNothingWhenTheModeIsAnotherOne()
	{
		// Arrange
		PlatformDescriptor descriptor = new()
		{
			Name = "acme_os",
			Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit" },
			Terminal = new TerminalSpec { LogoutCommand = "logout" },
		};
		FakeDriverContext context = new(descriptor);

		// Act
		await DescriptorFlows.CleanupAsync(context, Ct);

		// Assert
		Assert.Equal(["probe", "line:logout"], context.Actions);
	}
}
