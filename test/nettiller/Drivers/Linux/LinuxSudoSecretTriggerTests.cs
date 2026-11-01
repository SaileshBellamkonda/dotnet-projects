// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the pattern that tells the <c>linux</c> platform the shell is asking for the <c>sudo</c> password: it must match only a request that is the last thing printed, so that a line of a banner or a notice that
/// ends in a colon is never answered with the secret.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LinuxSudoSecretTriggerTests
{
	/// <summary>
	/// Verifies that the request for the password is recognized when it ends the text, however the request is worded and whether or not text comes before it.
	/// </summary>
	/// <param name="text">The text the shell printed.</param>
	[Theory]
	[InlineData("[sudo] password for nettiller: ")]
	[InlineData("[sudo] password for nettiller:")]
	[InlineData("sudo -s\n[sudo] password for nettiller: ")]
	[InlineData("Password:")]
	[InlineData("Sorry, try again.\n[sudo] password for nettiller: ")]
	[InlineData("Your password expires in 3 days.\n[sudo] password for nettiller: ")]
	public void SecretPattern_OnARequestThatEndsTheText_Matches(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		Regex secret = CreateSecretPattern();

		// Act
		bool matches = secret.IsMatch(text);

		// Assert
		Assert.True(matches);
	}

	/// <summary>
	/// Verifies that a line that merely ends in a colon after the word, with more text after it, is not taken for the request: a notice from the login, a lecture of <c>sudo</c>, or a request that has been answered.
	/// </summary>
	/// <param name="text">The text the shell printed.</param>
	[Theory]
	[InlineData("Please confirm your password:\nlast login ok\n")]
	[InlineData("Your password expires in 3 days:\n")]
	[InlineData("Your password expires in 3 days:\nnettiller@host:~$ ")]
	[InlineData("[sudo] password for nettiller: \nroot@host:~# ")]
	[InlineData("password:\r\nwelcome\r\n")]
	public void SecretPattern_OnALineThatEndsInAColonBeforeMoreText_DoesNotMatch(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		Regex secret = CreateSecretPattern();

		// Act
		bool matches = secret.IsMatch(text);

		// Assert
		Assert.False(matches);
	}

	private static Regex CreateSecretPattern()
	{
		EnableSpec enable = LinuxPlatform.Descriptor.Enable!;
		return new Regex(enable.SecretPattern, enable.SecretPatternOptions | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
	}
}
