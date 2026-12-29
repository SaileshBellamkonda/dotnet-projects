// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Data.Common;

using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.OpsRotaPlus.Api.Internal;

// Turns what the store refuses into a problem response. Nothing of the exception reaches the caller: its message quotes
// statements, tables and values.
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the endpoint filter pipeline.")]
internal sealed class StoreErrorFilter : IEndpointFilter
{
	public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		try
		{
			return await next(context).ConfigureAwait(false);
		}
		catch (DbException exception) when (exception.SqlState is "23505" or "23503" or "23P01")
		{
			return Problem(StatusCodes.Status409Conflict, "The change conflicts with what is stored.");
		}
		catch (DbException exception) when (exception.SqlState is { } state && (state.StartsWith("22", StringComparison.Ordinal) || state.StartsWith("23", StringComparison.Ordinal)))
		{
			return Problem(StatusCodes.Status400BadRequest, "A value is not allowed.");
		}
		catch (ArgumentException)
		{
			return Problem(StatusCodes.Status400BadRequest, "The request is not valid.");
		}
	}

	private static ProblemHttpResult Problem(int status, string title) => TypedResults.Problem(title: title, statusCode: status);
}
