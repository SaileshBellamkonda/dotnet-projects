// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http.HttpResults;

namespace GoldBull.OpsRotaPlus.Api.Internal;

// The pages of the acknowledge link: plain, self contained and without anything a caller or an alert source wrote.
internal static class AcknowledgePage
{
	private const string CONTENT_TYPE = "text/html; charset=utf-8";

	// The form names no address, so it posts to the address of the page and the token is nowhere in it.
	public static ContentHttpResult Confirm()
		=> Page(
			StatusCodes.Status200OK,
			"Acknowledge the alert",
			"<p>Opening this page changed nothing. Confirm to take the alert.</p><form method=\"post\"><button type=\"submit\">Acknowledge</button></form>");

	public static ContentHttpResult Acknowledged()
		=> Page(StatusCodes.Status200OK, "Alert acknowledged", "<p>You have acknowledged the alert.</p>");

	public static ContentHttpResult Taken(DateTime? at)
		=> Page(
			StatusCodes.Status200OK,
			"Alert already acknowledged",
			at is { } time
				? $"<p>This alert is already acknowledged, since {time.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC.</p>"
				: "<p>This alert is already acknowledged.</p>");

	// One answer for every link that does nothing, so that it tells nobody which of them it is.
	public static ContentHttpResult Gone()
		=> Page(
			StatusCodes.Status404NotFound,
			"This link does not work",
			"<p>If you were paged and the alert is still waiting, acknowledge the alert another way.</p>");

	public static ContentHttpResult TooManyRequests()
		=> Page(
			StatusCodes.Status429TooManyRequests,
			"Too many requests",
			"<p>Try again in a minute, or acknowledge the alert another way.</p>");

	public static ContentHttpResult Failed()
		=> Page(
			StatusCodes.Status503ServiceUnavailable,
			"Not confirmed",
			"<p>It could not be confirmed that the alert is acknowledged. Try again, or acknowledge the alert another way.</p>");

	private static ContentHttpResult Page(int status, string title, string body)
		=> TypedResults.Content(
			$$"""
			<!DOCTYPE html>
			<html lang="en">
			<head>
			<meta charset="utf-8">
			<meta name="viewport" content="width=device-width, initial-scale=1">
			<meta name="robots" content="noindex">
			<title>{{title}}</title>
			<style>body{font-family:system-ui,sans-serif;max-width:30rem;margin:3rem auto;padding:0 1rem}button{font-size:1.1rem;padding:.6rem 1.4rem}</style>
			</head>
			<body>
			<h1>{{title}}</h1>
			{{body}}
			</body>
			</html>
			""",
			CONTENT_TYPE,
			contentEncoding: null,
			status);
}
