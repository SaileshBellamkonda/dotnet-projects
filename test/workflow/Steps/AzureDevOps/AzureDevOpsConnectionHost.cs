// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.AzureDevOps.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>
/// The Azure DevOps client over the real connection services, which authenticate, retry and redact, with an <c>azuredevops</c> connection to a
/// server on the loopback address. The connection sends a token as <c>Basic</c> with an empty user name, as Azure DevOps takes a personal access
/// token.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class AzureDevOpsConnectionHost : IDisposable
{
	public const string TOKEN = "zq9tokenvalue";

	/// <summary>What the header <c>Authorization: Basic</c> holds for the token: an empty user name, a colon and the token.</summary>
	public const string BASIC = "OnpxOXRva2VudmFsdWU=";

	private readonly ServiceProvider _services;

	public AzureDevOpsConnectionHost(string address, params (string Key, string Value)[] settings)
		: this(TimeProvider.System, address, settings)
	{
	}

	/// <summary>A key that starts with <c>Keys:</c> is a secret of the host; any other is a setting of the connection.</summary>
	public AzureDevOpsConnectionHost(TimeProvider clock, string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:token"] = TOKEN,
			["Connections:azuredevops:Type"] = "azuredevops",
			["Connections:azuredevops:BaseAddress"] = address,
			["Connections:azuredevops:Network:AllowLoopback"] = "true",
			["Connections:azuredevops:Auth:Kind"] = "Basic",
			["Connections:azuredevops:Auth:Password"] = "secret:config:Keys:token",

			// No wait between retries, so that no test sleeps
			["Connections:azuredevops:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values[key.StartsWith("Keys:", StringComparison.Ordinal) ? key : "Connections:azuredevops:" + key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddSingleton(clock);
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddAzureDevOpsSteps();
		_services = services.BuildServiceProvider();
		Client = new AzureDevOpsClient(
			_services.GetRequiredService<IConnectionSource>(),
			_services.GetRequiredService<IConnectionHttpClientProvider>(),
			_services.GetRequiredService<IConnectionRedactor>(),
			TimeProvider.System,
			_services.GetRequiredService<ILogger<AzureDevOpsSteps>>());
	}

	/// <summary>Gets what was logged.</summary>
	public ConcurrentQueue<string> Logs { get; } = new();

	public IServiceProvider Services => _services;

	public AzureDevOpsClient Client { get; }

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public Task<AzureDevOpsReply<PullRequestReply>> ReadAsync()
		=> Client.GetAsync(AzureDevOpsReplies.Call(), "web/_apis/git/pullrequests/22", AzureDevOpsReplies.PullRequest, Cancel);

	public Task<AzureDevOpsReply<PullRequestReply?>> CreateAsync()
		=> Client.SendAsync(
			AzureDevOpsReplies.Call(), HttpMethod.Post, "web/_apis/git/pullrequests", new PullRequestBody("Found a bug"),
			AzureDevOpsReplies.NewPullRequest, AzureDevOpsReplies.PullRequest, Cancel);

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
