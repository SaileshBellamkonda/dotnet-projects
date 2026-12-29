// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Api.Security;

// Makes the signed in user the audit actor of whatever a request writes.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the endpoint filter pipeline.")]
internal sealed class CallerActorFilter : IEndpointFilter
{
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		HttpContext http = context.HttpContext;

		if (HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method))
		{
			return await next(context).ConfigureAwait(false);
		}

		if (CallerIdentity.Name(http) is not { } name)
		{
			return TypedResults.Problem(
				title: "The signed in account has no identifier.",
				statusCode: StatusCodes.Status403Forbidden);
		}

		using (OpsRotaPlusAuditActor.Begin(name))
		{
			return await next(context).ConfigureAwait(false);
		}
	}
}
