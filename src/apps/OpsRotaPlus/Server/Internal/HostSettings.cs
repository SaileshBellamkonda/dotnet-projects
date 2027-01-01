// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Configuration;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>The settings the host reads before it registers anything, checked so that an unsafe one stops the start.</summary>
internal static class HostSettings
{
	public const string SECTION = "OpsRotaPlus";

	// What OpsRotaPlus.Workflow registers; its names are not public.
	public const string IntakeWorkflowName = "OpsRotaPlus/IntakeAlert";

	public const string IntakeWorkflowVersion = "V1";

	/// <summary>Reads whether the host serves the screens.</summary>
	/// <returns><see langword="true"/> unless a host that serves only the API says otherwise.</returns>
	public static bool ReadScreens(IConfiguration configuration)
	{
		const string PATH = $"{SECTION}:Screens:Enabled";
		string? value = configuration[PATH];
		if (string.IsNullOrWhiteSpace(value))
		{
			return true;
		}

		return bool.TryParse(value, out bool enabled) ? enabled : throw new InvalidOperationException($"{PATH} must be true or false.");
	}

	/// <summary>Reads the identity provider of the API. There is no setting that turns authentication off.</summary>
	/// <returns>The authority and the audience of the tokens the API accepts.</returns>
	public static (string Authority, string Audience) ReadAuthentication(IConfiguration configuration)
	{
		string? authority = configuration["Authentication:Authority"];
		if (!Uri.TryCreate(authority, UriKind.Absolute, out Uri? address) || address.Scheme != Uri.UriSchemeHttps)
		{
			throw new InvalidOperationException("Authentication:Authority must be the https address of the OpenID Connect issuer.");
		}

		string? audience = configuration["Authentication:Audience"];
		return string.IsNullOrWhiteSpace(audience)
			? throw new InvalidOperationException("Authentication:Audience is required: without it a token issued for another application would be accepted.")
			: (authority!, audience);
	}

	/// <summary>Reads one of the connection strings, which may be a <c>secret:</c> reference.</summary>
	public static async Task<string> ReadConnectionStringAsync(
		IConfiguration configuration,
		SecretSettings secrets,
		string name,
		string? fallback = null,
		CancellationToken cancellationToken = default)
	{
		string path = $"ConnectionStrings:{name}";
		string? value = configuration.GetConnectionString(name);
		if (string.IsNullOrWhiteSpace(value))
		{
			return fallback ?? throw new InvalidOperationException($"{path} is required.");
		}

		return await secrets.ResolveAsync(path, value, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Builds the settings of the webhook receiver: the hooks of <c>WorkflowApi:Webhooks</c> on the one task hub of this host.
	/// </summary>
	/// <remarks>
	/// Only the hooks, the route prefix and the throttle of refused deliveries come from the <c>WorkflowApi</c> section. The
	/// host maps no other route of the workflow API, and its authentication is the one of the OpsRotaPlus API, so that no
	/// setting of that section can open a route or add an API key.
	/// </remarks>
	public static WorkflowApiOptions ReadWorkflowApi(IConfiguration configuration, string taskHub, string authority, string audience)
	{
		WorkflowApiOptions bound = configuration.GetSection(WorkflowApiOptions.SECTION_NAME).Get<WorkflowApiOptions>() ?? new WorkflowApiOptions();

		// A hook of this host starts the intake on its task hub, so a hook need not say so.
		foreach (WorkflowWebhookOptions hook in bound.Webhooks.Values)
		{
			if (string.IsNullOrEmpty(hook.TaskHub))
			{
				hook.TaskHub = taskHub;
			}

			if (string.IsNullOrEmpty(hook.WorkflowName))
			{
				hook.WorkflowName = IntakeWorkflowName;
				hook.WorkflowVersion ??= IntakeWorkflowVersion;
			}
		}

		return new WorkflowApiOptions
		{
			RoutePrefix = bound.RoutePrefix,
			Webhooks = bound.Webhooks,
			TaskHubs = new Dictionary<string, TaskHubOptions>(StringComparer.Ordinal) { [taskHub] = new TaskHubOptions() },
			Authentication = new WorkflowApiAuthenticationOptions
			{
				Authority = authority,
				Audience = audience,
				ApiKeyFailureThrottle = bound.Authentication.ApiKeyFailureThrottle,
			},
		};
	}
}
