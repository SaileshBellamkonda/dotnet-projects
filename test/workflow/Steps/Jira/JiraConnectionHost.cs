// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Jira.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>
/// The Jira client over the real connection services, which authenticate, retry and redact, with a <c>jira</c> connection to a server on the
/// loopback address. The connection sends an e-mail address and an API token as <c>Basic</c>, as Jira Cloud takes them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class JiraConnectionHost : IDisposable
{
	public const string TOKEN = "zq9tokenvalue";

	/// <summary>What the header <c>Authorization: Basic</c> holds: the e-mail address <c>bot@example.com</c>, a colon and the token.</summary>
	public const string BASIC = "Ym90QGV4YW1wbGUuY29tOnpxOXRva2VudmFsdWU=";

	private readonly ServiceProvider _services;

	/// <summary>A key that starts with <c>Keys:</c> is a secret of the host; any other is a setting of the connection.</summary>
	public JiraConnectionHost(string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:token"] = TOKEN,
			["Connections:jira:Type"] = "jira",
			["Connections:jira:BaseAddress"] = address,
			["Connections:jira:Network:AllowLoopback"] = "true",
			["Connections:jira:Auth:Kind"] = "Basic",
			["Connections:jira:Auth:UserName"] = "bot@example.com",
			["Connections:jira:Auth:Password"] = "secret:config:Keys:token",

			// No wait between retries, so that no test sleeps
			["Connections:jira:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values[key.StartsWith("Keys:", StringComparison.Ordinal) ? key : "Connections:jira:" + key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddJiraSteps().AddJiraServiceDeskSteps();
		_services = services.BuildServiceProvider();
		Client = new JiraClient(
			_services.GetRequiredService<IConnectionSource>(),
			_services.GetRequiredService<IConnectionHttpClientProvider>(),
			_services.GetRequiredService<IConnectionRedactor>(),
			TimeProvider.System,
			_services.GetRequiredService<ILogger<JiraSteps>>());
	}

	/// <summary>Gets what was logged.</summary>
	public ConcurrentQueue<string> Logs { get; } = new();

	public IServiceProvider Services => _services;

	public JiraClient Client { get; }

	public IJiraSteps Steps => _services.GetRequiredService<IJiraSteps>();

	public IJiraServiceDeskSteps ServiceDesk => _services.GetRequiredService<IJiraServiceDeskSteps>();

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public Task<JiraReply<IssueReply>> ReadAsync()
		=> Client.GetAsync(JiraReplies.Call(), JiraReplies.ISSUE_PATH, JiraReplies.Issue, Cancel);

	public Task<JiraReply<IssueReply?>> CreateAsync()
		=> Client.SendAsync(
			JiraReplies.Call(), HttpMethod.Post, "rest/api/3/issue", new IssueBody("Found a bug"),
			JiraReplies.NewIssue, JiraReplies.Issue, Cancel);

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
