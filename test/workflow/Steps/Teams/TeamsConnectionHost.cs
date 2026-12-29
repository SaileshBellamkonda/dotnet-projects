// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>
/// The Teams steps over the real connection services, which authenticate, retry and redact, with a bot and a webhook connection to a server on the
/// loopback address, which is the token endpoint as well.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class TeamsConnectionHost : IDisposable
{
	public const string CLIENT_SECRET = "zq9clientvalue";

	public const string ACCESS_TOKEN = "zq9accessvalue";

	public const string SIGNATURE = "zq9signaturevalue";

	public const string WEBHOOK_PATH = "workflows/flow-1?sig=" + SIGNATURE;

	private readonly ServiceProvider _services;

	public TeamsConnectionHost(string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:client"] = CLIENT_SECRET,
			["Keys:webhook"] = address + WEBHOOK_PATH,
			["Connections:bot:Type"] = "teamsbot",
			["Connections:bot:BaseAddress"] = address,
			["Connections:bot:Network:AllowLoopback"] = "true",
			["Connections:bot:Auth:Kind"] = "OAuth2",
			["Connections:bot:Auth:TokenUrl"] = address + "token",
			["Connections:bot:Auth:ClientId"] = "app-1",
			["Connections:bot:Auth:ClientSecret"] = "secret:config:Keys:client",
			["Connections:bot:Auth:Scope"] = "https://api.botframework.com/.default",

			// No wait between retries, so that no test sleeps
			["Connections:bot:Retry:Delay"] = "00:00:00",
			["Connections:releases:Type"] = "teamswebhook",
			["Connections:releases:BaseAddress"] = "secret:config:Keys:webhook",
			["Connections:releases:Network:AllowLoopback"] = "true",
			["Connections:releases:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddTeamsSteps();
		foreach (string key in (string[])["first", "second"])
		{
			services.AddTeamsWorkflowApprovalGate(
				static options =>
				{
					options.TaskHub = "default";
					options.Routes["operations"] = new TeamsApprovalRoute { Connection = "bot", ConversationId = TeamsReplies.CONVERSATION };
				},
				key);
		}

		_services = services.BuildServiceProvider();
	}

	/// <summary>Gets what was logged.</summary>
	public ConcurrentQueue<string> Logs { get; } = new();

	public IServiceProvider Services => _services;

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	/// <summary>Gets one of the two approval gates, registered under the keys <c>first</c> and <c>second</c>.</summary>
	public TeamsWorkflowApprovalGate Gate(string key) => _services.GetRequiredKeyedService<TeamsWorkflowApprovalGate>(key);

	public Task<TeamsPostMessageResultV1> PostAsync()
		=> _services.GetRequiredService<ITeamsSteps>().PostMessageV1Async(
			new TeamsPostMessageRequestV1("bot", TeamsReplies.CONVERSATION, "Build finished"), TeamsStepsHost.Context("Teams/PostMessage"), Cancel);

	public Task<TeamsPostWebhookCardResultV1> PostCardAsync()
		=> _services.GetRequiredService<ITeamsSteps>().PostWebhookCardV1Async(
			new TeamsPostWebhookCardRequestV1("releases", Text: "Build finished"), TeamsStepsHost.Context("Teams/PostWebhookCard"), Cancel);

	public void Dispose() => _services.Dispose();

	private sealed class QueueLogger(ConcurrentQueue<string> entries) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> entries.Enqueue(formatter(state, exception) + exception);

		public void Dispose()
		{
		}
	}
}
