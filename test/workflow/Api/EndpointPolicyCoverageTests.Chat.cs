// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Endpoints;
using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api;

/// <summary>
/// The chat routes, which no sample host maps, so this reads them from a host that maps both.
/// </summary>
public sealed partial class EndpointPolicyCoverageTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void EveryChatRoute_IsAnonymous_VerifiedByItsHandler_AndDeclaresHowItHandlesNames()
	{
		using ChatTestHost host = new();
		host.Options.Teams = new WorkflowChatProviderOptions { Connection = "teams" };

		List<RouteEndpoint> routes = [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints
			.OfType<RouteEndpoint>()
			.Where(static endpoint => endpoint.RoutePattern.RawText!.Contains("/chat/", StringComparison.Ordinal))];

		// Both routes, so that a filter which matched nothing could not pass what follows.
		Assert.Equal(
			["ReceiveSlackApprovalAction", "ReceiveTeamsApprovalAction"],
			routes.Select(static endpoint => endpoint.Metadata.GetMetadata<IEndpointNameMetadata>()?.EndpointName).Order(StringComparer.Ordinal));
		Assert.All(routes, static endpoint =>
		{
			Assert.Equal(["POST"], endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods);
			// No credential of this API: the marker states that the handler verifies the sender.
			Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
			Assert.NotNull(endpoint.Metadata.GetMetadata<WebhookEndpointMarker>());
			Assert.Empty(endpoint.Metadata.OfType<IAuthorizeData>());
			Assert.Equal(WorkflowNameTreatment.EnforcedByHandler, endpoint.Metadata.GetMetadata<WorkflowNameTreatmentMetadata>()?.Treatment);
		});
	}
}
