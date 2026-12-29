// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;
using System.Security.Claims;

using GoldBull.Connections;
using GoldBull.Workflow.Api.Chat;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// An API host that serves approvals over REST and has chat approvals set up: a fake approval store, one approval group,
/// a Slack connection and a mapper a test programs. A test changes what it needs through <see cref="Options"/> before the
/// host is used.
/// </summary>
internal sealed class ChatTestHost : IDisposable
{
	public const string ISSUER = "https://issuer.test";
	public const string AUDIENCE = "workflow-api-tests";
	public const string OPERATIONS = "operations";
	public const string TENANT = "T100";
	public const string USER = "U100";
	public const string HUB = "default";

	private readonly WorkflowApiFactory _factory;
	private readonly Lazy<WebApplicationFactory<Program>> _host;

	/// <summary>Initializes a new instance of the <see cref="ChatTestHost"/> class.</summary>
	/// <param name="secured">Whether callers need a token, which also makes the decide policy assert something.</param>
	/// <param name="services">Further registrations, which run last.</param>
	public ChatTestHost(bool secured = true, Action<IServiceCollection>? services = null)
	{
		Dictionary<string, string?> settings = secured ? WorkflowApiFactory.SecuredSettings() : WorkflowApiFactory.UnsecuredSettings();
		settings["WorkflowApi:EnableApprovals"] = "true";
		_factory = new WorkflowApiFactory(settings);
		_host = new Lazy<WebApplicationFactory<Program>>(() => _factory.WithLocalJwtSigningKey(SigningKey, ISSUER, AUDIENCE, collection =>
		{
			collection.AddKeyedSingleton<IWorkflowStore>(HUB, (_, _) => Store);
			collection.AddSingleton<IWorkflowApprovalAuthorizer>(Authorizer);
			if (RegisterConnections)
			{
				collection.AddConnections(new ConfigurationBuilder().AddInMemoryCollection(Connections).Build());
			}

			collection.AddWorkflowChatApprovals(Options);
			if (RegisterMapper)
			{
				collection.AddSingleton<IWorkflowChatUserMapper>(Mapper);
			}

			services?.Invoke(collection);
		}));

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

	public Dictionary<string, string?> Connections { get; } = new() { ["Connections:slack:Type"] = "slack", ["Connections:teams:Type"] = "teamsbot" };

	public bool RegisterConnections { get; set; } = true;

	public bool RegisterMapper { get; set; } = true;

	public IServiceProvider Services => _host.Value.Services;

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
		using HttpClient http = _host.Value.CreateClient();
		http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
			"Bearer",
			JwtTestTokenFactory.CreateToken(SigningKey, ISSUER, AUDIENCE, [WorkflowApiPolicies.APPROVALS_DECIDE], subject: subject));
		using StringContent body = new("""{"decision":"Approve"}""", Encoding.UTF8, "application/json");
		return await http.PostAsync(new Uri($"/v1/api/{HUB}/approvals/{approvalId}/decision", UriKind.Relative), body, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_host.IsValueCreated)
		{
			_host.Value.Dispose();
		}

		_factory.Dispose();
	}
}

/// <summary>A mapper that answers what a test sets, and records whom it was asked about.</summary>
internal sealed class FakeChatUserMapper : IWorkflowChatUserMapper
{
	public Func<ClaimsPrincipal?> Principal { get; set; } = static () => null;

	public List<(WorkflowChatIdentity Identity, string TaskHub)> Calls { get; } = [];

	public Task<ClaimsPrincipal?> MapAsync(WorkflowChatIdentity identity, string taskHub, CancellationToken cancellationToken = default)
	{
		Calls.Add((identity, taskHub));
		return Task.FromResult(Principal());
	}
}
