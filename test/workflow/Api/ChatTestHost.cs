// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Threading.Channels;

using GoldBull.Connections;
using GoldBull.Workflow.Api.Chat;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// An API host that maps the approval routes and the chat approval routes: a fake approval store, one approval group, a
/// Slack connection with its signing secret, a mapper a test programs, and a stand-in for Slack that keeps the answers
/// sent to it. A test changes what it needs before the host is used.
/// </summary>
/// <remarks>The sample host maps no chat route, so this builds a host of its own.</remarks>
internal sealed class ChatTestHost : IDisposable
{
	public const string ISSUER = "https://issuer.test";
	public const string AUDIENCE = "workflow-api-tests";
	public const string OPERATIONS = "operations";
	public const string TENANT = "T100";
	public const string USER = "U100";
	public const string HUB = "default";
	public const string SIGNING_SECRET = "a-test-signing-secret-of-32-characters";

	private readonly bool _secured;
	private readonly Action<IServiceCollection>? _services;
	private WebApplication? _app;

	/// <summary>Initializes a new instance of the <see cref="ChatTestHost"/> class.</summary>
	/// <param name="secured">Whether callers need a token, which also makes the decide policy assert something.</param>
	/// <param name="services">Further registrations, which run last.</param>
	public ChatTestHost(bool secured = true, Action<IServiceCollection>? services = null)
	{
		_secured = secured;
		_services = services;

		Options.Slack = new WorkflowChatProviderOptions { Connection = "slack" };
		Options.Slack.AllowedTenants.Add(TENANT);
		Options.Slack.AllowedTaskHubs.Add(HUB);
		Mapper.Principal = static () => Person();
	}

	public SecurityKey SigningKey { get; } = JwtTestTokenFactory.CreateSigningKey();

	public FakeApprovalWorkflowStore Store { get; init; } = new();

	public FakeApprovalAuthorizer Authorizer { get; } = new() { Groups = [OPERATIONS] };

	public FakeChatUserMapper Mapper { get; } = new();

	public WorkflowChatApprovalOptions Options { get; } = new();

	public Dictionary<string, string?> Configuration { get; } = new()
	{
		["Connections:slack:Type"] = "slack",
		["Connections:slack:SigningSecret"] = "secret:config:Test:SigningSecret",
		["Connections:teams:Type"] = "teamsbot",
		["Connections:teams:Auth:ClientId"] = TeamsConnectorStandIn.APP_ID,
		["Test:SigningSecret"] = SIGNING_SECRET,
	};

	public bool RegisterConnections { get; set; } = true;

	public bool RegisterMapper { get; set; } = true;

	/// <summary>Gets or sets whether the host listens on a loopback port instead of serving in process.</summary>
	/// <remarks>The in-process server ends a response only when its handler returns; a real one ends it when the handler says so.</remarks>
	public bool UseKestrel { get; init; }

	/// <summary>Gets what was sent to Slack.</summary>
	public SlackStandIn Slack { get; } = new();

	/// <summary>Gets the issuer of the tokens of Teams, which also serves its keys.</summary>
	public TeamsConnectorStandIn Connector { get; } = new();

	/// <summary>Gets or sets further authentication settings of the API, applied before the host is built.</summary>
	public Action<WorkflowApiAuthenticationOptions>? Authentication { get; set; }

	public IServiceProvider Services => App.Services;

	private WebApplication App => _app ??= Start();

	/// <summary>The principal a REST token of the person would give.</summary>
	/// <param name="subject">The subject, or <see langword="null"/> for none.</param>
	/// <param name="scope">The scope claim.</param>
	/// <param name="claims">Further claims.</param>
	/// <returns>The principal, authenticated.</returns>
	public static ClaimsPrincipal Person(string? subject = "alice", string scope = WorkflowApiPolicies.APPROVALS_DECIDE, params Claim[] claims)
	{
		List<Claim> all = [new("scope", scope), .. claims];
		if (subject is not null)
		{
			all.Add(new Claim("sub", subject));
		}

		return new ClaimsPrincipal(new ClaimsIdentity(all, "chat"));
	}

