// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Registers this API's authentication and authorization.
/// </summary>
internal static class WorkflowApiSecurityExtensions
{
	/// <summary>
	/// Adds JWT bearer authentication, optional API-key authentication, and the per-operation authorization
	/// policies.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="options">The API's configured options.</param>
	/// <param name="environment">The host environment, used to confine the authorization bypass to Development.</param>
	/// <returns>The service collection, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="services"/>, <paramref name="options"/>, or <paramref name="environment"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Authorization is disabled outside Development, or enabled without an authority, or a setting cannot work.
	/// </exception>
	/// <remarks>
	/// <strong>Both misconfigurations fail at startup rather than at request time.</strong> An API that boots with
	/// every endpoint anonymous emits no error, no log line, and no symptom until someone notices the data is
	/// public; an API whose authority is missing would reject every token instead, which at least announces
	/// itself, but is still better caught before the first request than on it.
	/// </remarks>
	public static IServiceCollection AddWorkflowApiSecurity(
		this IServiceCollection services,
		WorkflowApiOptions options,
		IHostEnvironment environment)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(environment);

		// Registered even without authorization, where the decision route still records who decided. TryAdd, so a host's
		// own registration wins whether it comes before or after this one.
		services.TryAddSingleton<IWorkflowApprovalUserResolver>(new SubjectWorkflowApprovalUserResolver(options.Authentication));

		// Also without authorization, where the claims still name who decided.
		ValidateUserClaimTypes(options.Authentication);

