// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Specialized;
using System.Web;

namespace GoldBull.ServiceNow.Testing;

/// <summary>
/// An HTTP request that <see cref="StubServiceNowHandler"/> received.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The request URI.</param>
/// <param name="Body">The request body, or <see langword="null"/> when there was none.</param>
public sealed record RecordedRequest(HttpMethod Method, Uri Uri, string? Body)
{
	/// <summary>
	/// Gets the decoded query string.
	/// </summary>
	/// <value>The query parameters of the request.</value>
	public NameValueCollection Query => HttpUtility.ParseQueryString(Uri.Query);

	/// <summary>
	/// Gets the value of one query parameter.
	/// </summary>
	/// <param name="name">The parameter name.</param>
	/// <returns>The decoded value, or <see langword="null"/> when the request had no such parameter.</returns>
	public string? Parameter(string name) => Query[name];
}
