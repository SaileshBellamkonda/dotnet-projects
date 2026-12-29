// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.OpsRotaPlus.Api.Internal;

internal static class Paging
{
	public const int DEFAULT_TAKE = 100;

	public const int MAX_TAKE = 500;

	// What is wrong with skip and take, or null.
	public static ValidationProblem? Check(int? skip, int? take)
	{
		RequestErrors errors = new();
		errors.RequireAtLeast("skip", skip, 0);
		errors.RequireAtLeast("take", take, 1);

		if (take > MAX_TAKE)
		{
			errors.Add("take", $"The value must be at most {MAX_TAKE.ToString(CultureInfo.InvariantCulture)}.");
		}

		return errors.Any ? errors.ToProblem() : null;
	}

	// The store returns whole lists, so a page is cut here from a list in a fixed order.
	public static ListResponse<TResponse> Cut<TItem, TResponse>(IEnumerable<TItem> ordered, int? skip, int? take, Func<TItem, TResponse> map)
	{
		List<TItem> items = [.. ordered];

		return new ListResponse<TResponse>
		{
			Items = [.. items.Skip(skip ?? 0).Take(take ?? DEFAULT_TAKE).Select(map)],
			TotalCount = items.Count
		};
	}

	public static Results<Ok<ListResponse<TResponse>>, ValidationProblem> Page<TItem, TResponse>(
		IEnumerable<TItem> ordered,
		int? skip,
		int? take,
		Func<TItem, TResponse> map)
		=> Check(skip, take) is { } problem ? problem : TypedResults.Ok(Cut(ordered, skip, take, map));
}