		if (options.Authentication.DisableAuthorization)
		{
			if (!environment.IsDevelopment())
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:DisableAuthorization is a development-only escape hatch, "
					+ $"but the host environment is '{environment.EnvironmentName}'. Remove the setting, or run in Development.");
			}

			// Every policy still exists and every endpoint still names one — only the requirement is dropped. That
			// keeps the bypass from hiding an endpoint whose policy was never registered, which is exactly the
			// mistake it would otherwise mask until the first non-development deployment.
			services.AddAuthorizationBuilder().AddPolicies(assertScopes: false);
			return services;
		}

		if (string.IsNullOrWhiteSpace(options.Authentication.Authority))
		{
			throw new InvalidOperationException(
				$"{WorkflowApiOptions.SECTION_NAME}:Authentication:Authority is required when authorization is enabled.");
		}

		if (string.IsNullOrWhiteSpace(options.Authentication.Audience))
		{
			// Audience is required for the same reason Authority is, and the failure it prevents is worse. Leaving it
			// blank does not reject tokens -- it turns audience validation OFF, so any correctly-signed token from the
			// same issuer is accepted here, including one minted for an entirely different application that happens to
			// share the identity provider. That is a working deployment with a token-confusion hole and no symptom.
			throw new InvalidOperationException(
				$"{WorkflowApiOptions.SECTION_NAME}:Authentication:Audience is required when authorization is enabled. "
				+ "Without it, audience validation is disabled and tokens issued for other applications by the same "
				+ "authority would be accepted.");
		}

		ValidateApiKeyFailureThrottle(options.Authentication.ApiKeyFailureThrottle);

		Dictionary<string, int> firstIndexOfKey = new(StringComparer.Ordinal);

		for (int index = 0; index < options.Authentication.ApiKeys.Count; index++)
		{
			WorkflowApiKeyOptions apiKey = options.Authentication.ApiKeys[index];

			// A blank key is what an unresolved secret placeholder leaves behind, and a blank scope list authorizes nothing:
			// either one means the configuration is not what its author meant, so refuse to start rather than run with it
			if (string.IsNullOrWhiteSpace(apiKey.Key))
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:ApiKeys:{index}:Key is blank. Set the key, or remove the entry.");
			}

			// The handler stops at the first key that matches, so a repeated key is dead configuration, and an unrestricted entry
			// ahead of a restricted one would silently win. The message names the entries, never the key.
			if (!firstIndexOfKey.TryAdd(apiKey.Key, index))
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:ApiKeys:{index}:Key repeats the key of entry {firstIndexOfKey[apiKey.Key]}, so it could never be used. Give each key its own value, or remove the entry.");
			}

			if (string.IsNullOrWhiteSpace(apiKey.Scopes))
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:ApiKeys:{index}:Scopes is blank, so the key could never authorize anything. Set the scopes, or remove the entry.");
			}

			if (apiKey.HubNames.Any(string.IsNullOrWhiteSpace))
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:ApiKeys:{index}:HubNames holds a blank name. Name the hubs, or leave the list empty for a key that reaches every hub.");
			}

			if (apiKey.WorkflowNames?.Any(string.IsNullOrWhiteSpace) == true)
			{
				throw new InvalidOperationException(
					$"{WorkflowApiOptions.SECTION_NAME}:Authentication:ApiKeys:{index}:WorkflowNames holds a blank name. Name the workflows, or leave the list out for a key that sees every name.");
			}
		}

		// Always registered, unlike before ApiKeys.Count gated it -- the store plane's policy is pinned to this
		// scheme (see AddPolicies below) and must be able to resolve it even when a deployment has configured no
		// static keys yet, e.g. one relying entirely on the admin-issued dynamic keys a IWorkflowApiKeyStore adds.
		// A second, independent header rather than a second Authorization scheme -- see ApiKeyAuthenticationHandler's
		// remarks. The policy scheme below only ever dispatches to ApiKey when X-API-Key is present, so a
		// Bearer-JWT caller's request is untouched by any of this, and a deployment with zero configured keys
		// simply fails every ApiKey-scheme authentication attempt rather than never registering the scheme.
		// The throttle on the guessing of API keys is on by default, wherever the API's security is added; TryAdd, so a host's own registration wins.
		services.TryAddSingleton(provider => new ApiKeyFailureThrottle(options.Authentication.ApiKeyFailureThrottle, provider.GetService<TimeProvider>() ?? TimeProvider.System));

		services
			.AddAuthentication(authentication => authentication.DefaultScheme = "Selector")
			.AddPolicyScheme("Selector", "Selector", policy => policy.ForwardDefaultSelector = context =>
				context.Request.Headers.ContainsKey("X-API-Key") ? "ApiKey" : JwtBearerDefaults.AuthenticationScheme)
			.AddJwtBearer(jwt =>
			{
				jwt.Authority = options.Authentication.Authority;
				jwt.Audience = options.Authentication.Audience;
				jwt.RequireHttpsMetadata = options.Authentication.RequireHttpsMetadata;
				jwt.TokenValidationParameters.ValidateAudience = true;

				// Claim types stay as the issuer spelled them. The default inbound mapping renames "scp" -- how Microsoft
				// Entra ID carries delegated scopes -- to a schemas.microsoft.com URI ScopeRequirement never looks for, so
				// such a token authenticated and was then refused as holding no scope at all.
				jwt.MapInboundClaims = false;
			})
			.AddScheme<AuthenticationSchemeOptions, ApiKeyAuthenticationHandler>("ApiKey", _ => { });

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, ScopeAuthorizationHandler>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, HubAuthorizationHandler>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, ApprovalDeciderAuthorizationHandler>());
		services.AddAuthorizationBuilder().AddPolicies(assertScopes: true);

		return services;
	}

	/// <summary>
	/// Refuses claim settings that would give nobody, or the wrong people, an approver id.
	/// </summary>
	/// <param name="authentication">The authentication options.</param>
	/// <exception cref="InvalidOperationException">A claim type is blank or listed twice, or the approver id takes <c>oid</c> without <c>tid</c>.</exception>
	private static void ValidateUserClaimTypes(WorkflowApiAuthenticationOptions authentication)
	{
		const string SECTION = WorkflowApiOptions.SECTION_NAME + ":Authentication";
		ValidateClaimTypes(authentication.ApproverIdClaimTypes, $"{SECTION}:{nameof(WorkflowApiAuthenticationOptions.ApproverIdClaimTypes)}");
		ValidateClaimTypes(authentication.RequiredUserClaimTypes, $"{SECTION}:{nameof(WorkflowApiAuthenticationOptions.RequiredUserClaimTypes)}");

		// Claim types compare without regard to case, as a principal finds them.
		if (authentication.ApproverIdClaimTypes.Contains("oid", StringComparer.OrdinalIgnoreCase)
			&& !authentication.ApproverIdClaimTypes.Contains("tid", StringComparer.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException(
				$"{SECTION}:{nameof(WorkflowApiAuthenticationOptions.ApproverIdClaimTypes)} has oid without tid. An object id means something only inside its tenant, so list both.");
		}
	}

	private static void ValidateClaimTypes(IReadOnlyList<string> claimTypes, string setting)
	{
		if (claimTypes.Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidOperationException($"{setting} holds a blank claim type. Name the claims, or leave the list empty.");
		}

		if (claimTypes.Distinct(StringComparer.OrdinalIgnoreCase).Count() != claimTypes.Count)
		{
			throw new InvalidOperationException($"{setting} lists a claim type twice.");
		}
	}

	/// <summary>
	/// Refuses a throttle setting that would make the throttle block every caller or none, naming the setting; nothing is checked while the throttle is off.
	/// </summary>
	/// <param name="throttle">The throttle options.</param>
	/// <exception cref="InvalidOperationException">A limit, the key prefix length or the table size is not above zero, or the window is not above zero and at most one hour.</exception>
	private static void ValidateApiKeyFailureThrottle(ApiKeyFailureThrottleOptions throttle)
	{
		if (!throttle.Enabled)
		{
			return;
		}

		const string SECTION = WorkflowApiOptions.SECTION_NAME + ":Authentication:ApiKeyFailureThrottle";
		RequirePositive(throttle.MaxFailuresPerAddress, $"{SECTION}:{nameof(ApiKeyFailureThrottleOptions.MaxFailuresPerAddress)}");
		RequirePositive(throttle.MaxFailuresPerKeyPrefix, $"{SECTION}:{nameof(ApiKeyFailureThrottleOptions.MaxFailuresPerKeyPrefix)}");
		RequirePositive(throttle.MaxTrackedEntries, $"{SECTION}:{nameof(ApiKeyFailureThrottleOptions.MaxTrackedEntries)}");
		RequirePositive(throttle.KeyPrefixLength, $"{SECTION}:{nameof(ApiKeyFailureThrottleOptions.KeyPrefixLength)}");
		if (throttle.Window <= TimeSpan.Zero || throttle.Window > TimeSpan.FromHours(1))
		{
			throw new InvalidOperationException($"{SECTION}:{nameof(ApiKeyFailureThrottleOptions.Window)} must be above zero and at most one hour. Set it, or switch the throttle off with {SECTION}:Enabled.");
		}
	}

	/// <summary>
	/// Requires a count above zero.
	/// </summary>
	/// <param name="value">The setting.</param>
	/// <param name="name">The configuration key of the setting, for the message.</param>
	/// <exception cref="InvalidOperationException"><paramref name="value"/> is zero or negative.</exception>
	private static void RequirePositive(int value, string name)
	{
		if (value <= 0)
		{
			throw new InvalidOperationException($"{name} must be above zero. Set it, or switch the throttle off.");
		}
	}

	/// <summary>
	/// Registers one policy per entry in <see cref="WorkflowApiPolicies.All"/>.
	/// </summary>
	/// <param name="builder">The authorization builder to register against.</param>
	/// <param name="assertScopes">Whether each policy requires its scope, or only an authenticated caller.</param>
	/// <returns>The builder, for chaining.</returns>
	private static AuthorizationBuilder AddPolicies(this AuthorizationBuilder builder, bool assertScopes)
	{
		foreach (string policy in WorkflowApiPolicies.All)
		{
			builder.AddPolicy(policy, configure =>
			{
				if (!assertScopes)
				{
					configure.RequireAssertion(static _ => true);
					return;
				}

				configure.RequireAuthenticatedUser().AddRequirements(new ScopeRequirement(policy));

				// Every route but the hub list names its task hub, which a hub claim is checked against. The hub list
				// has none: the requirement would refuse every hub-restricted caller, so its handler filters the answer
				// by that claim instead.
				bool isHubList = string.Equals(policy, WorkflowApiPolicies.HUBS_LIST, StringComparison.Ordinal);
				if (!isHubList)
				{
					configure.AddRequirements(new HubRequirement());
				}

				// The store plane's credential is a worker's API key, never a caller's JWT -- pinning the scheme
				// (not just requiring the scope) is what makes that a hard boundary rather than a convention a
				// sufficiently-scoped JWT could slip through.
				if (string.Equals(policy, WorkflowApiPolicies.STORE, StringComparison.Ordinal))
				{
					configure.AddAuthenticationSchemes("ApiKey");
				}

				// A decision is a person's: an application's own token is a bearer token too, so the scheme pin below is not
				// enough on its own.
				bool isDecision = string.Equals(policy, WorkflowApiPolicies.APPROVALS_DECIDE, StringComparison.Ordinal);
				if (isDecision)
				{
					configure.AddRequirements(new ApprovalDeciderRequirement());
				}

				// The inverse pin: an API key -- including one this same plane just issued -- must never satisfy
				// admin, or key issuance would be a key-mints-more-keys escalation path back into itself. Nor the
				// hub list, whose per-caller filtering reads a JWT claim an API key never carries, nor an approval
				// decision, which an API key can never be a signed-in user for.
				if (isHubList || isDecision || string.Equals(policy, WorkflowApiPolicies.ADMIN, StringComparison.Ordinal))
				{
					configure.AddAuthenticationSchemes(JwtBearerDefaults.AuthenticationScheme);
				}
			});
		}

		return builder;
	}
}
