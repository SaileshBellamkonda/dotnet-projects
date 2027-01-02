// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Text;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace GoldBull.OpsRotaPlus.Api.Endpoints;

// The anonymous acknowledge link. The token is a secret: it goes into no log, no tag and no answer, and only its hash
// goes to the store.
internal static partial class AcknowledgeEndpoints
{
	private const string ROUTE = "/ack/{token}";

	// 32 random bytes as base64url text.
	private const int TOKEN_LENGTH = 43;

	private const string LOG_CATEGORY = "GoldBull.OpsRotaPlus.Api.Acknowledge";

	private static readonly SearchValues<char> _tokenCharacters =
		SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_");

	// The tags under which request instrumentation keeps the path.
	private static readonly string[] _pathTags = ["url.path", "url.full", "http.target", "http.url"];

	public static void Map(RouteGroupBuilder api)
	{
		RouteGroupBuilder group = api.MapGroup(string.Empty)
			.AllowAnonymous()
			.ExcludeFromDescription()
			.AddEndpointFilter(ProtectAsync);
		group.MapGet(ROUTE, ShowAsync).WithName("ShowAcknowledgeLink");
		group.MapPost(ROUTE, AcknowledgeAsync).WithName("UseAcknowledgeLink");
	}

	// Runs around both routes: hides the path, sets the headers, limits the rate and keeps failures off the request log.
	private static async ValueTask<object?> ProtectAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
	{
		HttpContext http = context.HttpContext;
		HideToken(Activity.Current);

		IHeaderDictionary headers = http.Response.Headers;
		headers.CacheControl = "no-store";
		headers["Referrer-Policy"] = "no-referrer";
		headers.XContentTypeOptions = "nosniff";
		headers.ContentSecurityPolicy = "default-src 'none'; style-src 'unsafe-inline'; form-action 'self'; frame-ancestors 'none'; base-uri 'none'";

		using System.Threading.RateLimiting.RateLimitLease lease = http.RequestServices.GetRequiredKeyedService<AnonymousRateLimiter>(AnonymousRateLimiter.ACKNOWLEDGE).Acquire(http);

		if (!lease.IsAcquired)
		{
			if (lease.TryGetMetadata(System.Threading.RateLimiting.MetadataName.RetryAfter, out TimeSpan retryAfter))
			{
				headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
			}

			return AcknowledgePage.TooManyRequests();
		}

		try
		{
			return await next(context).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
		{
			// The caller went away. Nothing failed, and there is nobody to answer.
			return TypedResults.StatusCode(StatusCodes.Status499ClientClosedRequest);
		}
#pragma warning disable CA1031 // An unhandled exception would be logged by the server together with the path, which holds the token.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			LogFailed(Logger(http), failure.GetType().Name);
			return AcknowledgePage.Failed();
		}
	}

	private static async Task<ContentHttpResult> ShowAsync(
		string token,
		[FromServices] IOpsRotaPlusAcknowledgeTokenStore tokens,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (Hash(token) is not { } hash)
		{
			return AcknowledgePage.Gone();
		}

		AcknowledgeToken? found = await tokens.FindAsync(hash, cancellationToken).ConfigureAwait(false);

		if (found is null || await ActiveUserAsync(data, found.UserId, cancellationToken).ConfigureAwait(false) is null)
		{
			return AcknowledgePage.Gone();
		}

		return Answer(found) ?? AcknowledgePage.Confirm();
	}

	private static async Task<ContentHttpResult> AcknowledgeAsync(
		string token,
		HttpContext context,
		[FromServices] IOpsRotaPlusAcknowledgeTokenStore tokens,
		[FromServices] IOpsRotaPlusAlertService service,
		[FromServices] IOpsRotaPlusDataOperations data,
		CancellationToken cancellationToken)
	{
		if (Hash(token) is not { } hash)
		{
			return AcknowledgePage.Gone();
		}

		AcknowledgeToken? found = await tokens.FindAsync(hash, cancellationToken).ConfigureAwait(false);

		if (found is null || await ActiveUserAsync(data, found.UserId, cancellationToken).ConfigureAwait(false) is not { } user)
		{
			return AcknowledgePage.Gone();
		}

		if (Answer(found) is { } answer)
		{
			return answer;
		}

		AcknowledgeToken usable = found;
		string name = user.UserId;
		AlertStatus? before;

		// Acknowledging comes first and using the token second, so that a failed acknowledge leaves the link usable.
		// Acknowledging the same alert again does nothing. A caller who goes away must not stop this half way.
		using (OpsRotaPlusAuditActor.Begin(name))
		{
			before = await service
				.AcknowledgeAsync(usable.AlertId, new AlertActor { UserId = usable.UserId, Name = name }, CancellationToken.None)
				.ConfigureAwait(false);
		}

		if (before is null or AlertStatus.Resolved)
		{
			return AcknowledgePage.Gone();
		}

		if (before == AlertStatus.Acknowledged)
		{
			AcknowledgeToken? taken = await tokens.FindAsync(hash, cancellationToken).ConfigureAwait(false);
			return AcknowledgePage.Taken(taken?.AlertAcknowledgedAt);
		}

		try
		{
			await tokens.ConsumeAsync(hash, CancellationToken.None).ConfigureAwait(false);
		}
#pragma warning disable CA1031 // The alert is acknowledged, which the caller has to learn whatever happens to the token.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			LogNotUsed(Logger(context), usable.AlertId, failure.GetType().Name);
		}

		return AcknowledgePage.Acknowledged();
	}

	// Somebody who was removed or switched off gets the answer of a link that never existed.
	private static async Task<User?> ActiveUserAsync(IOpsRotaPlusDataOperations data, Guid userId, CancellationToken cancellationToken)
		=> await data.GetUserByIdAsync(userId, cancellationToken).ConfigureAwait(false) is { IsActive: true } user ? user : null;

	// The page of a link that cannot acknowledge anything, or null for one that can.
	private static ContentHttpResult? Answer(AcknowledgeToken token)
		=> token switch
		{
			{ State: AcknowledgeTokenState.Expired } or { AlertStatus: AlertStatus.Resolved } => AcknowledgePage.Gone(),
			{ AlertStatus: AlertStatus.Acknowledged } => AcknowledgePage.Taken(token.AlertAcknowledgedAt),
			{ State: AcknowledgeTokenState.Unused } => null,
			_ => AcknowledgePage.Gone()
		};

	// The store keeps the SHA-256 of the text of the token. Text that cannot be a token is not looked up.
	private static byte[]? Hash(string token)
		=> token.Length == TOKEN_LENGTH && !token.AsSpan().ContainsAnyExcept(_tokenCharacters) && Base64Url.IsValid(token)
			? SHA256.HashData(Encoding.UTF8.GetBytes(token))
			: null;

	private static void HideToken(Activity? activity)
	{
		if (activity is null)
		{
			return;
		}

		foreach (string tag in _pathTags)
		{
			if (activity.GetTagItem(tag) is not null)
			{
				activity.SetTag(tag, OpsRotaPlusApiEndpointRouteBuilderExtensions.BASE_PATH + ROUTE);
			}
		}
	}

	private static ILogger Logger(HttpContext context)
		=> context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(LOG_CATEGORY);

	[LoggerMessage(Level = LogLevel.Error, Message = "A request of an acknowledge link failed with {Failure}; the link stays usable.")]
	private static partial void LogFailed(ILogger logger, string failure);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Alert {AlertId} is acknowledged through a link that could not be marked as used: {Failure}.")]
	private static partial void LogNotUsed(ILogger logger, Guid alertId, string failure);
}