	public HttpClient CreateClient() => UseKestrel ? new HttpClient { BaseAddress = new Uri(App.Urls.First()) } : App.GetTestClient();

	public Task<WorkflowChatDecision> DecideAsync(string approvalId, ApprovalDecision decision = ApprovalDecision.Approve, string? reason = null)
		=> DecideAsync(new WorkflowChatIdentity(WorkflowChatProvider.Slack, TENANT, USER), new WorkflowChatCardValue(1, HUB, approvalId, decision), reason);

	/// <summary>Offers a chat decision as a callback handler does, on a request of its own with no caller.</summary>
	public async Task<WorkflowChatDecision> DecideAsync(WorkflowChatIdentity identity, WorkflowChatCardValue card, string? reason = null)
	{
		AsyncServiceScope scope = Services.CreateAsyncScope();
		await using (scope.ConfigureAwait(false))
		{
			DefaultHttpContext context = new() { RequestServices = scope.ServiceProvider };
			return await scope.ServiceProvider.GetRequiredService<WorkflowChatApprovalService>()
				.DecideAsync(context, identity, card, reason, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Approves over the REST route with a bearer token of the given subject.</summary>
	public async Task<HttpResponseMessage> ApproveOverRestAsync(string approvalId, string subject)
	{
		using HttpClient http = CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			JwtTestTokenFactory.CreateToken(SigningKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.APPROVALS_DECIDE], subject: subject));
		using StringContent body = new("""{"decision":"Approve"}""", Encoding.UTF8, "application/json");
		return await http.PostAsync(new Uri($"/v1/api/{HUB}/approvals/{approvalId}/decision", UriKind.Relative), body, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		(_app as IDisposable)?.Dispose();
		Connector.Dispose();
	}

	private WebApplication Start()
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
		if (UseKestrel)
		{
			builder.WebHost.UseUrls("http://127.0.0.1:0");
		}
		else
		{
			builder.WebHost.UseTestServer();
		}

		builder.Logging.ClearProviders();
		_ = builder.Configuration.AddInMemoryCollection(Configuration);

		WorkflowApiOptions api = new()
		{
			TaskHubs = new Dictionary<string, TaskHubOptions> { [HUB] = new() },
			Authentication = _secured
				? new() { Authority = "https://localhost/unreachable-issuer", Audience = AUDIENCE, RequireHttpsMetadata = false }
				: new() { DisableAuthorization = true },
		};

		Authentication?.Invoke(api.Authentication);

		builder.Services.AddWorkflowApi(api, builder.Environment);
		builder.Services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, jwt =>
		{
			jwt.Authority = null;
			jwt.Configuration = new OpenIdConnectConfiguration();
			jwt.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(jwt.Configuration);
			jwt.TokenValidationParameters.ValidIssuer = ISSUER;
			jwt.TokenValidationParameters.ValidAudience = AUDIENCE;
			jwt.TokenValidationParameters.IssuerSigningKey = SigningKey;
		});

		builder.Services.AddKeyedSingleton<IWorkflowStore>(HUB, (_, _) => Store);
		builder.Services.AddWorkflowClient(serviceKey: HUB);
		builder.Services.AddSingleton<IWorkflowApprovalAuthorizer>(Authorizer);
		if (RegisterConnections)
		{
			builder.Services.AddConnections(builder.Configuration);
		}

		builder.Services.AddWorkflowChatApprovals(Options);
		builder.Services.AddSingleton(_ => new SlackChatReplyClient(Slack));
		builder.Services.Configure<JwtBearerOptions>(WorkflowChatSchemes.TEAMS, jwt => jwt.BackchannelHttpHandler = Connector);
		if (RegisterMapper)
		{
			builder.Services.AddSingleton<IWorkflowChatUserMapper>(Mapper);
		}

		_services?.Invoke(builder.Services);

		WebApplication app = builder.Build();
		try
		{
			app.MapWorkflowApi();
			app.MapWorkflowApprovalApi();
			app.MapWorkflowChatApprovalApi();
			app.StartAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
			return app;
		}
		catch
		{
			((IDisposable)app).Dispose();
			throw;
		}
	}
}

