// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What a whole run of authentication leaves behind: its failure and its log.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class AuthenticationFlowTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AuthenticationFlowTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-015")]
	public async Task Passwords_AreInNoLogAndNoError()
	{
		const string PASSWORD = "wrong-secret-1";
		const string NEW_PASSWORD = "new-secret-2";
		PasswordProviderDouble provider = new(PASSWORD, NEW_PASSWORD);
		using RecordingLoggerFactory log = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, register: services => services.AddSingleton<ILoggerFactory>(log));
		int passwordRequests = 0;
		Task<SshConnection> serving = server.AcceptAsync(
			request => request is { MethodName: "password" } && passwordRequests++ == 0
				? [SshAuthenticationMessages.PasswordChangeRequest("Your password has expired.")]
				: [SshAuthenticationMessages.Failure(["password"], partialSuccess: false)],
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshPasswordAuthenticationMethod(provider));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(identity, Token));

		foreach (string text in log.Entries.Select(static entry => entry.Message).Append(failure.ToString()))
		{
			Assert.DoesNotContain(PASSWORD, text, StringComparison.Ordinal);
			Assert.DoesNotContain(NEW_PASSWORD, text, StringComparison.Ordinal);
		}

		Assert.True(provider.AllOverwritten);
		Assert.False(serving.IsCompletedSuccessfully);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-026")]
	public async Task ServerThatOffersOnlyAMethodTheCallerLacks_IsReported()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		int methodMessages = 0;
		Task<SshConnection> serving = server.AcceptAsync(
			request =>
			{
				methodMessages += request is null ? 1 : 0;

				return [SshAuthenticationMessages.Failure(["keyboard-interactive"], partialSuccess: false)];
			},
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new PasswordMethod(TestServer.PASSWORD));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(identity, Token));

		Assert.Equal(["keyboard-interactive"], failure.RemainingMethods);
		Assert.Equal(0, methodMessages);
		Assert.DoesNotContain("keyboard-interactive", server.AuthenticationRequests);
		Assert.False(serving.IsCompletedSuccessfully);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-030")]
	public async Task Answers_AreInNoLogAndNoError()
	{
		const string ANSWER = "one-time-code-918273";
		using RecordingLoggerFactory log = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector, register: services => services.AddSingleton<ILoggerFactory>(log));
		SshPromptRound round = new() { Prompts = [new SshPrompt("Code: ", Echo: false)] };
		int requests = 0;
		Task<SshConnection> serving = server.AcceptAsync(
			request => request is { MethodName: "keyboard-interactive" } && requests++ == 0
				? [SshAuthenticationMessages.InformationRequest(round)]
				: [SshAuthenticationMessages.Failure(["keyboard-interactive"], partialSuccess: false)],
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshKeyboardInteractiveAuthenticationMethod(new PromptHandlerDouble(ANSWER)));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(identity, Token));

		Assert.All(
			log.Entries.Select(static entry => entry.Message).Append(failure.ToString()),
			static text => Assert.DoesNotContain(ANSWER, text, StringComparison.Ordinal));
		Assert.False(serving.IsCompletedSuccessfully);
	}

	public void Dispose() => _timeout.Dispose();
}
