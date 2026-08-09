// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell.Server.SignIn;

/// <summary>
/// The few pages the server half writes itself. They have no script and no style, so that they work under any content
/// security policy and look the same in every shell. They link the icon of the application, so that the browser does not
/// ask the server for <c>/favicon.ico</c>.
/// </summary>
internal static class UiSignInPages
{
	private const string EMPTY_ICON = "data:,";

	/// <summary>Asks the user to confirm signing out; confirming posts the anti-forgery token back.</summary>
	/// <param name="context">The request.</param>
	/// <param name="tokens">The anti-forgery tokens of the request.</param>
	/// <returns>A task that completes once the page is written.</returns>
	public static Task WriteSignOutConfirmationAsync(HttpContext context, AntiforgeryTokenSet tokens)
	{
		string home = Encode($"{context.Request.PathBase}/");
		string action = Encode($"{context.Request.PathBase}/{UiHostEndpoints.SIGN_OUT_PATH}");

		return WriteAsync(
			context,
			StatusCodes.Status200OK,
			"Sign out",
			$"""
			<p>Do you want to sign out?</p>
			<form method="post" action="{action}">
			<input type="hidden" name="{Encode(tokens.FormFieldName)}" value="{Encode(tokens.RequestToken ?? string.Empty)}" />
			<button type="submit">Sign out</button>
			</form>
			<p><a href="{home}">Cancel</a></p>
			""");
	}

	/// <summary>
	/// Tells a signed-in user that a page is not for them, who they are signed in as, and offers the start page and the page
	/// that signs out, after which another account can sign in.
	/// </summary>
	/// <param name="context">The request.</param>
	/// <returns>A task that completes once the page is written.</returns>
	public static Task WriteAccessDeniedAsync(HttpContext context)
	{
		string? name = context.User.Identity?.Name ?? context.User.FindFirst("name")?.Value;
		string who = string.IsNullOrEmpty(name) ? string.Empty : $"<p>You are signed in as {Encode(name)}.</p>\n";

		return WriteAsync(
			context,
			StatusCodes.Status403Forbidden,
			"Access denied",
			$"""
			<p>You do not have permission to open this page.</p>
			{who}<p>Ask an administrator for access.</p>
			<p><a href="{Encode($"{context.Request.PathBase}/")}">Go to the start page</a></p>
			<p><a href="{Encode($"{context.Request.PathBase}/{UiHostEndpoints.SIGN_OUT_PATH}")}">Sign in with another account</a></p>
			""");
	}

	private static string Encode(string value) => HtmlEncoder.Default.Encode(value);

	// What the document of a shell links, named by the shell; an empty icon when no shell does. The page has the base of
	// the application as its <base>, so that an address relative to the application base means what it means in the
	// document.
	private static string IconLinks(HttpContext context)
	{
		IUiDocumentIcon? icon = context.RequestServices.GetService<IUiDocumentIcon>();
		string type = icon?.MediaType is { Length: > 0 } mediaType ? $" type=\"{Encode(mediaType)}\"" : string.Empty;

		return $"<base href=\"{Encode($"{context.Request.PathBase}/")}\" /><link rel=\"icon\"{type} href=\"{Encode(icon?.Href ?? EMPTY_ICON)}\" />";
	}

	private static Task WriteAsync(HttpContext context, int statusCode, string title, string body)
	{
		UiHttpResponses.PrepareForOwnResponse(context);
		context.Response.StatusCode = statusCode;
		context.Response.ContentType = "text/html; charset=utf-8";

		return context.Response.WriteAsync(
			$"""
			<!DOCTYPE html>
			<html lang="en">
			<head><meta charset="utf-8" /><meta name="viewport" content="width=device-width, initial-scale=1.0" />{IconLinks(context)}<title>{title}</title></head>
			<body>
			<main>
			<h1>{title}</h1>
			{body}
			</main>
			</body>
			</html>
			""",
			context.RequestAborted);
	}
}
