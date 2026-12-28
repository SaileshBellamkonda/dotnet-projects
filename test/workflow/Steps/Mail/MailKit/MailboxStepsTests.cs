// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Connections;
using GoldBull.Workflow.Attributes;
using GoldBull.Workflow.Store;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>The registration of the mailbox steps and what they do with a request, against a scripted server.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MailboxStepsTests
{
	// A short message as a server would hold it
	private const string MESSAGE = "From: sender@example.test\r\nSubject: Report\r\nContent-Type: text/plain\r\n\r\nAll is well.\r\n";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData(nameof(MailKitMailboxOptions.MaxSearchResults), 0)]
	[InlineData(nameof(MailKitMailboxOptions.MaxSearchResults), 10_001)]
	[InlineData(nameof(MailKitMailboxOptions.MaxMessageBytes), 0)]
	[InlineData(nameof(MailKitMailboxOptions.MaxMessageBytes), int.MaxValue)]
	[InlineData(nameof(MailKitMailboxOptions.MaxBodyCharacters), 0)]
	[InlineData(nameof(MailKitMailboxOptions.Timeout), 0)]
	public void Starting_WithALimitThatCannotBeUsed_IsRefused(string limit, int value)
	{
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", 1), options =>
		{
			switch (limit)
			{
				case nameof(MailKitMailboxOptions.MaxSearchResults):
					options.MaxSearchResults = value;
					break;
				case nameof(MailKitMailboxOptions.MaxMessageBytes):
					options.MaxMessageBytes = value;
					break;
				case nameof(MailKitMailboxOptions.MaxBodyCharacters):
					options.MaxBodyCharacters = value;
					break;
				default:
					options.Timeout = TimeSpan.FromSeconds(value);
					break;
			}
		}).BuildServiceProvider();

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => Start(provider));

		Assert.Contains(limit, exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("tenant-a")]
	public void Starting_WithoutTheConnectionServices_IsRefused(string? serviceKey)
	{
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(builder => builder.AddMailKitMailboxSteps(serviceKey));
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException atStart = Assert.Throws<OptionsValidationException>(() => Start(provider));
		OptionsValidationException atResolve = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<IMailboxSteps>(serviceKey));

		Assert.Contains("AddConnections", atStart.Message, StringComparison.Ordinal);
		Assert.Contains("AddConnections", atResolve.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Registering_UnderTwoKeys_AddsOneImapTester()
	{
		ServiceCollection services = MailboxHost.Services(MailboxHost.Connection("box", 1));
		_ = services.AddWorkflowWorker(static builder => builder.AddMailKitMailboxSteps("tenant-a").AddMailKitMailboxSteps("tenant-a"));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Null(Record.Exception(() => Start(provider)));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "imap");
		Assert.NotNull(provider.GetRequiredKeyedService<IMailboxSteps>("tenant-a"));
	}

	// The step name the engine gives is what AllowedSteps of the connection is asked about, and the results are read back from the history
	[Fact]
	public async Task AWorkflow_SearchesAndReads_ThroughAConnectionThatAdmitsTheSteps()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		FakeImapServer server = new() { Handle = static command => AnswerFetchAsync(command, MESSAGE) };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		Dictionary<string, string?> settings = MailboxHost.Connection("box", server.Port);
		settings["Connections:box:AllowedSteps:0"] = "Email/*";
		ServiceCollection services = MailboxHost.Services(settings);
		_ = services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		_ = services.AddWorkflowWorker(static builder => builder.AddAnnotatedWorkflowsFrom(typeof(FindAndReadWorkflow)));

		WorkflowSnapshot state = await RunAsync(services, "Mail/FindAndRead", limit.Token).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, state.Status);
		Assert.Contains("4,3|7|Report|All is well.", state.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AHostWithoutTheRegistration_FailsTheStepAsUnregistered()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(60));
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		ServiceCollection services = new();
		_ = services.AddInMemoryWorkflowStore(static options => options.HubName = "default");
		_ = services.AddWorkflowWorker(static builder => builder.AddMailKitEmailSteps().AddAnnotatedWorkflowsFrom(typeof(FindAndReadWorkflow)));

		WorkflowSnapshot state = await RunAsync(services, "Mail/FindAndRead", limit.Token).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Failed, state.Status);
		Assert.Contains("No StepDefinition named 'Email/Search'", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Equal(0, server.Connections);
	}

	[Theory]
	[InlineData(null, 100, 5_000)]
	[InlineData(3, 100, 3)]
	[InlineData(100_000, 100, 5_000)]
	[InlineData(null, 7, 6)]
	public async Task Searching_ReturnsNoMoreThanTheLimit_TheNewestFirst(int? requested, int allowed, int matching)
	{
		string uids = string.Join(' ', Enumerable.Range(1, matching));
		FakeImapServer server = new()
		{
			Handle = async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await command.WriteAsync($"* SEARCH {uids}\r\n{command.Tag} OK done\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port), options => options.MaxSearchResults = allowed)
			.BuildServiceProvider();

		MailboxSearchResultV1 result = await provider.Steps()
			.SearchV1Async(new MailboxSearchRequestV1("box", MaxResults: requested), cancellationToken: Token)
			.ConfigureAwait(true);

		int expected = Math.Min(matching, Math.Min(requested ?? allowed, allowed));
		Assert.Equal(Enumerable.Range(matching - expected + 1, expected).Reverse().Select(static uid => (uint)uid), result.Uids);
		Assert.Equal(matching > expected, result.Truncated);
		Assert.Equal(7u, result.UidValidity);
	}

	// A compact set of four billion UIDs takes a few bytes on the wire
	[Fact]
	public async Task Searching_WhenTheServerNamesBillionsOfMatches_Fails()
	{
		FakeImapServer server = new()
		{
			Capabilities = "IMAP4rev1 AUTH=PLAIN ESEARCH",
			Greeting = "* OK [CAPABILITY IMAP4rev1 AUTH=PLAIN ESEARCH] ready",
			Handle = static async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await command.WriteAsync($"* ESEARCH (TAG \"{command.Tag}\") UID ALL 1:4294967294\r\n{command.Tag} OK done\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("folder", "IN\r\nBOX")]
	[InlineData("folder", "*")]
	[InlineData("folder", "a%")]
	[InlineData("folder", " ")]
	[InlineData("from", "a\r\nb")]
	[InlineData("to", "a\0b")]
	[InlineData("subject", "a\nb")]
	[InlineData("text", "a\rb")]
	[InlineData("results", "0")]
	public async Task Searching_WithAValueThatCannotBeUsed_MakesNoConnection(string member, string value)
	{
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();
		MailboxSearchRequestV1 request = member switch
		{
			"folder" => new MailboxSearchRequestV1("box", value),
			"from" => new MailboxSearchRequestV1("box", From: value),
			"to" => new MailboxSearchRequestV1("box", To: value),
			"subject" => new MailboxSearchRequestV1("box", Subject: value),
			"text" => new MailboxSearchRequestV1("box", Text: value),
			_ => new MailboxSearchRequestV1("box", MaxResults: int.Parse(value, CultureInfo.InvariantCulture)),
		};

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().SearchV1Async(request, cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(0, server.Connections);
	}

	[Theory]
	[InlineData(0u, 7u, null)]
	[InlineData(3u, 0u, null)]
	[InlineData(3u, 7u, 0)]
	public async Task Reading_WithAValueThatCannotBeUsed_MakesNoConnection(uint uid, uint uidValidity, int? maxBodyCharacters)
	{
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		_ = await Assert.ThrowsAsync<StepFailureException>(() => provider.Steps().ReadV1Async(
			new MailboxReadRequestV1("box", uid, uidValidity, MaxBodyCharacters: maxBodyCharacters), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(0, server.Connections);
	}

	// The UID would name another message, so nothing is fetched
	[Fact]
	public async Task Reading_WhenTheUidValidityChanged_FetchesNothing()
	{
		FakeImapServer server = new() { UidValidity = 8 };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().ReadV1Async(new MailboxReadRequestV1("box", 3, 7), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("UID validity", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("FETCH", server.Received, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Reading_AMessageWithoutAnyContent_Fails()
	{
		FakeImapServer server = new() { Handle = static command => AnswerFetchAsync(command, string.Empty) };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().ReadV1Async(new MailboxReadRequestV1("box", 3, 7), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("cannot be read as MIME", exception.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Connections:box:Type", "smtp")]
	[InlineData("Connections:box:Tls", "None")]
	[InlineData("Connections:box:Tls", "Auto")]
	[InlineData("Connections:box:Port", "70000")]
	[InlineData("Connections:box:Auth:Kind", "Bearer")]
	[InlineData("Connections:box:Auth:UserName", null)]
	[InlineData("Connections:box:Auth:Password", null)]
	[InlineData("Connections:box:Host", null)]
	[InlineData("Connections:box:AllowedSteps:0", "Other/*")]
	public async Task Searching_WithAConnectionThatCannotBeUsed_MakesNoConnection(string setting, string? value)
	{
		FakeImapServer server = new();
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		Dictionary<string, string?> settings = MailboxHost.Connection("box", server.Port);
		settings[setting] = value;
		using ServiceProvider provider = MailboxHost.Services(settings).BuildServiceProvider();

		_ = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Equal(0, server.Connections);
	}

	// A token the server refuses is replaced once, on a new connection
	[Fact]
	public async Task Searching_WithAnOAuth2ConnectionWhoseTokenIsRefused_SignsInWithANewOne()
	{
		int attempts = 0;
		FakeImapServer server = new()
		{
			Greeting = "* OK [CAPABILITY IMAP4rev1 SASL-IR AUTH=XOAUTH2] ready",
			Capabilities = "IMAP4rev1 SASL-IR AUTH=XOAUTH2",
			Handle = async command =>
			{
				if (command.Name != "AUTHENTICATE" || Interlocked.Increment(ref attempts) > 1)
				{
					return command.Name == "AUTHENTICATE" && await AcceptAsync(command).ConfigureAwait(false);
				}

				await command.WriteAsync($"{command.Tag} NO [AUTHENTICATIONFAILED] expired\r\n").ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = OAuth2Services(server.Port, new FakeConnections("first-token", "second-token")).BuildServiceProvider();

		MailboxSearchResultV1 result = await provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token).ConfigureAwait(true);

		Assert.Equal([4u, 3u], result.Uids);
		Assert.Equal(2, server.Connections);
		Assert.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes("user=alice\u0001auth=Bearer second-token\u0001\u0001")), server.Received, StringComparison.Ordinal);
		Assert.DoesNotContain("LOGIN", server.Received, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Searching_WhenTheCallerCancels_Throws()
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		FakeImapServer server = new()
		{
			Handle = async command =>
			{
				if (command.Name != "SEARCH")
				{
					return false;
				}

				await cancel.CancelAsync().ConfigureAwait(false);
				return true;
			},
		};
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost.Services(MailboxHost.Connection("box", server.Port)).BuildServiceProvider();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: cancel.Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Searching_WhenTheServerDoesNotAnswer_FailsAfterTheTimeout()
	{
		FakeImapServer server = new() { Handle = static command => Task.FromResult(command.Name == "SEARCH") };
		await using ConfiguredAsyncDisposable serverScope = server.ConfigureAwait(true);
		using ServiceProvider provider = MailboxHost
			.Services(MailboxHost.Connection("box", server.Port), static options => options.Timeout = TimeSpan.FromSeconds(2))
			.BuildServiceProvider();

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(
			() => provider.Steps().SearchV1Async(new MailboxSearchRequestV1("box"), cancellationToken: Token)).ConfigureAwait(true);

		Assert.Contains("in time", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Answers a <c>FETCH</c> of a whole message with <paramref name="message"/>.</summary>
	internal static async Task<bool> AnswerFetchAsync(FakeImapServer.Command command, string message)
	{
		if (command.Name != "FETCH")
		{
			return false;
		}

		string uid = command.Line.Split(' ')[3];
		await command.WriteAsync($"* 1 FETCH (UID {uid} BODY[]<0> {{{Encoding.UTF8.GetByteCount(message)}}}\r\n{message})\r\n{command.Tag} OK done\r\n")
			.ConfigureAwait(false);
		return true;
	}

	/// <summary>The mailbox steps over one connection that signs in with the tokens of <paramref name="tokens"/>.</summary>
	internal static ServiceCollection OAuth2Services(int port, FakeConnections tokens)
	{
		Dictionary<string, string?> settings = MailboxHost.Connection("box", port);
		settings["Connections:box:Auth:Kind"] = "OAuth2";
		settings["Connections:box:Auth:Password"] = null;
		ServiceCollection services = MailboxHost.Services(settings);
		_ = services.AddSingleton<IConnectionAccessTokenProvider>(tokens);
		return services;
	}

	private static async Task<bool> AcceptAsync(FakeImapServer.Command command)
	{
		await command.WriteAsync($"{command.Tag} OK done\r\n").ConfigureAwait(false);
		return true;
	}

	private static void Start(ServiceProvider provider) => provider.GetRequiredService<IStartupValidator>().Validate();

	private static async Task<WorkflowSnapshot> RunAsync(ServiceCollection services, string workflow, CancellationToken cancellationToken)
	{
		_ = services.AddWorkflowClient();
		ServiceProvider provider = services.BuildServiceProvider();
		await using ConfiguredAsyncDisposable scope = provider.ConfigureAwait(false);
		WorkflowWorker worker = provider.GetRequiredService<WorkflowWorker>();
		WorkflowClient client = provider.GetRequiredService<WorkflowClient>();
		await worker.StartAsync(cancellationToken).ConfigureAwait(false);
		WorkflowInstanceId started = await client.StartWorkflowAsync(workflow, "V1", new FindInput(), cancellationToken).ConfigureAwait(false);
		WorkflowSnapshot? state = await client
			.WaitForCompletionAsync(started.InstanceId, executionId: null, TimeSpan.FromSeconds(30), cancellationToken)
			.ConfigureAwait(false);
		await worker.StopAsync(forced: true, cancellationToken).ConfigureAwait(false);
		return state ?? throw new InvalidOperationException("The workflow did not finish.");
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Deserialized by the engine.")]
	private sealed record FindInput : BaseInput;

	private sealed record FindResult : BaseResult
	{
		public string? Seen { get; init; }
	}

	[SuppressMessage("Performance", "CA1812", Justification = "Found by reflection over its attribute.")]
	[Workflow(Name = "Mail/FindAndRead", Version = "V1")]
	private sealed class FindAndReadWorkflow : WorkflowBase<FindInput, FindResult>
	{
		protected override async Task<FindResult> ExecuteAsync(WorkflowRunContext context, FindInput input)
		{
			IMailboxSteps mailbox = context.CreateClient<IMailboxSteps>();
			MailboxSearchResultV1 found = await mailbox.SearchV1Async(new MailboxSearchRequestV1("box")).ConfigureAwait(true);
			MailboxMessageV1 message = await mailbox.ReadV1Async(new MailboxReadRequestV1("box", found.Uids[0], found.UidValidity)).ConfigureAwait(true);
			return new FindResult { Seen = $"{string.Join(',', found.Uids)}|{found.UidValidity}|{message.Subject}|{message.Body?.Trim()}" };
		}
	}
}
