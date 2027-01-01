// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api;

/// <summary>
/// Maps the routes of the OpsRotaPlus API.
/// </summary>
public static class OpsRotaPlusApiEndpointRouteBuilderExtensions
{
	internal const string BASE_PATH = "/opsrotaplus/v1";

	internal const string DOCUMENT_NAME = "opsrotaplus";

	/// <summary>
	/// Maps the OpsRotaPlus API under <c>/opsrotaplus/v1</c>.
	/// </summary>
	/// <param name="endpoints">The route builder to add the routes to.</param>
	/// <returns>The same <paramref name="endpoints"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoints"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when no <see cref="IOpsRotaPlusHandOverNotifier"/> is registered.</exception>
	/// <remarks>
	/// Call <c>AddOpsRotaPlusApi</c> first, and register authentication, the stores and alert service of the product, a contact resolver and a
	/// hand-over notifier.
	/// Every route names a policy of <c>OpsRotaPlusApiPolicyNames</c>, except the acknowledge link, which is anonymous
	/// and rate limited. The OpenAPI document is served at <c>/opsrotaplus/v1/openapi/opsrotaplus.json</c> to callers who
	/// may read.
	/// </remarks>
	public static IEndpointRouteBuilder MapOpsRotaPlusApi(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);

		// Without a notifier an override would move pages and nobody would hear of it.
		if (endpoints.ServiceProvider.GetService<IServiceProviderIsService>()?.IsService(typeof(IOpsRotaPlusHandOverNotifier)) == false)
		{
			throw new InvalidOperationException(
				$"The OpsRotaPlus API needs an {nameof(IOpsRotaPlusHandOverNotifier)}. AddOpsRotaPlusAlertService of the workflow library registers one.");
		}

		// The actor filter comes first, so that the store sees the caller for everything a request writes.
		RouteGroupBuilder api = endpoints.MapGroup(BASE_PATH)
			.AddEndpointFilter<CallerActorFilter>()
			.AddEndpointFilter<StoreErrorFilter>()
			.WithGroupName(DOCUMENT_NAME)
			.ProducesProblem(StatusCodes.Status401Unauthorized)
			.ProducesProblem(StatusCodes.Status403Forbidden);

		UserEndpoints.Map(api);
		GroupEndpoints.Map(api);
		AssignmentGroupEndpoints.Map(api);
		ShiftEndpoints.Map(api);
		EscalationLevelEndpoints.Map(api);
		AutomationRuleEndpoints.Map(api);
		OnCallEndpoints.Map(api);
		OverrideEndpoints.Map(api);
		MeEndpoints.Map(api);
		ScheduleEndpoints.Map(api);
		CalendarFeedEndpoints.Map(api);
		SlaTargetEndpoints.Map(api);
		AlertEndpoints.Map(api);
		AcknowledgeEndpoints.Map(endpoints.MapGroup(BASE_PATH));
		CalendarEndpoints.Map(endpoints.MapGroup(BASE_PATH));

		endpoints.MapOpenApi($"{BASE_PATH}/openapi/{{documentName}}.json")
			.WithName("GetOpsRotaPlusOpenApiDocument")
			.RequireAuthorization(OpsRotaPlusApiPolicyNames.READ);

		return endpoints;
	}
}
