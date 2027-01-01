// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// What MVC needs so that a body the formatter refused is answered with problem details.
/// </summary>
internal static class MvcSupport
{
	/// <summary>Why the formatters carry no AOT claim.</summary>
	public const string NOT_TRIMMABLE = "MVC finds controllers and binds their parameters by reflection.";

	/// <summary>The key of the request items under which the formatter leaves the response of a refused body.</summary>
	public static readonly object FailureKey = new();

	/// <summary>Adds the filter to the MVC options of an application, which has them only when it uses controllers.</summary>
	/// <param name="services">The services.</param>
	public static void Register(IServiceCollection services)
		=> services.Configure<MvcOptions>(o => o.Filters.Add(new RefusedBodyFilter()));

	// It runs before the filter of ApiController, which would answer with the model state alone.
	private sealed class RefusedBodyFilter : IActionFilter, IOrderedFilter
	{
		public int Order => -3000;

		public void OnActionExecuting(ActionExecutingContext context)
		{
			if (context.HttpContext.Items.TryGetValue(FailureKey, out object? failure))
			{
				// Only the formatter sets the item, always to a result.
				context.Result = new ResultAction((IResult)failure!);
			}
		}

		public void OnActionExecuted(ActionExecutedContext context)
		{
		}
	}

	private sealed class ResultAction(IResult result) : IActionResult
	{
		public Task ExecuteResultAsync(ActionContext context)
			=> result.ExecuteAsync(context.HttpContext);
	}
}
