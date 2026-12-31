// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.OpsRotaPlus.Api;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Apps.OpsRotaPlus.Server.Internal;

/// <summary>Keeps the secrets that are part of a path, of an acknowledge link and of a calendar feed, out of logs and traces.</summary>
internal static class TokenPathProtection
{
	// The paths a secret follows, each with what a trace names in its place.
	private static readonly (string Path, string Template)[] s_secretPaths =
	[
		("/opsrotaplus/v1/ack", "/opsrotaplus/v1/ack/{token}"),
		("/opsrotaplus/v1/calendar", "/opsrotaplus/v1/calendar/{token}.ics"),
	];

	// The request log of the hosting layer, with the path scope that every log line of a request would carry.
	private const string HOSTING_CATEGORY = "Microsoft.AspNetCore.Hosting.Diagnostics";

	// Below a warning, routing and the redirect to https write the path.
	private const string FRAMEWORK_CATEGORY = "Microsoft.AspNetCore";

	private static readonly string[] s_pathTags = ["url.path", "url.full", "url.original", "http.target", "http.url"];

	/// <summary>Holds the log levels of the framework where no path is written, whatever the settings ask for.</summary>
	public static IServiceCollection AddTokenSafeLogging(this IServiceCollection services) =>
		services.PostConfigure<LoggerFilterOptions>(static options =>
		{
			// A rule of one provider beats a general one, so each provider that has rules gets the floor too.
			string?[] providers = [null, .. options.Rules.Select(static rule => rule.ProviderName).Where(static name => name is not null).Distinct()];

			for (int index = options.Rules.Count - 1; index >= 0; index--)
			{
				// Rules for a category below the framework would beat the floor by being longer.
				if (options.Rules[index].CategoryName?.StartsWith(FRAMEWORK_CATEGORY, StringComparison.OrdinalIgnoreCase) == true)
				{
					options.Rules.RemoveAt(index);
				}
			}

			foreach (string? provider in providers)
			{
				options.Rules.Add(new LoggerFilterRule(provider, FRAMEWORK_CATEGORY, LogLevel.Warning, filter: null));
				options.Rules.Add(new LoggerFilterRule(provider, HOSTING_CATEGORY, LogLevel.None, filter: null));
			}
		});

	/// <summary>Replaces the path tags of the trace of a request to a path that holds a secret with the route template.</summary>
	/// <remarks>The API does this for a request it matches; a mistyped link matches no route and still holds a token.</remarks>
	public static IApplicationBuilder UseTokenSafeTraces(this IApplicationBuilder app) =>
		app.Use(static (context, next) =>
		{
			foreach ((string path, string template) in s_secretPaths)
			{
				if (context.Request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase) && Activity.Current is { } activity)
				{
					foreach (string tag in s_pathTags.Where(tag => activity.GetTagItem(tag) is not null || tag == "url.path"))
					{
						activity.SetTag(tag, template);
					}
				}
			}

			return next(context);
		});
}
