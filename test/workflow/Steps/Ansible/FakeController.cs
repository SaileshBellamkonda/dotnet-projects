// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Globalization;

using GoldBull.Workflow.Steps.Ansible.Internal;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>A controller on the loopback address that answers with the reply shapes of the controller API.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class FakeController : IDisposable
{
	public const string TOKEN = "controller-token-4e19c7";
	public const string SECRET = "db-pass-93ab17\"x";
	public const string PREFIX = "/api/controller/v2/";

	public FakeController() => Server = new LoopbackServer((request, _) => Answer(request));

	public LoopbackServer Server { get; }

	public ConcurrentQueue<string> Logs { get; } = new();

	/// <summary>Gets or sets an answer that replaces the usual one; it takes the method and the path below the prefix, with its query.</summary>
	public Func<string, string, string?>? Override { get; set; }

	/// <summary>Gets or sets the launch settings of every template.</summary>
	public string LaunchSettings { get; set; } = """{"ask_limit_on_launch":true,"ask_variables_on_launch":true,"survey_enabled":false}""";

	/// <summary>Gets or sets the answer of a launch; without one it names a job or a workflow job, as the path asks.</summary>
	public string? LaunchReply { get; set; }

	public string Status { get; set; } = "successful";

	public string Output { get; set; } = "PLAY RECAP\n";

	public int SliceCount { get; set; } = 1;

	/// <summary>Gets the method and target of each request, without the prefix.</summary>
	public IEnumerable<string> Calls => Server.Requests.Select(static request =>
		request[..request.IndexOf(" HTTP/", StringComparison.Ordinal)].Replace(PREFIX, string.Empty, StringComparison.Ordinal));

	public static AnsibleStepOptions Allowing()
	{
		AnsibleStepOptions options = new();
		options.AllowedJobTemplateIds.Add(7);
		options.AllowedWorkflowTemplateIds.Add(9);
		options.AllowedExtraVariables.Add("version");
		options.AllowedLimits.Add("web");
		return options;
	}

	public Dictionary<string, string?> Settings => new()
	{
		["Connections:awx:Type"] = "ansible",
		["Connections:awx:BaseAddress"] = new Uri(Server.Address, "/").AbsoluteUri,
		["Connections:awx:Network:AllowLoopback"] = "true",
		["Connections:awx:Retry:MaxRetries"] = "2",
		["Connections:awx:Auth:Kind"] = "Bearer",
		["Connections:awx:Auth:Token"] = TOKEN,
	};

	public ServiceProvider Services(AnsibleStepOptions? options = null, IReadOnlyDictionary<string, string?>? settings = null)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(settings ?? Settings).Build();
		ServiceCollection services = new();
		_ = services.AddConnections(configuration);
		_ = services.AddSingleton<ISecretResolver>(new Resolver("test", SECRET));
		_ = services.AddSingleton<ISecretResolver>(new Resolver("lines", "first-line-77aa\n  second-line-88bb\n}\n"));
		_ = services.AddSingleton(new GuardedConnectionType("ansible", ["Ansible/"]));
		_ = services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(new Recorder(Logs)));
		_ = services.AddSingleton<IAnsibleSteps>(provider => new AnsibleSteps(
			new AnsibleController(
				provider.GetRequiredService<IConnectionSource>(),
				provider.GetRequiredService<IConnectionHttpClientProvider>(),
				provider.GetRequiredService<IConnectionRedactor>(),
				provider.GetService<ILogger<AnsibleSteps>>()),
			provider.GetRequiredService<IConnectionSecrets>(),
			options ?? Allowing()));
		return services.BuildServiceProvider();
	}

	public void Dispose() => Server.Dispose();

	private string Answer(string request)
	{
		string[] line = request[..request.IndexOf("\r\n", StringComparison.Ordinal)].Split(' ');
		string method = line[0];
		string target = line[1].Replace(PREFIX, string.Empty, StringComparison.Ordinal);
		if (Override?.Invoke(method, target) is { } replaced)
		{
			return replaced;
		}

		string path = target.Split('?')[0];
		if (path.EndsWith("/launch/", StringComparison.Ordinal))
		{
			if (method == "GET")
			{
				return LoopbackServer.Response("200 OK", LaunchSettings);
			}

			string reply = path.StartsWith("workflow_", StringComparison.Ordinal)
				? """{"workflow_job":43,"id":43,"status":"pending","ignored_fields":{}}"""
				: """{"job":42,"id":42,"status":"pending","ignored_fields":{}}""";
			return LoopbackServer.Response("201 Created", LaunchReply ?? reply);
		}

		if (path.EndsWith("/survey_spec/", StringComparison.Ordinal))
		{
			return LoopbackServer.Response("200 OK", """{"spec":[{"variable":"version"}]}""");
		}

		if (path.EndsWith("/cancel/", StringComparison.Ordinal))
		{
			return LoopbackServer.Response("202 Accepted");
		}

		if (path.EndsWith("/stdout/", StringComparison.Ordinal))
		{
			return LoopbackServer.Response("200 OK", Output);
		}

		if (path.StartsWith("job_templates/", StringComparison.Ordinal))
		{
			return LoopbackServer.Response("200 OK", string.Create(CultureInfo.InvariantCulture, $$"""{"id":7,"job_slice_count":{{SliceCount}}}"""));
		}

		bool workflow = path.StartsWith("workflow_jobs/", StringComparison.Ordinal);
		return LoopbackServer.Response("200 OK", string.Create(CultureInfo.InvariantCulture,
			$$"""{"id":{{(workflow ? 43 : 42)}},"status":"{{Status}}","{{(workflow ? "workflow_job_template" : "job_template")}}":{{(workflow ? 9 : 7)}},"extra_vars":"{}"}"""));
	}

	private sealed class Resolver(string scheme, string value) : ISecretResolver
	{
		public string Scheme => scheme;

		public ValueTask<string?> ResolveAsync(string reference, CancellationToken cancellationToken) => ValueTask.FromResult<string?>(value);
	}

	private sealed class Recorder(ConcurrentQueue<string> entries) : ILoggerProvider, ILogger
	{
		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			entries.Enqueue(formatter(state, exception) + " " + exception);

		public void Dispose()
		{
			// Holds nothing to release
		}
	}
}
