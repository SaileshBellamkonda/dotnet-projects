// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Api.Configuration;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Says which demo user a chat user is, from the table of the settings. A user who is not in it is nobody and decides
/// nothing.
/// </summary>
/// <param name="chat">The chat settings.</param>
/// <remarks>
/// A real host returns the claims a REST token of the person carries, with the same subject as their sign-in. The demo
/// has no sign-in, so a name is all there is.
/// </remarks>
internal sealed class DemoChatUserMapper(DemoChatOptions chat) : IWorkflowChatUserMapper
{
	/// <summary>How the identity of a mapped user says where it comes from.</summary>
	public const string AUTHENTICATION_TYPE = "demo-chat";

	/// <inheritdoc/>
	public Task<ClaimsPrincipal?> MapAsync(WorkflowChatIdentity identity, string taskHub, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(identity);

		DemoChatProviderOptions? provider = identity.Provider switch
		{
			WorkflowChatProvider.Slack => chat.Slack,
			WorkflowChatProvider.Teams => chat.Teams,
			_ => null,
		};

		ClaimsPrincipal? principal = provider is not null
			&& string.Equals(provider.TenantId, identity.TenantId, StringComparison.OrdinalIgnoreCase)
			&& provider.Users.TryGetValue(identity.UserId, out string? user)
				? new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", user)], AUTHENTICATION_TYPE))
				: null;

		return Task.FromResult(principal);
	}
}

/// <summary>Adds the demo's chat approval to the app. Nothing here runs without chat settings.</summary>
internal static class DemoChat
{
	/// <summary>Registers the connections, the chat gates, the user table and the decisions from chat.</summary>
	/// <param name="builder">The builder of the API app.</param>
	/// <param name="chat">The chat settings.</param>
	public static void AddDemoChatApprovals(this WebApplicationBuilder builder, DemoChatOptions chat)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(chat);

		builder.Services.AddConnections(builder.Configuration);
		builder.Services.AddSingleton(chat);
		builder.Services.AddSingleton<IWorkflowChatUserMapper, DemoChatUserMapper>();

		// Only the returns of the orders hub ask for an approval, so only their group has a destination.
		if (chat.Slack is { } slack)
		{
			builder.Services.AddSlackWorkflowApprovalGate(
				options =>
				{
					options.TaskHub = DemoHubs.ORDERS;
					options.Connection = slack.Connection;
					options.Routes[DemoApprovalAuthorizer.RETURNS_GROUP] = slack.Destination;
				},
				serviceKey: DemoHubs.ORDERS);
		}

		if (chat.Teams is { } teams)
		{
			builder.Services.AddTeamsWorkflowApprovalGate(
				options =>
				{
					options.TaskHub = DemoHubs.ORDERS;
					options.Routes[DemoApprovalAuthorizer.RETURNS_GROUP] = new TeamsApprovalRoute { Connection = teams.Connection, ConversationId = teams.Destination };
				},
				serviceKey: DemoHubs.ORDERS);
		}

		builder.Services.AddWorkflowChatApprovals(new WorkflowChatApprovalOptions
		{
			Slack = chat.Slack is null ? null : Allow(chat.Slack),
			Teams = chat.Teams is null ? null : Allow(chat.Teams),
		});
	}

	/// <summary>Gets one gate that shows each approval in the given gate and in every chat service that is set.</summary>
	/// <param name="services">The services of the app.</param>
	/// <param name="gate">The demo's own gate.</param>
	/// <param name="chat">The chat settings, or <see langword="null"/> without chat.</param>
	/// <returns><paramref name="gate"/> itself without chat.</returns>
	public static IWorkflowApprovalGate WithChatCards(this IServiceProvider services, IWorkflowApprovalGate gate, DemoChatOptions? chat)
	{
		if (chat is null)
		{
			return gate;
		}

		List<IWorkflowApprovalGate> gates = [gate];
		if (chat.Slack is not null)
		{
			gates.Add(services.GetRequiredKeyedService<SlackWorkflowApprovalGate>(DemoHubs.ORDERS));
		}

		if (chat.Teams is not null)
		{
			gates.Add(services.GetRequiredKeyedService<TeamsWorkflowApprovalGate>(DemoHubs.ORDERS));
		}

		// One dispatcher and one composite gate: a dispatcher for each would share the notices out between them.
		return new CompositeWorkflowApprovalGate(gates);
	}

	/// <summary>
	/// Makes every address but the first serve the chat callbacks only. Slack and Teams call from the internet, through a
	/// tunnel, and everything else the demo serves asks for no sign-in.
	/// </summary>
	/// <param name="app">The API app.</param>
	public static void UseDemoChatListener(this WebApplication app)
	{
		ArgumentNullException.ThrowIfNull(app);

		// The two callback paths as a whole, so that no other route under the same prefix is reached.
		string chat = $"{app.Services.GetRequiredService<WorkflowApiOptions>().RoutePrefix.TrimEnd('/')}/chat";
		PathString slack = new($"{chat}/slack");
		PathString teams = new($"{chat}/teams");
		app.Use((context, next) =>
		{
			// Read for each request: the ports are known only once the app listens.
			PathString path = context.Request.Path;
			if (context.Connection.LocalPort != new Uri(app.Urls.First()).Port
				&& !path.Equals(slack, StringComparison.OrdinalIgnoreCase) && !path.Equals(teams, StringComparison.OrdinalIgnoreCase))
			{
				context.Response.StatusCode = StatusCodes.Status404NotFound;
				return Task.CompletedTask;
			}

			return next(context);
		});
	}

	private static WorkflowChatProviderOptions Allow(DemoChatProviderOptions provider) => new()
	{
		Connection = provider.Connection,
		AllowedTenants = { provider.TenantId },
		AllowedTaskHubs = { DemoHubs.ORDERS },
	};
}
