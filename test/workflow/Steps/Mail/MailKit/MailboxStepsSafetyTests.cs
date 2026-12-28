// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>TLS, the secrets of a sign-in and the limits on what a server sends.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailboxStepsSafetyTests
{
	private const string TOKEN_VALUE = "zq9-access-token-value";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	// The connect function of the steps themselves. A server without TLS, with or without STARTTLS to offer, gets no sign-in
	[Theory]
	[InlineData("StartTls", "* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready")]
	[InlineData("StartTls", "* PREAUTH [CAPABILITY IMAP4rev1] already signed in")]
	[InlineData("StartTls", "* PREAUTH [CAPABILITY IMAP4rev1 STARTTLS] already signed in")]
	[InlineData("Implicit", "* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN] ready")]
	public async Task Searching_AServerWithoutTls_SendsNoSignIn(string mode, string greeting)
	{
		FakeImapServer server = new() { Greeting = greeting };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		Dictionary<string, string?> settings = MailboxHost.Connection("box", server.Port);
		settings["Connections:box:Tls"] = mode;
		using ServiceProvider provider = MailboxHost.Services(settings, static options => options.Timeout = TimeSpan.FromSeconds(10), plain: false)
			.BuildServiceProvider();

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.DoesNotContain("LOGIN", server.Received, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("AUTHENTICATE", server.Received, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("EXAMINE", server.Received, StringComparison.OrdinalIgnoreCase);
	}

	// A server repeats in its reply what it was sent. The step logs and fails with that reply, without the secret in any form
	[Theory]
	[InlineData("Basic", "AUTHENTICATE")]
	[InlineData("Basic", "SEARCH")]
	[InlineData("Basic", "FETCH")]
	[InlineData("Login", "LOGIN")]
	[InlineData("OAuth2", "AUTHENTICATE")]
	[InlineData("OAuth2", "SEARCH")]
	public async Task AServerThatRepeatsTheSecret_GetsItIntoNoFailureAndNoLog(string kind, string refused)
	{
		bool oauth2 = kind == "OAuth2";
		string[] forms = oauth2 ? TokenForms() : PasswordForms();
		string echo = string.Join(" and ", forms);
		string mechanisms = kind switch { "OAuth2" => "SASL-IR AUTH=XOAUTH2", "Login" => "", _ => "SASL-IR AUTH=PLAIN" };
		FakeImapServer server = new()
		{
			Greeting = $"* OK [CAPABILITY IMAP4rev1 {mechanisms}] ready",
			Capabilities = $"IMAP4rev1 {mechanisms}",
			Handle = async command =>
			{
				// MailKit tries LOGIN after a refused AUTHENTICATE
				if (command.Name != refused && !(refused == "AUTHENTICATE" && command.Name == "LOGIN"))
				{
					if (command.Name != "AUTHENTICATE")
					{
						return false;
					}

					await command.WriteAsync($"{command.Tag} OK done\r\n").ConfigureAwait(false);
					return true;
				}

				await command.WriteAsync($"{command.Tag} NO refused: {echo} end\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		ServiceCollection services = oauth2
			? MailboxStepsTests.OAuth2Services(server.Port, new FakeConnections(TOKEN_VALUE))
			: MailboxHost.Services(MailboxHost.Connection("box", server.Port));
		_ = services.AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(log).AddLogging();
		using ServiceProvider provider = services.BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => refused == "FETCH"
			? provider.Steps().ReadV1Async(new MailboxReadRequestV1("box", 3, 7), cancellationToken: Token)
			: (Task)provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Null(exception.InnerException);
		Assert.NotEmpty(log.Text);
		Assert.All(forms, form =>
		{
			Assert.DoesNotContain(form, exception.ToString(), StringComparison.Ordinal);
			Assert.DoesNotContain(form, log.Text, StringComparison.Ordinal);
		});

		// The reply to a command is kept, so that the reason can be read
		if (refused is "SEARCH" or "FETCH")
		{
			Assert.Contains("refused:", exception.Message, StringComparison.Ordinal);
		}
	}

	// A reply that is not IMAP can be quoted in pieces, so none of it is kept
	[Fact]
	public async Task AReplyThatIsNotImap_IsNotQuoted()
	{
		FakeImapServer server = new()
		{
			Handle = static async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await command.WriteAsync("* SEARCH ((zq9 \"mailbox\r\n").ConfigureAwait(false);
				await command.WriteAsync($"{command.Tag} OK done\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.DoesNotContain("zq9", exception.Message, StringComparison.Ordinal);
	}

	// Without the redaction there is no knowing whether the reply holds a secret
	[Fact]
	public async Task WhenTheSecretsOfTheConnectionCannotBeRead_TheReplyIsLeftOut()
	{
		FakeImapServer server = new()
		{
			Handle = static async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await command.WriteAsync($"{command.Tag} NO reply-of-the-server\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		ServiceCollection services = MailboxHost.Services(MailboxHost.Connection("box", server.Port));
		_ = services.AddSingleton<IConnectionRedactor>(new FailingRedactor());
		using ServiceProvider provider = services.BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.DoesNotContain("reply-of-the-server", exception.Message, StringComparison.Ordinal);
		Assert.Contains("left out", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Testing_AServerThatSendsTooMuch_SaysSo()
	{
		FakeImapServer server = new() { Greeting = "* OK " + new string('a', 2 * 1024 * 1024) };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, result.Reason);
	}

	[Theory]
	[InlineData("NO [AUTHENTICATIONFAILED]", ConnectionFailureReason.Unauthorized)]
	[InlineData("OK", ConnectionFailureReason.None)]
	public async Task Testing_AConnection_SaysWhetherTheSignInIsAccepted(string reply, ConnectionFailureReason expected)
	{
		FakeImapServer server = new()
		{
			Handle = async command =>
			{
				// MailKit tries LOGIN after a refused AUTHENTICATE
				if (command.Name is not ("AUTHENTICATE" or "LOGIN"))
				{
					return false;
				}

				if (command.Name == "AUTHENTICATE")
				{
					await command.WriteAsync("+ \r\n").ConfigureAwait(false);
					_ = await command.ReadLineAsync().ConfigureAwait(false);
				}

				await command.WriteAsync($"{command.Tag} {reply} {MailboxHost.PASSWORD}\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.Equal(expected, result.Reason);
		Assert.Equal(expected == ConnectionFailureReason.None, result.Succeeded);
		Assert.DoesNotContain("zq9", result.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Connections:box:Host", "mail.invalid", true, ConnectionFailureReason.Unreachable)]
	[InlineData("Connections:box:Tls", "None", true, ConnectionFailureReason.RequestRefused)]
	[InlineData("Connections:box:Tls", "StartTls", false, ConnectionFailureReason.RequestRefused)]
	public async Task Testing_AConnectionThatCannotBeUsed_SaysWhy(string setting, string value, bool plain, ConnectionFailureReason expected)
	{
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		Dictionary<string, string?> settings = MailboxHost.Connection("box", server.Port);
		settings[setting] = value;
		using ServiceProvider provider = MailboxHost.Services(settings, plain: plain).BuildServiceProvider();

		ConnectionTestResult result = await TestAsync(provider).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.Equal(expected, result.Reason);
		Assert.DoesNotContain("LOGIN", server.Received, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("AUTHENTICATE", server.Received, StringComparison.OrdinalIgnoreCase);
	}

	// The server offers far more than the limit; what it got to send is the limit and what the sockets buffer
	[Theory]
	[InlineData("* SEARCH", " 1234567")]
	[InlineData("* OK", " again\r\n* OK")]
	[InlineData("* 1 FETCH (UID 3 BODYSTRUCTURE ", "((((((((")]
	public async Task AReplyThatDoesNotEnd_StopsTheStepAtTheLimit(string start, string piece)
	{
		const long OFFERED = 512L * 1024 * 1024;
		FakeImapServer server = new()
		{
			Handle = async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				string block = string.Concat(Enumerable.Repeat(piece, 65536 / piece.Length));
				await command.WriteAsync(start).ConfigureAwait(false);
				for (long sent = 0; sent < OFFERED; sent += block.Length)
				{
					await command.WriteAsync(block).ConfigureAwait(false);
				}

				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost
			.Services(MailboxHost.Connection("box", server.Port), static options => options.MaxMessageBytes = 1024)
			.BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("more than the step reads", exception.Message, StringComparison.Ordinal);
		Assert.InRange(server.BytesSent, 1, 64L * 1024 * 1024);
	}

	// A literal is announced with its size. Nothing of that size may be set aside before the bytes arrive
	[Theory]
	[InlineData("FETCH", "* 1 FETCH (UID 3 BODY[]<0> {1500000000}\r\nabc")]
	[InlineData("FETCH", "* 1 FETCH (UID 3 ENVELOPE (NIL {1500000000}\r\nabc")]
	[InlineData("SEARCH", "* LIST () \"/\" {1500000000}\r\nabc")]
	public async Task ALiteralThatAnnouncesGigabytes_SetsNothingAside(string command, string reply)
	{
		FakeImapServer server = new()
		{
			Handle = async received =>
			{
				if (received.Name != command)
				{
					return false;
				}

				await received.WriteAsync(reply).ConfigureAwait(false);
				await received.WriteAsync($"\r\n{received.Tag} OK done\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost
			.Services(MailboxHost.Connection("box", server.Port), static options => options.Timeout = TimeSpan.FromSeconds(3))
			.BuildServiceProvider();
		long before = GC.GetTotalAllocatedBytes(precise: true);

		_ = await Assert.ThrowsAsync<StepFailureException>(() => command == "FETCH"
			? provider.Steps().ReadV1Async(new MailboxReadRequestV1("box", 3, 7), cancellationToken: Token)
			: (Task)provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		// Other tests allocate at the same time, far less than what was announced
		Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, 700L * 1024 * 1024);
	}

	private sealed class FailingRedactor : IConnectionRedactor
	{
		public ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
			=> ValueTask.FromException<IConnectionRedaction>(new InvalidOperationException("The secret cannot be read."));
	}

	private static async Task<ConnectionTestResult> TestAsync(ServiceProvider provider)
	{
		IConnectionSource source = provider.GetRequiredService<IConnectionSource>();
		ConnectionDefinition connection = await source.GetForStepAsync("box", "Connections/Test", Token).ConfigureAwait(false);
		IConnectionTester tester = Assert.Single(provider.GetServices<IConnectionTester>(), static candidate => candidate.Type == "imap");
		return await tester.TestAsync(connection, Token).ConfigureAwait(false);
	}

	// As it is, as the quoted string of LOGIN, and as the LOGIN and PLAIN mechanisms encode it
	private static string[] PasswordForms() =>
	[
		MailboxHost.PASSWORD,
		MailboxHost.PASSWORD.Replace("\"", "\\\"", StringComparison.Ordinal),
		Convert.ToBase64String(Encoding.UTF8.GetBytes(MailboxHost.PASSWORD)),
		Convert.ToBase64String(Encoding.UTF8.GetBytes($"\0alice\0{MailboxHost.PASSWORD}")),
	];

	private static string[] TokenForms() =>
	[
		TOKEN_VALUE,
		Convert.ToBase64String(Encoding.UTF8.GetBytes(TOKEN_VALUE)),
		Convert.ToBase64String(Encoding.UTF8.GetBytes($"user=alice\u0001auth=Bearer {TOKEN_VALUE}\u0001\u0001")),
	];
}
