// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

using GoldBull.Ui;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Server;

/// <summary>Maps the endpoints a browser calls with the sign-in cookie.</summary>
/// <remarks>
/// The endpoints answer for themselves instead of using an authorization policy, so that no answer is turned into a
/// redirect or an error page: 401 without a signed-in user, 403 without the anti-forgery header or from another site. A
/// body is read only after those checks, and no answer is cached.
/// </remarks>
public static partial class DashboardEndpointRouteBuilderExtensions
{
	// A definition holds at most 256 KiB; the rest is room for the way it is written.
	private const int MAXIMUM_BODY = 512 * 1024;

	private const string ID = "{id:guid}";

	/// <summary>Maps the dashboard endpoints below <c>_dashboards</c>.</summary>
	/// <param name="endpoints">The application.</param>
	/// <returns><paramref name="endpoints"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="endpoints"/> is <see langword="null"/>.</exception>
	public static IEndpointRouteBuilder MapDashboardsEndpoints(this IEndpointRouteBuilder endpoints)
	{
		ArgumentNullException.ThrowIfNull(endpoints);

		RouteGroupBuilder group = endpoints.MapGroup(DashboardEndpointPaths.ROOT);
		group.AllowAnonymous().WithMetadata(new SkipStatusCodePagesAttribute());

		group.MapGet(string.Empty, Guarded(static async (context, catalog) =>
			Answer(await catalog.ListAsync(context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.IReadOnlyListDashboardSummary)));
		group.MapPost(string.Empty, Guarded(static async (context, catalog) =>
			await ReadAsync(context, DashboardDefinitionJson.Deserialize).ConfigureAwait(false) is { } definition
				? Answer(await catalog.CreateAsync(definition, context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.Dashboard)
				: Unreadable()));
		group.MapGet(ID, Guarded(static async (context, catalog) =>
			Answer(await catalog.GetAsync(IdOf(context), context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.Dashboard)));
		group.MapPut(ID, Guarded(static async (context, catalog) =>
			long.TryParse(context.Request.Query["version"], NumberStyles.None, CultureInfo.InvariantCulture, out long version)
				&& await ReadAsync(context, DashboardDefinitionJson.Deserialize).ConfigureAwait(false) is { } definition
				? Answer(await catalog.UpdateAsync(IdOf(context), version, definition, context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.Dashboard)
				: Unreadable()));
		group.MapDelete(ID, Guarded(static async (context, catalog) =>
			Answer(await catalog.DeleteAsync(IdOf(context), context.RequestAborted).ConfigureAwait(false))));
		group.MapPost(ID + "/copy", Guarded(static async (context, catalog) =>
			await ReadAsync(context, static json => JsonSerializer.Deserialize(json, DashboardHttpJsonContext.Default.DashboardCopyRequest)).ConfigureAwait(false) is { } copy
				? Answer(await catalog.CopyAsync(IdOf(context), copy.Title, context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.Dashboard)
				: Unreadable()));
		group.MapGet(ID + "/shares", Guarded(static async (context, catalog) =>
			Answer(await catalog.GetSharesAsync(IdOf(context), context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.IReadOnlyListDashboardShare)));
		group.MapPut(ID + "/shares", Guarded(static async (context, catalog) =>
			await ReadAsync(context, static json => JsonSerializer.Deserialize(json, DashboardHttpJsonContext.Default.IReadOnlyListDashboardShare)).ConfigureAwait(false) is { } shares
				&& shares.All(static share => share is not null)
				? Answer(await catalog.SetSharesAsync(IdOf(context), shares, context.RequestAborted).ConfigureAwait(false))
				: Unreadable()));
		group.MapPut(ID + "/preference", Guarded(static async (context, catalog) =>
			await ReadAsync(context, static json => JsonSerializer.Deserialize(json, DashboardHttpJsonContext.Default.DashboardPreference)).ConfigureAwait(false) is { } preference
				? Answer(await catalog.SetPreferenceAsync(IdOf(context), preference, context.RequestAborted).ConfigureAwait(false))
				: Unreadable()));
		group.MapGet(ID + "/revisions", Guarded(static async (context, catalog) =>
			Answer(await catalog.ListRevisionsAsync(IdOf(context), context.RequestAborted).ConfigureAwait(false), DashboardHttpJsonContext.Default.IReadOnlyListDashboardRevision)));
		group.MapGet(ID + "/revisions/{version:long}", Guarded(static async (context, catalog) =>
			Answer(
				await catalog.GetRevisionAsync(IdOf(context), long.Parse((string)context.Request.RouteValues["version"]!, CultureInfo.InvariantCulture), context.RequestAborted).ConfigureAwait(false),
				DashboardHttpJsonContext.Default.DashboardDefinition)));

		return endpoints;
	}

	private static RequestDelegate Guarded(Func<HttpContext, IDashboardCatalog, Task<IResult>> handle) => async context =>
	{
		context.Response.Headers.CacheControl = "no-store";
		IResult result = context.User.Identity?.IsAuthenticated != true ? Results.StatusCode(StatusCodes.Status401Unauthorized)
			: !IsFromThisSite(context.Request) ? Results.StatusCode(StatusCodes.Status403Forbidden)
			: await handle(context, context.RequestServices.GetRequiredService<IDashboardCatalog>()).ConfigureAwait(false);

		await result.ExecuteAsync(context).ConfigureAwait(false);
	};

	// The header cannot be set across origins without the host's consent; where the browser also says where the request
	// comes from, it has to be this origin, whatever CORS allows.
	private static bool IsFromThisSite(HttpRequest request)
		=> string.Equals(request.Headers[UiHostEndpoints.ANTI_FORGERY_HEADER_NAME].ToString(), UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE, StringComparison.Ordinal)
			&& request.Headers["Sec-Fetch-Site"].ToString() is "" or "same-origin" or "none";

	private static Guid IdOf(HttpContext context) => Guid.Parse((string)context.Request.RouteValues["id"]!, CultureInfo.InvariantCulture);

	// Null for a body that is too large or not what is expected.
	private static async Task<T?> ReadAsync<T>(HttpContext context, Func<string, T?> read)
		where T : class
	{
		using MemoryStream body = new();
		byte[] buffer = new byte[16 * 1024];
		int count;

		while ((count = await context.Request.Body.ReadAsync(buffer, context.RequestAborted).ConfigureAwait(false)) > 0)
		{
			if (body.Length + count > MAXIMUM_BODY)
			{
				return null;
			}

			await body.WriteAsync(buffer.AsMemory(0, count), context.RequestAborted).ConfigureAwait(false);
		}

		try
		{
			return read(Encoding.UTF8.GetString(body.GetBuffer(), 0, (int)body.Length));
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static IResult Answer<T>(DashboardResult<T> result, JsonTypeInfo<T> type)
		where T : class
		=> result.Value is { } value ? Results.Json(value, type) : Refused(result.Status, result.Errors);

	private static IResult Answer(DashboardResult result)
		=> result.Status == DashboardStatus.Ok ? Results.StatusCode(StatusCodes.Status204NoContent) : Refused(result.Status, result.Errors);

	private static IResult Unreadable() => Refused(DashboardStatus.Invalid, ["The request is not readable or too large."]);

	private static IResult Refused(DashboardStatus status, IReadOnlyList<string> errors) => status switch
	{
		DashboardStatus.Invalid => Results.Json(new DashboardProblem(errors), DashboardHttpJsonContext.Default.DashboardProblem, statusCode: StatusCodes.Status400BadRequest),
		DashboardStatus.NotFound => Results.StatusCode(StatusCodes.Status404NotFound),
		DashboardStatus.Conflict => Results.StatusCode(StatusCodes.Status409Conflict),
		DashboardStatus.SignInRequired => Results.StatusCode(StatusCodes.Status401Unauthorized),
		_ => Results.StatusCode(StatusCodes.Status500InternalServerError),
	};
}
