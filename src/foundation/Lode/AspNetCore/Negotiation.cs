// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace GoldBull.Lode.AspNetCore;

/// <summary>
/// The media type of Lode, and what a request says about it.
/// </summary>
internal static class Negotiation
{
	/// <summary>The media type of a Lode document.</summary>
	public const string MEDIA_TYPE = "application/vnd.goldbull.lode";

	/// <summary>Tells whether an endpoint reads a body of a content type.</summary>
	/// <param name="contentType">The <c>Content-Type</c> of the request, if it has one.</param>
	/// <param name="profile">The profile of the endpoint.</param>
	/// <returns><see langword="false"/> for a missing or other type, or a parameter the endpoint refuses.</returns>
	public static bool Accepts(string? contentType, LodeProfile profile)
	{
		if (!MediaTypeHeaderValue.TryParse(contentType, out MediaTypeHeaderValue? type) || !IsLode(type))
		{
			return false;
		}

		foreach (NameValueHeaderValue parameter in type.Parameters)
		{
			StringSegment value = HeaderUtilities.RemoveQuotes(parameter.Value);
			if (parameter.Name.Equals("charset", StringComparison.OrdinalIgnoreCase) && !value.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
			{
				return false;
			}

			if (parameter.Name.Equals("profile", StringComparison.OrdinalIgnoreCase)
				&& !value.Equals("data", StringComparison.Ordinal)
				&& !(profile == LodeProfile.Full && value.Equals("full", StringComparison.Ordinal)))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>Tells whether a request takes a Lode response.</summary>
	/// <param name="accept">The <c>Accept</c> header.</param>
	/// <param name="declared">The <c>+lode</c> types of the endpoint.</param>
	/// <returns><see langword="true"/> without a header, or when one of its entries allows the response.</returns>
	public static bool Allows(StringValues accept, IList<string> declared)
	{
		if (StringValues.IsNullOrEmpty(accept))
		{
			return true;
		}

		if (!MediaTypeHeaderValue.TryParseList(accept, out IList<MediaTypeHeaderValue>? entries))
		{
			return false;
		}

		if (entries.Any(e => (Is(e, MEDIA_TYPE) || declared.Any(d => Is(e, d))) && e.Quality is not 0))
		{
			return true;
		}

		// The most specific entry that covers the response decides.
		MediaTypeHeaderValue? covering = entries.FirstOrDefault(e => Is(e, MEDIA_TYPE))
			?? entries.FirstOrDefault(e => Is(e, "application/*"))
			?? entries.FirstOrDefault(e => Is(e, "*/*"));
		return covering is not null && covering.Quality is not 0;
	}

	private static bool Is(MediaTypeHeaderValue entry, string type)
		=> entry.MediaType.Equals(type, StringComparison.OrdinalIgnoreCase);

	private static bool IsLode(MediaTypeHeaderValue type)
		=> Is(type, MEDIA_TYPE)
			|| (type.Type.Equals("application", StringComparison.OrdinalIgnoreCase)
				&& type.SubType.EndsWith("+lode", StringComparison.OrdinalIgnoreCase)
				&& type.SubType.IndexOf('*') < 0);
}
