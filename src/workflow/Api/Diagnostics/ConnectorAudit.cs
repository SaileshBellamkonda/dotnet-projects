// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Security.Claims;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Diagnostics;

/// <summary>Marks a route whose every outcome is logged.</summary>
/// <param name="Action">What the route does, as the log names it.</param>
internal sealed record ConnectorAuditMetadata(string Action);

/// <summary>What one request to change or test a connector is about. A handler fills in what it learns.</summary>
internal sealed class ConnectorAuditEntry
{
	public required string Action { get; init; }

	public required string TaskHub { get; init; }

	public required string Connector { get; init; }

	public string? Version { get; set; }

	public string? Sha256 { get; set; }

	/// <summary>Gets or sets why the request was refused. A fixed text, never anything of the request.</summary>
	public string? Reason { get; set; }
}

/// <summary>
/// Logs who published, retired, blocked or tested which connector version, and every refusal of it.
/// </summary>
/// <remarks>
/// The log is written from around the whole pipeline, so that a refusal made before a handler runs, such as a missing
/// permission or a rejected credential, is logged as well. No document, argument, connection name or credential is logged.
/// </remarks>
internal static partial class ConnectorAudit
{
	public const string CATEGORY = "GoldBull.Workflow.Api.Connectors";

	private const string INVALID = "(invalid)";

	private const string ITEM = "GoldBull.Workflow.Api.ConnectorAudit";

	/// <summary>Gets the entry of the request, made from its route on first use.</summary>
	/// <param name="context">A request to a route that carries <see cref="ConnectorAuditMetadata"/>.</param>
	/// <returns>The entry.</returns>
	public static ConnectorAuditEntry Of(HttpContext context)
		// Only routes that carry the metadata ask for an entry, so neither it nor the endpoint is null.
		=> context.Items.TryGetValue(ITEM, out object? known) && known is ConnectorAuditEntry entry
			? entry
			: Create(context, context.GetEndpoint()!.Metadata.GetMetadata<ConnectorAuditMetadata>()!.Action);

	/// <summary>Logs every outcome of the routes that add it, including a failure.</summary>
	public static TBuilder WithConnectorAudit<TBuilder>(this TBuilder builder, string action)
		where TBuilder : IEndpointConventionBuilder
	{
		builder.WithMetadata(new ConnectorAuditMetadata(action));
		builder.AddEndpointFilter(static (context, next) =>
		{
			// Made before the handler runs: the exception handler forgets the endpoint of a request that fails.
			_ = Of(context.HttpContext);
			return next(context);
		});
		return builder;
	}

	/// <summary>Who the caller is, as the log and the store name them. Never a key or a token.</summary>
	public static string Actor(HttpContext context)
	{
		ClaimsPrincipal caller = context.User;
		if (caller.Identity?.IsAuthenticated != true)
		{
			return "anonymous";
		}

		if (WorkflowApiKeyClaims.TryRead(caller, out _))
		{
			return $"api-key:{caller.FindFirst(WorkflowApiKeyClaims.ID_CLAIM_TYPE)?.Value}";
		}

		if (context.RequestServices.GetService<IWorkflowApprovalUserResolver>()?.GetUserId(caller) is { } user)
		{
			return user;
		}

		string? client = caller.FindFirst("azp")?.Value ?? caller.FindFirst("appid")?.Value ?? caller.FindFirst("client_id")?.Value;
		return client is null ? caller.FindFirst("sub")?.Value ?? "unknown" : $"client:{client}";
	}

	/// <summary>Writes the log entry of a finished request, when its route is one that is logged.</summary>
	public static void Write(HttpContext context, bool failed)
	{
		ConnectorAuditEntry? entry = context.Items.TryGetValue(ITEM, out object? known) ? known as ConnectorAuditEntry : null;
		if (entry is null)
		{
			if (context.GetEndpoint()?.Metadata.GetMetadata<ConnectorAuditMetadata>() is not { } marked)
			{
				return;
			}

			entry = Create(context, marked.Action);
		}

		ILogger logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(CATEGORY);
		int status = failed ? StatusCodes.Status500InternalServerError : context.Response.StatusCode;
		string actor = Printable(Actor(context));
		if (status < StatusCodes.Status400BadRequest)
		{
			Succeeded(logger, entry.Action, entry.Connector, entry.Version, entry.Sha256, actor, entry.TaskHub, status);
		}
		else
		{
			string reason = entry.Reason ?? status switch
			{
				StatusCodes.Status401Unauthorized => "The caller is not authenticated.",
				StatusCodes.Status403Forbidden => "The caller lacks a permission of the route.",
				>= StatusCodes.Status500InternalServerError => "The request failed.",
				_ => "The request was not accepted.",
			};
			Refused(logger, entry.Action, status, reason, entry.Connector, entry.Version, entry.Sha256, actor, entry.TaskHub);
		}
	}

	// The route values are the caller's text, so only one that can be what it claims to be is logged.
	private static ConnectorAuditEntry Create(HttpContext context, string action)
	{
		RouteValueDictionary route = context.Request.RouteValues;
		string? name = route["name"] as string;
		ConnectorAuditEntry entry = new()
		{
			Action = action,
			TaskHub = Printable(route["taskHub"] as string ?? string.Empty),
			Connector = WorkflowConnectorLimits.IsValidName(name) ? name : INVALID,
			Version = int.TryParse(route["version"] as string, NumberStyles.None, CultureInfo.InvariantCulture, out int version)
				? version.ToString(CultureInfo.InvariantCulture)
				: null,
		};
		context.Items[ITEM] = entry;
		return entry;
	}

	private static string Printable(string value) => value.Length > 255 || value.Any(char.IsControl) ? INVALID : value;

	[LoggerMessage(EventId = 10, Level = LogLevel.Information, Message = "Connector {Action} done: connector '{Connector}', version {Version}, sha256 {Sha256}, actor '{Actor}', task hub '{TaskHub}', status {Status}.")]
	private static partial void Succeeded(ILogger logger, string action, string connector, string? version, string? sha256, string actor, string taskHub, int status);

	[LoggerMessage(EventId = 11, Level = LogLevel.Warning, Message = "Connector {Action} refused with status {Status}: {Reason} Connector '{Connector}', version {Version}, sha256 {Sha256}, actor '{Actor}', task hub '{TaskHub}'.")]
	private static partial void Refused(ILogger logger, string action, int status, string reason, string connector, string? version, string? sha256, string actor, string taskHub);
}

/// <summary>Puts <see cref="ConnectorAudit"/> around the pipeline of the host.</summary>
internal sealed class ConnectorAuditStartupFilter : IStartupFilter
{
	public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
		=> app =>
		{
			app.Use(static async (context, proceed) =>
			{
				bool failed = true;
				try
				{
					await proceed(context).ConfigureAwait(false);
					failed = false;
				}
				finally
				{
					ConnectorAudit.Write(context, failed);
				}
			});
			next(app);
		};
}
