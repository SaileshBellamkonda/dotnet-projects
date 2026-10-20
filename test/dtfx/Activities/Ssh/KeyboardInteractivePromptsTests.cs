// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet.Common;

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Tests <see cref="KeyboardInteractivePrompts"/>: only a password or passcode prompt receives the password.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class KeyboardInteractivePromptsTests
{
	private const string PASSWORD = "correct-horse-battery-staple";

	[Theory]
	[InlineData("Password: ")]
	[InlineData("password:")]
	[InlineData("alice's PASSWORD:")]
	[InlineData("Passcode: ")]
	[InlineData("Enter your PassCode")]
	public void IsPasswordPrompt_PasswordLikeText_ReturnsTrue(string promptText)
		=> Assert.True(KeyboardInteractivePrompts.IsPasswordPrompt(promptText));

	[Theory]
	[InlineData("Enter OTP: ")]
	[InlineData("Username: ")]
	[InlineData("Verification code: ")]
	[InlineData("")]
	[InlineData(null)]
	public void IsPasswordPrompt_OtherText_ReturnsFalse(string? promptText)
		=> Assert.False(KeyboardInteractivePrompts.IsPasswordPrompt(promptText));

	[Fact]
	public void Answer_PasswordPrompt_ReceivesPassword()
	{
		AuthenticationPrompt prompt = new(1, isEchoed: false, "Password: ");
		AuthenticationPromptEventArgs args = new("deploy", "instruction", "en", [prompt]);

		KeyboardInteractivePrompts.Answer(args, PASSWORD);

		Assert.Equal(PASSWORD, prompt.Response);
	}

	[Fact]
	public void Answer_MixedPrompts_AnswersOnlyThePasswordPrompt()
	{
		AuthenticationPrompt otp = new(1, isEchoed: true, "Enter OTP: ");
		AuthenticationPrompt username = new(2, isEchoed: true, "Username: ");
		AuthenticationPrompt password = new(3, isEchoed: false, "Password: ");
		AuthenticationPromptEventArgs args = new("deploy", string.Empty, string.Empty, [otp, username, password]);

		KeyboardInteractivePrompts.Answer(args, PASSWORD);

		Assert.Equal(string.Empty, otp.Response);
		Assert.Equal(string.Empty, username.Response);
		Assert.Equal(PASSWORD, password.Response);
	}
}
