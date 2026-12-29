// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Authentication;
using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>A plug-in that throws fails the request and leaves a log record, without what its exception says.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PluginFailureLogTests : IDisposable
{
	private const string USER = AuthServer.USER;
	private const string MARKER = "secret-detail-marker";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PluginFailureLogTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("method")]
	[InlineData("authentication policy")]
	[InlineData("attempt guard")]
	[InlineData("login authorization")]
	[InlineData("administrator check")]
	[Trait("Case", "TC-SRVAUTH-003")]
	public async Task PluginThatThrows_IsLoggedByItsPartAndErrorType(string part)
	{
		using RecordingLoggerFactory log = new();
		Throwing thrown = new(part);
		SshServerAuthenticationSettings settings = new()
		{
			Methods = [thrown],
			Policy = part == "authentication policy" ? thrown : null,
			Guard = part == "attempt guard" ? thrown : null,
			AuthorizeLogin = part == "login authorization" ? static (_, _, _) => throw new InvalidOperationException(MARKER) : null,
			IsAdministrator = part == "administrator check" ? static _ => throw new InvalidOperationException(MARKER) : static _ => false,
			Logger = log.CreateLogger("test"),
		};
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(_ => settings, Token);

		// A guard that fails ends the connection; everything else answers with a failure.
		if (part == "attempt guard")
		{
			await session.Client.SendRequestAsync(USER, "word", [], Token);
			_ = await Replies.DisconnectedAsync(session.Client, Token);
		}
		else
		{
			Replies.Failure(await session.Client.AuthenticateAsync(USER, "word", [], Token));
		}

		await Waiting.UntilAsync(() => log.Entries.Any(entry => entry.Message.Contains(part, StringComparison.Ordinal)), Token);
		Assert.Contains(log.Entries, entry => entry.Message.Contains(part, StringComparison.Ordinal)
			&& entry.Message.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
		Assert.All(log.Entries, static entry => Assert.DoesNotContain(MARKER, entry.Everything, StringComparison.Ordinal));
	}

	// The built-in method turns the failure of its authenticator into a rejection, so it logs it itself.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-003")]
	public async Task AuthenticatorThatThrows_IsLoggedByTheInteractiveMethod()
	{
		using RecordingLoggerFactory log = new();
		SshServerAuthenticationSettings settings = new()
		{
			Methods =
			[
				new SshServerInteractiveMethod(
					new Prompter(static (_, _) => throw new InvalidOperationException(MARKER)),
					TimeSpan.Zero,
					TimeProvider.System,
					log.CreateLogger("test")),
			],
			IsAdministrator = static _ => false,
		};
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(_ => settings, Token);

		Replies.Failure(await session.Client.AuthenticateAsync(USER, "keyboard-interactive", Requests.Interactive(), Token));

		Assert.Contains(log.Entries, static entry => entry.Message.Contains("interactive authenticator", StringComparison.Ordinal));
		Assert.All(log.Entries, static entry => Assert.DoesNotContain(MARKER, entry.Everything, StringComparison.Ordinal));
	}

	// A method that throws, or one of the other plug-ins while the method passes.
	private sealed class Throwing(string part) : ISshServerAuthenticationMethod, ISshAuthenticationPolicy, ISshAttemptGuard
	{
		public string Name => "word";

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default) =>
			part == "method"
				? throw new InvalidOperationException(MARKER)
				: ValueTask.FromResult(new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted });

		public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(
			string userName,
			EndPoint? remoteEndPoint,
			CancellationToken cancellationToken = default) => throw new InvalidOperationException(MARKER);

		public ValueTask<SshAttemptVerdict> CheckAsync(SshAuthenticationAttempt attempt, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException(MARKER);

		public ValueTask RecordAsync(
			SshAuthenticationAttempt attempt,
			SshServerAuthenticationDecision outcome,
			CancellationToken cancellationToken = default) => throw new InvalidOperationException(MARKER);
	}
}
