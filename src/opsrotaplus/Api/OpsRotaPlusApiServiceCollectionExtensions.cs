// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Api.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Adds the services of the OpsRotaPlus API.
/// </summary>
public static class OpsRotaPlusApiServiceCollectionExtensions
{
	/// <summary>
	/// Adds the policies and other services the OpsRotaPlus API needs.
	/// </summary>
	/// <param name="services">The service collection to add to.</param>
	/// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
	/// <returns>The same <paramref name="services"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="services"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the claim type is blank, a rate limit is below 1 or the public base address is not https.</exception>
	/// <remarks>
	/// The host registers authentication, the store of the product and the alert service. Each policy of
	/// <c>OpsRotaPlusApiPolicyNames</c> requires an authenticated caller with the scope of its name. A host replaces one
	/// by adding a policy of that name, before or after this call.
	/// </remarks>
	public static IServiceCollection AddOpsRotaPlusApi(this IServiceCollection services, OpsRotaPlusApiOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(services);
		options ??= new OpsRotaPlusApiOptions();

		if (string.IsNullOrWhiteSpace(options.UserClaimType))
		{
			throw new InvalidOperationException("The claim type that names the caller is blank.");
		}

		if (options.AcknowledgeRequestsPerAddressPerMinute < 1 || options.AcknowledgeRequestsPerMinute < 1)
		{
			throw new InvalidOperationException("The rate limits of the acknowledge link must be at least 1.");
		}

		if (options.CalendarRequestsPerAddressPerMinute < 1 || options.CalendarRequestsPerMinute < 1)
		{
			throw new InvalidOperationException("The rate limits of the calendar feeds must be at least 1.");
		}

		if (options.PublicBaseAddress is { } address && !(address.IsAbsoluteUri && address.Scheme == Uri.UriSchemeHttps))
		{
			throw new InvalidOperationException("The public base address must be an absolute https address.");
		}

		services.AddSingleton(options);
		services.TryAddKeyedSingleton(AnonymousRateLimiter.ACKNOWLEDGE,
			(_, _) => new AnonymousRateLimiter(options.AcknowledgeRequestsPerAddressPerMinute, options.AcknowledgeRequestsPerMinute));
		services.TryAddKeyedSingleton(AnonymousRateLimiter.CALENDAR,
			(_, _) => new AnonymousRateLimiter(options.CalendarRequestsPerAddressPerMinute, options.CalendarRequestsPerMinute));
		services.AddProblemDetails();

		// A document of its own, so that it stands next to the documents of other APIs of the same host.
		services.AddOpenApi(
			OpsRotaPlusApiEndpointRouteBuilderExtensions.DOCUMENT_NAME,
			static openApi => openApi.ShouldInclude = static description => description.GroupName == OpsRotaPlusApiEndpointRouteBuilderExtensions.DOCUMENT_NAME);
		services.AddAuthorization();
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IAuthorizationHandler, ScopeAuthorizationHandler>());

		// After every AddPolicy of the host, so a policy of the host stays.
		services.PostConfigure<AuthorizationOptions>(static authorization =>
		{
			foreach (string name in OpsRotaPlusApiPolicyNames.All)
			{
				if (authorization.GetPolicy(name) is null)
				{
					authorization.AddPolicy(name, policy => policy.RequireAuthenticatedUser().AddRequirements(new ScopeRequirement(name)));
				}
			}
		});

		return services;
	}
}
