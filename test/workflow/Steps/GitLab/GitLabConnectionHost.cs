// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.GitLab.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>
/// The GitLab client over the real connection services, which authenticate, retry and redact, with a <c>gitlab</c> connection to a server on the
/// loopback address.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class GitLabConnectionHost : IDisposable
{
	public const string TOKEN = "zq9tokenvalue";

	private readonly ServiceProvider _services;

	public GitLabConnectionHost(string address, params (string Key, string Value)[] settings)
		: this(TimeProvider.System, address, settings)
	{
	}

	/// <summary>A key that starts with <c>Keys:</c> is a secret of the host; any other is a setting of the connection.</summary>
	public GitLabConnectionHost(TimeProvider clock, string address, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new()
		{
			["Keys:token"] = TOKEN,
			["Connections:gitlab:Type"] = "gitlab",
			["Connections:gitlab:BaseAddress"] = address,
			["Connections:gitlab:Network:AllowLoopback"] = "true",
			["Connections:gitlab:Auth:Kind"] = "Bearer",
			["Connections:gitlab:Auth:Token"] = "secret:config:Keys:token",

			// No wait between retries, so that no test sleeps
			["Connections:gitlab:Retry:Delay"] = "00:00:00",
		};
		foreach ((string key, string value) in settings)
		{
			values[key.StartsWith("Keys:", StringComparison.Ordinal) ? key : "Connections:gitlab:" + key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = new();
		services.AddSingleton<IConfiguration>(configuration);
		services.AddSingleton(clock);
		Configuration = configuration;
		services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(new QueueLogger(Logs)));
		services.AddConnections(configuration);
		new RecordingStepWorkerBuilder(services).AddGitLabSteps();
		_services = services.BuildServiceProvider();
		Client = new GitLabClient(
			_services.GetRequiredService<IConnectionSource>(),
			_services.GetRequiredService<IConnectionHttpClientProvider>(),
			_services.GetRequiredService<IConnectionRedactor>(),
			TimeProvider.System,
			_services.GetRequiredService<ILogger<GitLabSteps>>());
	}

	/// <summary>Gets what was logged.</summary>
	public ConcurrentQueue<string> Logs { get; } = new();

	public IServiceProvider Services => _services;

	/// <summary>Gets the configuration, which a test changes to change the connection.</summary>
	public IConfiguration Configuration { get; }

	public GitLabClient Client { get; }

	public static CancellationToken Cancel => TestContext.Current.CancellationToken;

	public Task<GitLabReply<IssueReply>> ReadAsync()
		=> Client.GetAsync(GitLabReplies.Call(), "projects/42/issues/1", GitLabReplies.Issue, Cancel);

	public Task<GitLabReply<IssueReply?>> CreateAsync()
		=> Client.SendAsync(
			GitLabReplies.Call(), HttpMethod.Post, "projects/42/issues", new IssueBody("Found a bug"), GitLabReplies.NewIssue,
			GitLabReplies.Issue, Cancel);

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