/// <summary>A mapper that answers what a test sets, and records whom it was asked about.</summary>
internal sealed class FakeChatUserMapper : IWorkflowChatUserMapper
{
	public Func<ClaimsPrincipal?> Principal { get; set; } = static () => null;

	/// <summary>Gets or sets an answer that depends on who is asked about, which then replaces <see cref="Principal"/>.</summary>
	public Func<WorkflowChatIdentity, ClaimsPrincipal?>? Look { get; set; }

	/// <summary>Gets or sets what an answer waits for, so that a test can see what happens before the mapper answers.</summary>
	public Task Ready { get; set; } = Task.CompletedTask;

	public List<(WorkflowChatIdentity Identity, string TaskHub)> Calls { get; } = [];

	public async Task<ClaimsPrincipal?> MapAsync(WorkflowChatIdentity identity, string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add((identity, taskHub));
		await Ready.WaitAsync(cancellationToken).ConfigureAwait(false);
		return Look is null ? Principal() : Look(identity);
	}
}

/// <summary>Keeps everything every part of a host logs, at every level, with the values and scopes of each entry.</summary>
internal sealed class EveryLog : ILoggerProvider
{
	public ConcurrentQueue<string> Lines { get; } = new();

	/// <summary>Registers this with a level that no configuration of the host raises.</summary>
	public void AddTo(IServiceCollection services)
		=> services.AddLogging(logging => logging.AddProvider(this).SetMinimumLevel(LogLevel.Trace).AddFilter<EveryLog>(null, LogLevel.Trace));

	public ILogger CreateLogger(string categoryName) => new Category(this, categoryName);

	public void Dispose()
	{
	}

	private void Keep(string category, string text, object? state)
	{
		string values = state is IEnumerable<KeyValuePair<string, object?>> pairs ? string.Join("; ", pairs.Select(static pair => pair.Value?.ToString())) : string.Empty;
		Lines.Enqueue($"{category}: {text} [{values}]");
	}

	private sealed class Category(EveryLog log, string name) : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
		{
			log.Keep(name, "scope " + state, state);
			return null;
		}

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
			=> log.Keep(name, $"{logLevel} {formatter(state, exception)} {exception}", state);
	}
}

/// <summary>Stands in for Slack: keeps every request sent to it and answers <c>200</c>.</summary>
internal sealed class SlackStandIn : HttpMessageHandler
{
	private readonly Channel<(Uri Address, string Body)> _sent = Channel.CreateUnbounded<(Uri, string)>();

	/// <summary>Gets the number of requests sent and not taken yet.</summary>
	public int Waiting => _sent.Reader.Count;

	/// <summary>Gets or sets what is answered instead of <c>200</c>; it may throw, as a client does that reaches nobody.</summary>
	public Func<Uri, HttpResponseMessage>? Reply { get; set; }

	/// <summary>Waits for the next request.</summary>
	public async Task<(Uri Address, string Body)> NextAsync()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		return await _sent.Reader.ReadAsync(limit.Token).ConfigureAwait(false);
	}

	protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
	{
		string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
		Assert.True(_sent.Writer.TryWrite((request.RequestUri!, body)));
		if (Reply is { } reply)
		{
			return reply(request.RequestUri!);
		}

		return new HttpResponseMessage(HttpStatusCode.OK);
	}
}

/// <summary>Keeps the warnings and errors of the chat code.</summary>
internal sealed class CapturedLog : ILoggerProvider, ILogger
{
	private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

	public ConcurrentQueue<string> Warnings { get; } = new();

	/// <summary>Waits for the next warning or error.</summary>
	public async Task<string> NextAsync()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		return await _lines.Reader.ReadAsync(limit.Token).ConfigureAwait(false);
	}

	public ILogger CreateLogger(string categoryName)
		=> categoryName.StartsWith("GoldBull.Workflow.Api.Chat", StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
	{
		if (logLevel >= LogLevel.Warning)
		{
			string line = formatter(state, exception) + (exception is null ? string.Empty : " " + exception);
			Warnings.Enqueue(line);
			_ = _lines.Writer.TryWrite(line);
		}
	}

	public void Dispose()
	{
	}
}
