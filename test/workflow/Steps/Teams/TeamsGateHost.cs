// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>A request as the service of the stub received it.</summary>
/// <param name="Method">The method.</param>
/// <param name="Address">The address.</param>
/// <param name="Body">The body.</param>
internal sealed record TeamsCall(HttpMethod Method, Uri Address, JsonNode Body);

/// <summary>
/// The Teams approval gate over a bot service and a webhook that live in the test: they keep the cards they are given, and the bot service
/// replaces them when they are updated, so that a test can say which cards can still be clicked. The group <c>operations</c> goes to a
/// conversation of the bot and the group <c>releases</c> to the webhook.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class TeamsGateHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction
{
	public const string TASK_HUB = "default";

	public const string CONVERSATION = "19:ops@thread.tacv2";

	public const string ACTIVITIES = "https://smba.example.test/teams/v3/conversations/19%3Aops%40thread.tacv2/activities";

	public const string WEBHOOK_ADDRESS = "https://flows.example.test/workflows/flow-1?sig=zq9signature";

	public const string SCREEN = "https://screens.example.test/app/";

	// The card of each message of the bot, under its id, and the approval its actions named when it was posted
	private readonly Dictionary<string, (string Posted, string Card)> _messages = new(StringComparer.Ordinal);
	private readonly ServiceProvider _services;
	private readonly HttpClient _bot;
	private readonly HttpClient _webhook;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The clients dispose their handlers.")]
	public TeamsGateHost(IWorkflowChatMessageStore? store = null, Action<TeamsWorkflowApprovalGateOptions>? configure = null)
	{
		_bot = new HttpClient(new Handler(this)) { BaseAddress = new Uri("https://smba.example.test/teams/") };
		_webhook = new HttpClient(new Handler(this)) { BaseAddress = new Uri(WEBHOOK_ADDRESS) };
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		if (store is not null)
		{
			services.AddSingleton(store);
		}

		services.AddTeamsWorkflowApprovalGate(configure ?? (static options =>
		{
			options.TaskHub = TASK_HUB;
			options.ApprovalsScreenAddress = new Uri(SCREEN);
			options.Routes["operations"] = new TeamsApprovalRoute { Connection = "bot", ConversationId = CONVERSATION };
			options.Routes["releases"] = new TeamsApprovalRoute { Connection = "hook" };
		}));
		_services = services.BuildServiceProvider();
	}

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public TeamsWorkflowApprovalGate Gate => _services.GetRequiredService<TeamsWorkflowApprovalGate>();

	public IWorkflowChatMessageStore Store => _services.GetRequiredService<IWorkflowChatMessageStore>();

	/// <summary>Gets the requests that reached a service.</summary>
	public List<TeamsCall> Calls { get; } = [];

	/// <summary>Gets the step names that a client was asked for under.</summary>
	public List<string?> ClientSteps { get; } = [];

	/// <summary>
	/// Gets or sets what happens before a request is carried out. An answer that it returns is given instead, and the request changes nothing.
	/// </summary>
	public Func<Task<(HttpStatusCode Status, string Body)?>>? OnCall { get; set; }

	/// <summary>Gets or sets what getting a client throws, as a connection whose sign-in fails does.</summary>
	public ConnectionException? SignInFailure { get; set; }

	public static WorkflowApprovalRequest Request(string id = "approval-1", string group = "operations", string description = "Release version 3")
		=> new()
		{
			ApprovalId = id,
			InstanceId = "release-7",
			ExecutionId = "execution-1",
			TaskScheduledId = 3,
			GroupName = group,
			Description = description,
			RequestedAt = new DateTime(2026, 3, 4, 9, 0, 0, DateTimeKind.Utc),

			// Far ahead, so that the approval of a test is still waiting
			ExpiresAt = new DateTime(2099, 3, 5, 9, 0, 0, DateTimeKind.Utc),
		};

	public static WorkflowApproval Ended(WorkflowApprovalRequest request, WorkflowApprovalStatus status = WorkflowApprovalStatus.Approved)
		=> new() { Request = request, Status = status, DecidedBy = "alice", CompletedAt = request.RequestedAt.AddHours(1) };

	/// <summary>Gets the card of a request.</summary>
	public static JsonNode CardOf(TeamsCall call) => call.Body["attachments"]![0]!["content"]!;

	/// <summary>Counts the messages of the bot for an approval that still have something to click.</summary>
	public int CountOpen(string approvalId)
		=> _messages.Values.Count(message => message.Posted == approvalId && message.Card.Contains("Action.Execute", StringComparison.Ordinal));

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = name == "bot" ? "teamsbot" : "teamswebhook" });

	public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
	{
		ClientSteps.Add(stepName);
		if (SignInFailure is { } failure)
		{
			throw failure;
		}

		return ValueTask.FromResult(connectionName == "bot" ? _bot : _webhook);
	}

	public ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
		=> ValueTask.FromResult<IConnectionRedaction>(this);

	public string Redact(string text) => text;

	public void Dispose()
	{
		_bot.Dispose();
		_webhook.Dispose();
		_services.Dispose();
	}

	private static string ApprovalId(JsonNode body)
	{
		string text = body["attachments"]![0]!["content"]!["actions"]![0]!["data"]!["goldbull"]!.GetValue<string>();
		return WorkflowChatCardValue.TryParse(text, out WorkflowChatCardValue? value) ? value.ApprovalId : string.Empty;
	}

	private (HttpStatusCode Status, string Body) Carry(TeamsCall call)
	{
		if (call.Address.Host == "flows.example.test")
		{
			return (HttpStatusCode.Accepted, string.Empty);
		}

		string card = call.Body["attachments"]![0]!["content"]!.ToJsonString();
		string id;
		if (call.Method == HttpMethod.Post)
		{
			id = string.Create(CultureInfo.InvariantCulture, $"1700000000{_messages.Count:000}");
			_messages[id] = (ApprovalId(call.Body), card);
		}
		else
		{
			id = call.Address.Segments[^1];
			_messages[id] = (_messages.TryGetValue(id, out (string Posted, string Card) message) ? message.Posted : string.Empty, card);
		}

		return (HttpStatusCode.OK, $$"""{"id":"{{id}}"}""");
	}

	private sealed class Handler(TeamsGateHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			JsonNode body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))!;
			TeamsCall call = new(request.Method, request.RequestUri!, body);
			host.Calls.Add(call);

			(HttpStatusCode Status, string Body)? said = host.OnCall is null ? null : await host.OnCall().ConfigureAwait(false);
			(HttpStatusCode status, string answer) = said ?? host.Carry(call);
			return new HttpResponseMessage(status) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
		}
	}
}
