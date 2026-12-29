// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Connections;
using GoldBull.Workflow.Steps.Mail.Internal;

using Microsoft.Extensions.Options;

using SmtpClient = MailKit.Net.Smtp.SmtpClient;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>Signing in with the token of a connection, and what keeps the token from going out unprotected.</summary>
/// <remarks>
/// No test has a certificate that a client trusts, and the sender takes none that it does not trust. So the sign-in itself is
/// run by a sender whose connect function does not start TLS; what the registration builds is tested up to <c>STARTTLS</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailKitOAuth2Tests
{
	private const string FIRST_TOKEN = "first-access-token";
	private const string SECOND_TOKEN = "second-access-token";
	private const string USER = "workflows@example.com";
	private const string SERVICE_KEY = "tenant-a";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void Starting_WithEverythingAConnectionNeeds_Succeeds(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey, static settings => settings.UseSSL = true);

		Assert.Null(Record.Exception(() => Start(provider)));
		Assert.NotNull(provider.GetRequiredKeyedService<IEmailSteps>(serviceKey));
	}

	[Theory]
	[InlineData(null, "UseSSL")]
	[InlineData(SERVICE_KEY, "UseSSL")]
	[InlineData(null, "UserName")]
	[InlineData(null, "Credential")]
	[InlineData(null, "AddConnections")]
	public void Starting_WithSomethingAConnectionNeedsMissing_IsRefused(string? serviceKey, string missing)
	{
		using ServiceProvider provider = Register(
			serviceKey,
			settings =>
			{
				settings.UseSSL = missing != "UseSSL";
				settings.Credential = missing == "Credential" ? new NetworkCredential("user", "secret") : null;
			},
			options => options.UserName = missing == "UserName" ? " " : USER,
			missing == "AddConnections" ? null : new FakeConnections(FIRST_TOKEN));

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Start(provider));

		Assert.Contains(missing, string.Join(' ', exception.Failures), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("UseSSL")]
	[InlineData("AddConnections")]
	public void Constructing_WithAConnectionThatCannotBeUsed_IsRefused(string missing)
	{
		FakeConnections? connections = missing == "AddConnections" ? null : new FakeConnections(FIRST_TOKEN);

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new MailKitEmailSteps(
			new SmtpSettings { Host = "smtp.example.test", UseSSL = missing != "UseSSL" },
			new MailKitEmailOptions { OAuth2Connection = FakeConnections.NAME, UserName = USER },
			connections, connections, logger: null, meterFactory: null));

		Assert.Contains(missing, exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Sending_ToAServerWithoutStartTls_SendsNothingAndNoToken()
	{
		SmtpTestServer server = new(acceptedTokens: [FIRST_TOKEN]);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		using ServiceProvider provider = Register(
			serviceKey: null,
			settings =>
			{
				settings.Host = "127.0.0.1";
				settings.Port = server.Port;
				settings.UseSSL = true;
			},
			log: log);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.GetRequiredService<IEmailSteps>().SendEmailV2Async(Request(), cancellationToken: Token)).ConfigureAwait(true);

		Assert.DoesNotContain(server.Commands, static command => command.StartsWith("AUTH", StringComparison.OrdinalIgnoreCase)
			|| command.StartsWith("MAIL", StringComparison.OrdinalIgnoreCase));
		AssertHoldsNoToken(failure.ToString() + log.Text);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Sending_WithAConnection_SignsInWithItsTokenAndDelivers(bool version1)
	{
		SmtpTestServer server = new(acceptedTokens: [FIRST_TOKEN]);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		FakeConnections connections = new(FIRST_TOKEN);
		connections.AllowedSteps = ["Email/SendNotification"];
		MailKitEmailSteps steps = OverPlainText(server, connections);

		if (version1)
		{
			await steps.SendEmailV1Async(
				new EmailNotificationDataV1("sender@example.com", ["one@example.com"], "Subject", "Body"), Context("Email/SendNotification"), Token)
				.ConfigureAwait(true);
		}
		else
		{
			await steps.SendEmailV2Async(Request(), Context("Email/SendNotification"), Token).ConfigureAwait(true);
		}

		Assert.Single(server.Messages);
		string command = Assert.Single(server.Commands, static command => command.StartsWith("AUTH XOAUTH2 ", StringComparison.Ordinal));
		Assert.Equal($"user={USER}\u0001auth=Bearer {FIRST_TOKEN}\u0001\u0001", Encoding.UTF8.GetString(Convert.FromBase64String(command[13..])));
		Assert.Equal([null], connections.Requests);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("Email/SendNotification")]
	public async Task Sending_FromAStepThatMayNotUseTheConnection_SendsNothing(string? stepName)
	{
		SmtpTestServer server = new(acceptedTokens: [FIRST_TOKEN]);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		FakeConnections connections = new(FIRST_TOKEN);
		connections.AllowedSteps = ["Other/Step"];
		MailKitEmailSteps steps = OverPlainText(server, connections);

		await Assert.ThrowsAsync<StepFailureException>(
			() => steps.SendEmailV2Async(Request(), stepName is null ? null : Context(stepName), Token)).ConfigureAwait(true);

		Assert.Empty(connections.Requests);
		Assert.Equal(0, await server.CountConnectionsAsync(Token).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Sending_WithARefusedToken_AsksForANewOneOnce(bool challenge)
	{
		SmtpTestServer server = new(acceptedTokens: [SECOND_TOKEN], challengeRefusedToken: challenge);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		FakeConnections connections = new(FIRST_TOKEN, SECOND_TOKEN);
		MailKitEmailSteps steps = OverPlainText(server, connections);

		await steps.SendEmailV2Async(Request(), cancellationToken: Token).ConfigureAwait(true);

		Assert.Single(server.Messages);
		Assert.Equal([null, FIRST_TOKEN], connections.Requests);
	}

	[Fact]
	public async Task Sending_WithARefusedTokenAndAServerThatHangsUp_SignsInOnANewConnection()
	{
		SmtpTestServer server = new(acceptedTokens: [SECOND_TOKEN], hangUpAfterRefusal: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		MailKitEmailSteps steps = OverPlainText(server, new FakeConnections(FIRST_TOKEN, SECOND_TOKEN));

		await steps.SendEmailV2Async(Request(), cancellationToken: Token).ConfigureAwait(true);

		Assert.Single(server.Messages);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Sending_WithEveryTokenRefused_FailsAfterTheSecondAndShowsNeither(bool challenge)
	{
		SmtpTestServer server = new(acceptedTokens: [], challengeRefusedToken: challenge);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using RecordingLoggerFactory log = new();
		FakeConnections connections = new(FIRST_TOKEN, SECOND_TOKEN);
		MailKitEmailSteps steps = OverPlainText(server, connections, log);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.SendEmailV2Async(Request(), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal([null, FIRST_TOKEN], connections.Requests);
		Assert.Empty(server.Messages);
		// The server repeated what it was sent, so this is the reply with the secrets taken out
		Assert.Contains("***", failure.Message, StringComparison.Ordinal);
		Assert.NotEmpty(log.Text);
		AssertHoldsNoToken(failure.ToString() + log.Text);
	}

	[Fact]
	public async Task Sending_WithACredential_SignsInAndDelivers()
	{
		SmtpTestServer server = new(offerSignIn: true);
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		MailKitEmailSteps steps = new(
			new SmtpSettings { Host = "127.0.0.1", Port = server.Port, UseSSL = true, Credential = new NetworkCredential("user", "secret") },
			new MailKitEmailOptions(), connections: null, tokens: null, logger: null, meterFactory: null)
		{
			Connect = PlainText(server),
		};

		await steps.SendEmailV2Async(Request(), cancellationToken: Token).ConfigureAwait(true);

		Assert.Single(server.Messages);
		Assert.Contains(server.Commands, static command => command.StartsWith("AUTH PLAIN ", StringComparison.Ordinal));
	}

	private static EmailNotificationDataV2 Request() => new("sender@example.com", ["one@example.com"], "Subject", "Body");

	private static StepRunContext Context(string stepName)
		=> new() { Instance = new WorkflowInstanceId { InstanceId = "test" }, StepName = stepName };

	private static Func<SmtpClient, CancellationToken, Task> PlainText(SmtpTestServer server)
		=> (client, cancellationToken) => client.ConnectAsync("127.0.0.1", server.Port, global::MailKit.Security.SecureSocketOptions.None, cancellationToken);

	private static MailKitEmailSteps OverPlainText(SmtpTestServer server, FakeConnections connections, RecordingLoggerFactory? log = null)
		=> new(
			new SmtpSettings { Host = "127.0.0.1", Port = server.Port, UseSSL = true },
			new MailKitEmailOptions { OAuth2Connection = FakeConnections.NAME, UserName = USER },
			connections, connections, ((ILoggerFactory?)log)?.CreateLogger<MailKitEmailSteps>(), meterFactory: null)
		{
			Connect = PlainText(server),
		};

	private static void AssertHoldsNoToken(string text)
	{
		foreach (string token in (string[])[FIRST_TOKEN, SECOND_TOKEN])
		{
			Assert.DoesNotContain(token, text, StringComparison.Ordinal);
			Assert.DoesNotContain(Convert.ToBase64String(Encoding.UTF8.GetBytes(token)), text, StringComparison.Ordinal);
			Assert.DoesNotContain(
				Convert.ToBase64String(Encoding.UTF8.GetBytes($"user={USER}\u0001auth=Bearer {token}\u0001\u0001")), text, StringComparison.Ordinal);
		}
	}

	private static void Start(ServiceProvider provider) => provider.GetService<IStartupValidator>()?.Validate();

	private static ServiceProvider Register(
		string? serviceKey, Action<SmtpSettings> settings, Action<MailKitEmailOptions>? options = null, FakeConnections? connections = null,
		RecordingLoggerFactory? log = null)
	{
		// A call that passes no fake and configures the options means a host without the connection services
		connections ??= options is null ? new FakeConnections(FIRST_TOKEN) : null;
		ServiceCollection services = [];
		string name = serviceKey ?? Options.DefaultName;
		services.Configure<SmtpSettings>(name, value =>
		{
			value.Host = "smtp.example.test";
			settings(value);
		});
		services.Configure<MailKitEmailOptions>(name, value =>
		{
			value.OAuth2Connection = FakeConnections.NAME;
			value.UserName = USER;
			options?.Invoke(value);
		});
		if (connections is not null)
		{
			services.AddSingleton<IConnectionSource>(connections);
			services.AddSingleton<IConnectionAccessTokenProvider>(connections);
		}

		if (log is not null)
		{
			services.AddSingleton<ILoggerFactory>(log);
			services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		}

		RecordingStepWorkerBuilder builder = new(services);
		builder.AddMailKitEmailSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
