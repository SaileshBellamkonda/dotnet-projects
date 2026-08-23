// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Http;

/// <summary>
/// Specifies the expected format for HTTP response content.
/// </summary>
/// <remarks>
/// Determines how HTTP response bodies are parsed and validated in orchestrations and activities.
/// </remarks>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/api/system.net.http.httpresponsemessage">System.Net.Http.HttpResponseMessage</seealso>
public enum HttpResultType
{
	/// <summary>Raw response content without parsing.</summary>
	Raw = 0,

	/// <summary>JSON response content to be parsed into structured data.</summary>
	Json = 1,

	/// <summary>XML response content to be parsed into structured data.</summary>
	Xml = 2,

	/// <summary>No response content expected; ignore response body.</summary>
	None = 99
}
