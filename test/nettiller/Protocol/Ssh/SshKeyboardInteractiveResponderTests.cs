// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;
using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The rule that the account password answers the first prompt of a keyboard-interactive exchange and nothing after it.
/// </summary>
public sealed class SshKeyboardInteractiveResponderTests
{
	private const string PASSWORD = "nt-secret-password-4471";

	[Fact]
	public async Task Answer_AnswersTheFirstPrompt_WithThePassword_WhateverItSays()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		SshPromptRequest request = new()
		{
			HostName = "device.example",
			Port = 22,
			UserName = "netops",
			Round = new SshPromptRound { Prompts = [new SshPrompt("Wie lautet das Passwort? ", false)] },
		};

		IReadOnlyList<char[]>? answers = await responder.AnswerAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(PASSWORD, new string(Assert.Single(answers!)));
	}

	[Fact]
	public void Respond_RefusesAFurtherPromptOfALaterRound_AndAnswersNothing()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		_ = responder.Respond(1);

		SshAuthenticationException failure = Assert.Throws<SshAuthenticationException>(() => responder.Respond(1));

		Assert.DoesNotContain(PASSWORD, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Respond_RefusesARoundWithSeveralPrompts_AndKeepsTheAnswerUnused()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);

		_ = Assert.Throws<SshAuthenticationException>(() => responder.Respond(2));

		Assert.Equal(PASSWORD, new string(Assert.Single(responder.Respond(1))));
	}

	[Fact]
	public void Respond_AcknowledgesARoundWithoutPrompts_WithoutUsingUpTheAnswer()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);

		Assert.Empty(responder.Respond(0));

		Assert.Equal(PASSWORD, new string(Assert.Single(responder.Respond(1))));
	}

	[Fact]
	public void Respond_TypesThePasswordAtMostOnce_EvenWhenTheLibraryRunsTheMethodAgain()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);
		_ = responder.Respond(1);

		_ = Assert.Throws<SshAuthenticationException>(() => responder.Respond(1));
	}

	[Fact]
	public async Task Arguments_AreValidated()
	{
		SshKeyboardInteractiveResponder responder = new(PASSWORD);

		_ = Assert.Throws<ArgumentNullException>(() => new SshKeyboardInteractiveResponder(null!));
		_ = Assert.Throws<ArgumentOutOfRangeException>(() => responder.Respond(-1));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await responder.AnswerAsync(null!, TestContext.Current.CancellationToken));
	}
}
