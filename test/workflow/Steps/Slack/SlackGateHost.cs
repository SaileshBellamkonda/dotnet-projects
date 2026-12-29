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

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>A call of the Slack Web API as the workspace of the stub received it.</summary>
/// <param name="Method">The method, such as <c>chat.postMessage</c>.</param>
/// <param name="Body">The body.</param>
internal sealed record SlackCall(string Method, JsonNode Body);

/// <summary>
/// The Slack approval gate over a workspace that lives in the test: it keeps the messages it is given and replaces their blocks when they are
/// updated, so that a test can say which cards can still be clicked.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SlackGateHost : IDisposable, IConnectionSource, IConnectionHttpClientProvider, IConnectionRedactor, IConnectionRedaction
{
	public const string CHANNEL = "C123ABC456";

	public const string TASK_HUB = "default";

	// The blocks of each message, under its timestamp, and the approval its buttons named when it was posted
	private readonly Dictionary<string, (string Posted, string Blocks)> _messages = new(StringComparer.Ordinal);
	private readonly ServiceProvider _services;
	private readonly HttpClient _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes its handler.")]
	public SlackGateHost(IWorkflowChatMessageStore? store = null)
	{
		_client = new HttpClient(new Handler(this)) { BaseAddress = new Uri(SlackStepsHost.BASE_ADDRESS) };
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		services.AddSingleton<IConnectionSource>(this);
		services.AddSingleton<IConnectionHttpClientProvider>(this);
		services.AddSingleton<IConnectionRedactor>(this);
		if (store is not null)
		{
			services.AddSingleton(store);
		}

		services.AddSlackWorkflowApprovalGate(options =>
		{
			options.TaskHub = TASK_HUB;
			options.Routes["operations"] = CHANNEL;
		});
		_services = services.BuildServiceProvider();
	}

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public SlackWorkflowApprovalGate Gate => _services.GetRequiredService<SlackWorkflowApprovalGate>();

	public IWorkflowChatMessageStore Store => _services.GetRequiredService<IWorkflowChatMessageStore>();

	/// <summary>Gets the calls that reached the workspace.</summary>
	public List<SlackCall> Calls { get; } = [];

	/// <summary>Gets the step names that a client was asked for under.</summary>
	public List<string?> ClientSteps { get; } = [];

	/// <summary>
	/// Gets or sets what happens before a call is carried out. A text that it returns is the answer instead, and the call changes nothing.
	/// </summary>
	public Func<Task<string?>>? OnCall { get; set; }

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

	/// <summary>Counts the messages of an approval that still have something to click.</summary>
	public int CountOpen(string approvalId)
		=> _messages.Values.Count(message => message.Posted == approvalId && message.Blocks.Contains("\"actions\"", StringComparison.Ordinal));

	public ValueTask<ConnectionDefinition?> GetAsync(string name, CancellationToken cancellationToken)
		=> ValueTask.FromResult<ConnectionDefinition?>(new ConnectionDefinition { Name = name, Type = "slack" });

	public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken)
	{
		ClientSteps.Add(stepName);
		return ValueTask.FromResult(_client);
	}

	public ValueTask<IConnectionRedaction> CreateAsync(ConnectionDefinition connection, HttpRequestMessage? sentRequest, CancellationToken cancellationToken)
		=> ValueTask.FromResult<IConnectionRedaction>(this);

	public string Redact(string text) => text;

	public void Dispose()
	{
		_client.Dispose();
		_services.Dispose();
	}

	private static string ApprovalId(JsonNode body)
	{
		JsonNode actions = body["blocks"]!.AsArray().First(static block => block!["type"]!.GetValue<string>() == "actions")!;
		return WorkflowChatCardValue.TryParse(actions["elements"]![0]!["value"]!.GetValue<string>(), out WorkflowChatCardValue? value)
			? value.ApprovalId
			: string.Empty;
	}

	private string Carry(string method, JsonNode body)
	{
		string blocks = body["blocks"]!.ToJsonString();
		string timestamp;
		if (method == "chat.postMessage")
		{
			timestamp = string.Create(CultureInfo.InvariantCulture, $"1700000000.{_messages.Count:000000}");
			_messages[timestamp] = (ApprovalId(body), blocks);
		}
		else
		{
			timestamp = body["ts"]!.GetValue<string>();
			_messages[timestamp] = (_messages[timestamp].Posted, blocks);
		}

		return $$"""{"ok":true,"channel":"{{body["channel"]!.GetValue<string>()}}","ts":"{{timestamp}}"}""";
	}

	private sealed class Handler(SlackGateHost host) : HttpMessageHandler
	{
		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			JsonNode body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false))!;
			string method = request.RequestUri!.Segments[^1];
			host.Calls.Add(new SlackCall(method, body));

			string? answer = host.OnCall is null ? null : await host.OnCall().ConfigureAwait(false);
			answer ??= host.Carry(method, body);
			return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
		}
	}
}
