// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The rule that the account password answers the first prompt of a keyboard-interactive exchange and nothing after it.
/// </summary>
public sealed class SshKeyboardInteractiveResponderTests
{
	private const string PASSWORD = "nt-secret-password-4471";

	[Fact]
	public void Respond_AnswersTheFirstPrompt_WithThePassword_WhateverItSays()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		AuthenticationPrompt prompt = new(0, false, "Wie lautet das Passwort? ");

		responder.Respond([prompt]);

		Assert.Equal(PASSWORD, prompt.Response);
	}

	[Fact]
	public void Respond_RefusesAFurtherPromptOfALaterRound_AndLeavesItUnanswered()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		responder.Respond([new AuthenticationPrompt(0, false, "Password: ")]);
		AuthenticationPrompt change = new(0, false, "Current password: ");

		SshAuthenticationException failure = Assert.Throws<SshAuthenticationException>(() => responder.Respond([change]));

		Assert.Null(change.Response);
		Assert.DoesNotContain(PASSWORD, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("Current password", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Respond_RefusesARoundWithSeveralPrompts_AndAnswersNoneOfThem()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		AuthenticationPrompt first = new(0, false, "Password: ");
		AuthenticationPrompt second = new(1, false, "Verification code: ");

		_ = Assert.Throws<SshAuthenticationException>(() => responder.Respond([first, second]));

		Assert.Null(first.Response);
		Assert.Null(second.Response);
	}

	[Fact]
	public void Respond_AcknowledgesARoundWithoutPrompts_WithoutUsingUpTheAnswer()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		AuthenticationPrompt prompt = new(0, false, "Password: ");

		responder.Respond([]);
		responder.Respond([prompt]);

		Assert.Equal(PASSWORD, prompt.Response);
	}

	[Fact]
	public void Respond_TypesThePasswordAtMostOnce_EvenWhenTheLibraryRunsTheMethodAgain()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		responder.Respond([new AuthenticationPrompt(0, false, "Password: ")]);
		AuthenticationPrompt again = new(0, false, "Password: ");

		_ = Assert.Throws<SshAuthenticationException>(() => responder.Respond([again]));

		Assert.Null(again.Response);
	}

	[Fact]
	public void Arguments_AreValidated()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);

		_ = Assert.Throws<ArgumentNullException>(() => new SshKeyboardInteractiveResponder(null!));
		_ = Assert.Throws<ArgumentNullException>(() => responder.Respond(null!));
	}
}
