// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// Shared handling of the responses that the shell's own endpoints write.
/// </summary>
internal static class UiHttpResponses
{
	/// <summary>
	/// Keeps a response as the endpoint writes it: a status code is not replaced by the not-found page, and nothing about
	/// the user is cached.
	/// </summary>
	/// <param name="context">The request.</param>
	public static void PrepareForOwnResponse(HttpContext context)
	{
		DisableStatusCodePages(context);
		context.Response.Headers.CacheControl = "no-store";
	}

	/// <summary>Keeps the not-found page from replacing the body of an error status.</summary>
	/// <param name="context">The request.</param>
	public static void DisableStatusCodePages(HttpContext context)
	{
		if (context.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
		{
			statusCodePages.Enabled = false;
		}
	}
}
