// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// Authenticates a caller presenting a configured API key in the <c>X-API-Key</c> header.
/// </summary>
/// <remarks>
/// A dedicated header rather than an <c>Authorization: ApiKey</c> scheme, so this convention never overlaps with
/// the JWT Bearer scheme's own use of <c>Authorization</c> — the two headers are independent, and
/// <c>WorkflowApiSecurityExtensions</c>'s policy-scheme dispatch routes on which one is present.
/// <para>
/// Takes <see cref="WorkflowApiOptions"/> directly rather than defining a second, scheme-specific options type —
/// one source of truth for the configured keys, matching <see cref="WorkflowApiAuthenticationOptions.ApiKeys"/>.
/// Not <see cref="IOptions{TOptions}"/> of it: <c>WorkflowApiServiceCollectionExtensions.AddWorkflowApi</c>
/// registers the bound <see cref="WorkflowApiOptions"/> as a plain singleton
/// (<c>services.AddSingleton(options)</c>), never wired into the Options system — requesting
/// <c>IOptions&lt;WorkflowApiOptions&gt;</c> here would silently resolve a fresh, default-constructed instance
/// instead (found by running the tests: every key looked "unconfigured" even though the host had one).
/// </para>
/// <para>
/// <strong>What a failed attempt costs.</strong> A presented key that no configured key matches and that is shorter than 32
/// characters is refused without a lookup, because <see cref="IWorkflowApiKeyStore"/> holds no key that short. A longer one
/// reaches <see cref="IWorkflowApiKeyStore.ValidateKeyAsync"/>.
/// </para>
/// <para>
/// <strong>The failure throttle.</strong> A key that matched nothing is counted by <see cref="ApiKeyFailureThrottle"/>, per client address and per key
/// prefix. When a limit is reached, a request that presents a key is refused with <c>429 Too Many Requests</c> and a <c>Retry-After</c> header before any
/// comparison or lookup: a valid key presented by a blocked caller is refused as well, and a static key does not bypass the block. A key that matched
/// (a configured key, or one the store accepted) is never counted, even when the hub check then refuses it, because the secret was not a guess. A request
/// without the header, or with a blank one, is not counted and not throttled.
/// </para>
/// </remarks>
/// <param name="schemeOptions">The base handler's own per-scheme options (unused beyond what the base class needs).</param>
/// <param name="loggerFactory">Supplies this handler's logger, required by the base class.</param>
/// <param name="encoder">Required by the base class; unused here since this scheme issues no redirects.</param>
/// <param name="apiOptions">Supplies the configured API keys to validate against.</param>
/// <param name="throttle">Counts the keys that matched nothing and blocks a caller that guesses.</param>
/// <param name="apiKeyStore">
/// Resolved from DI when a host registers one (e.g. via <c>AddPostgreSqlApiKeyStore</c>); <see langword="null"/>
/// otherwise, via the default-value fallback the built-in DI container applies when a constructor parameter can't
/// be resolved. A deployment that never registers one runs the static-key-only path, unchanged.
/// </param>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via dependency injection.")]
internal sealed class ApiKeyAuthenticationHandler(
	IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
	ILoggerFactory loggerFactory,
	UrlEncoder encoder,
	WorkflowApiOptions apiOptions,
	ApiKeyFailureThrottle throttle,
	IWorkflowApiKeyStore? apiKeyStore = null)
	: AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
	private const string HEADER_NAME = "X-API-Key";

	/// <summary>The length no issued key is shorter than. Only the length: the format of a key belongs to the store that issues it.</summary>
	private const int MINIMUM_DYNAMIC_KEY_LENGTH = 32;

	/// <summary>The key of <c>HttpContext.Items</c> under which a throttled request keeps the delay after which it may try again.</summary>
	private const string RETRY_AFTER_ITEM = "GoldBull.Workflow.Api.ApiKeyThrottleRetryAfter";

	/// <inheritdoc/>
	protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
	{
		if (!Request.Headers.TryGetValue(HEADER_NAME, out StringValues headerValues))
		{
			return AuthenticateResult.NoResult();
		}

		string presentedKey = headerValues.ToString();
		if (string.IsNullOrWhiteSpace(presentedKey))
		{
			// An empty header names no key: it must match nothing, not even a configured key that is itself empty, and it
			// is not worth a dynamic lookup
			return AuthenticateResult.NoResult();
		}

		ApiKeyThrottleDecision decision = throttle.TryAcquire(Context.Connection.RemoteIpAddress, presentedKey);
		if (!decision.Allowed)
		{
			Context.Items[RETRY_AFTER_ITEM] = decision.RetryAfter;
			return AuthenticateResult.Fail("Too many API keys were refused for this caller or key prefix.");
		}

		byte[] presentedKeyBytes = Encoding.UTF8.GetBytes(presentedKey);
		string? taskHub = Context.GetRouteValue("taskHub") as string;

		for (int index = 0; index < apiOptions.Authentication.ApiKeys.Count; index++)
		{
			WorkflowApiKeyOptions configuredKey = apiOptions.Authentication.ApiKeys[index];
			byte[] configuredKeyBytes = Encoding.UTF8.GetBytes(configuredKey.Key);

			// Constant-time comparison — the one direct secret comparison in this scheme, and the only place a
			// timing side-channel could leak how many leading bytes of a guessed key were correct. Returns false
			// immediately for a length mismatch rather than throwing, so no separate length check is needed first.
			if (CryptographicOperations.FixedTimeEquals(configuredKeyBytes, presentedKeyBytes))
			{
				// The hub check runs only after the secret already matched, so it adds no new timing side-channel.
				// A restricted key naming specific hubs was an explicit administrative choice - fail outright
				// rather than falling through to the dynamic-key store below.
				if (taskHub is not null && !configuredKey.AuthorizesHub(taskHub))
				{
					WorkflowApiSecurityLog.StaticApiKeyHubMismatch(Logger, taskHub);
					return AuthenticateResult.Fail("The presented API key does not authorize this task hub.");
				}

				return Success($"configured:{index}", configuredKey.Scopes, configuredKey.HubNames, configuredKey.WorkflowNames ?? ["*"]);
			}
		}

		// Static keys are checked first and require no I/O; only a caller a static key didn't already satisfy
		// pays for the dynamic lookup, and only when a host actually registered one and the key is long enough to be one of its.
		if (apiKeyStore is not null && taskHub is not null && presentedKey.Length >= MINIMUM_DYNAMIC_KEY_LENGTH)
		{
			ApiKeyGrant? grant = await ValidateDynamicKeyAsync(apiKeyStore, taskHub, presentedKey, Context.RequestAborted).ConfigureAwait(false);
			if (grant is not null)
			{
				return Success("issued", grant.Scopes, [], grant.WorkflowNames);
			}
		}

		throttle.RecordFailure(Context.Connection.RemoteIpAddress, presentedKey);
		return AuthenticateResult.Fail("The presented API key does not match any configured or registered key.");
	}

	/// <inheritdoc/>
	protected override Task HandleChallengeAsync(AuthenticationProperties properties)
	{
		if (Context.Items.TryGetValue(RETRY_AFTER_ITEM, out object? value) && value is TimeSpan retryAfter)
		{
			// Whole seconds, rounded up and at least one, as the header requires; the body is the problem details that the status code pages write for an empty 4xx answer.
			Response.StatusCode = (int)HttpStatusCode.TooManyRequests;
			Response.Headers.RetryAfter = Math.Max(1, (long)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			return Task.CompletedTask;
		}

		return base.HandleChallengeAsync(properties);
	}

	/// <summary>Looks a presented key up in the key store, with its workflow names where the store keeps them.</summary>
	/// <param name="store">The key store.</param>
	/// <param name="taskHub">The hub the key must authorize.</param>
	/// <param name="presentedKey">The raw key value.</param>
	/// <param name="cancellationToken">A token to observe while validating.</param>
	/// <returns>The grant, or <see langword="null"/> if no active key matches. A store that keeps no names grants every name.</returns>
	private static async Task<ApiKeyGrant?> ValidateDynamicKeyAsync(IWorkflowApiKeyStore store, string taskHub, string presentedKey, CancellationToken cancellationToken)
	{
		if (store is IWorkflowNamedApiKeyStore named)
		{
			return await named.ValidateKeyGrantAsync(taskHub, presentedKey, cancellationToken).ConfigureAwait(false);
		}

		string? scopes = await store.ValidateKeyAsync(taskHub, presentedKey, cancellationToken).ConfigureAwait(false);
		return scopes is null ? null : new ApiKeyGrant { Scopes = scopes, WorkflowNames = ["*"] };
	}

	/// <summary>Builds a successful <see cref="AuthenticateResult"/> carrying the matched key's scopes as a <c>scope</c> claim, its hubs as hub claims and its workflow names.</summary>
	/// <param name="keyId">Which key was used, for an audit log; no part of the key.</param>
	/// <param name="scopes">The space-delimited scopes the matched key grants.</param>
	/// <param name="hubNames">The hubs the matched key is restricted to; empty for a key that reaches every hub.</param>
	/// <param name="workflowNames">The workflow name patterns of the matched key.</param>
	/// <returns>The authentication result.</returns>
	private AuthenticateResult Success(string keyId, string scopes, IReadOnlyList<string> hubNames, IReadOnlyList<string> workflowNames)
	{
		// A key restricted to some hubs carries them as the hub claim a JWT would, so every check that reads the claim (the
		// hub requirement, the hub list's filter) treats the key like the token it stands in for, also where the route has
		// no task hub to compare against the key's own list
		ClaimsIdentity identity = new([new Claim("scope", scopes), new Claim(WorkflowApiKeyClaims.ID_CLAIM_TYPE, keyId), .. hubNames.Select(static hub => new Claim(HubRequirement.CLAIM_TYPE, hub)), .. WorkflowApiKeyClaims.Create(workflowNames)], WorkflowApiKeyClaims.AUTHENTICATION_TYPE);
		AuthenticationTicket ticket = new(new ClaimsPrincipal(identity), Scheme.Name);
		return AuthenticateResult.Success(ticket);
	}
}
