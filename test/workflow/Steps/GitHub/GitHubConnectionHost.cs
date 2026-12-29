// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.GitHub.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>
/// The GitHub client over the real connection services, which authenticate, retry and redact, with a <c>github</c> connection to a server on the
/// loopback address.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitHubConnectionHost : IDisposable
{
	public const string TOKEN = "zq9tokenvalue";

	private readonly ServiceProvider _services;

	public GitHubConnectionHost(string address, params (string Key, string Value)[] settings)
		: this(TimeProvider.System, address, settings)
	{
	}

	/// <summary>A key that starts with <c>Keys:</c> is a secret of the host; any other is a setting of the connection.</summary>
	public GitHubConnectionHost(TimeProvider clock, string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:token"] = TOKEN,
			["Connections:github:Type"] = "github",
			["Connections:github:BaseAddress"] = address,
			["Connections:github:Network:AllowLoopback"] = "true",
			["Connections:github:Auth:Kind"] = "Bearer",
			["Connections:github:Auth:Token"] = "secret:config:Keys:token",

			// No wait between retries, so that no test sleeps
			["Connections:github:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values[key.StartsWith("Keys:", StringComparison.Ordinal) ? key : "Connections:github:" + key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddSingleton(clock);
		Configuration = configuration;
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddGitHubSteps();
		_services = services.BuildServiceProvider();
		Client = new GitHubClient(
			_services.GetRequiredService<IConnectionSource>(),
			_services.GetRequiredService<IConnectionHttpClientProvider>(),
			_services.GetRequiredService<IConnectionRedactor>(),
			TimeProvider.System,
			_services.GetRequiredService<ILogger<GitHubSteps>>());
	}

	/// <summary>Gets what was logged.</summary>
	public ConcurrentQueue<string> Logs { get; } = new();

	public IServiceProvider Services => _services;

	/// <summary>Gets the configuration, which a test changes to change the connection.</summary>
	public IConfiguration Configuration { get; }

	public GitHubClient Client { get; }

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public Task<GitHubReply<IssueReply>> ReadAsync()
		=> Client.GetAsync(GitHubReplies.Call(), "repos/octocat/Hello-World/issues/1", GitHubReplies.Issue, Cancel);

	public Task<GitHubReply<IssueReply?>> CreateAsync()
		=> Client.SendAsync(
			GitHubReplies.Call(), HttpMethod.Post, "repos/octocat/Hello-World/issues", new IssueBody("Found a bug"), GitHubReplies.NewIssue,
			GitHubReplies.Issue, Cancel);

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
