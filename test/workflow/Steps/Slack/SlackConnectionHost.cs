// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>
/// The Slack steps over the real connection services, which authenticate, retry and redact, with a <c>slack</c> connection to a server on the
/// loopback address.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class SlackConnectionHost : IDisposable
{
	public const string TOKEN = "zq9tokenvalue";

	public const string SIGNING = "zq9signingvalue";

	private readonly ServiceProvider _services;

	public SlackConnectionHost(string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:token"] = TOKEN,
			["Keys:signing"] = SIGNING,
			["Connections:slack:Type"] = "slack",
			["Connections:slack:BaseAddress"] = address,
			["Connections:slack:Network:AllowLoopback"] = "true",
			["Connections:slack:Auth:Kind"] = "Bearer",
			["Connections:slack:Auth:Token"] = "secret:config:Keys:token",
			["Connections:slack:SigningSecret"] = "secret:config:Keys:signing",

			// No wait between retries, so that no test sleeps
			["Connections:slack:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values["Connections:slack:" + key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddSlackSteps();
		foreach (string key in (string[])["first", "second"])
		{
			services.AddSlackWorkflowApprovalGate(
				static options =>
				{
					options.TaskHub = "default";
					options.Routes["operations"] = SlackReplies.CHANNEL;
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
	public SlackWorkflowApprovalGate Gate(string key) => _services.GetRequiredKeyedService<SlackWorkflowApprovalGate>(key);

	public Task<SlackPostMessageResultV1> PostAsync()
		=> _services.GetRequiredService<ISlackSteps>().PostMessageV1Async(
			new SlackPostMessageRequestV1("slack", SlackReplies.CHANNEL, "Build finished"), SlackStepsHost.Context("Slack/PostMessage"), Cancel);

	public Task<SlackFindUserResultV1> FindAsync()
		=> _services.GetRequiredService<ISlackSteps>().FindUserV1Async(
			new SlackFindUserRequestV1("slack", "spengler@example.com"), SlackStepsHost.Context("Slack/FindUser"), Cancel);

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
