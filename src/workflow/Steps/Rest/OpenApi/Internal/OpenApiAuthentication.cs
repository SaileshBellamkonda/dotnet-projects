// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.OpenApi;

namespace GoldBull.Workflow.Steps.Rest.OpenApi.Internal;

/// <summary>Turns the security schemes of a document into hints for the settings of a connection, without any value.</summary>
internal static class OpenApiAuthentication
{
	/// <summary>Adds the hints.</summary>
	/// <returns>The headers and query parameters that carry an API key.</returns>
	public static (HashSet<string> Headers, HashSet<string> Parameters) Describe(OpenApiDocument source, OpenApiReport report)
	{
		HashSet<string> headers = new(StringComparer.OrdinalIgnoreCase);
		HashSet<string> parameters = new(StringComparer.OrdinalIgnoreCase);
		foreach ((string name, IOpenApiSecurityScheme scheme) in (source.Components?.SecuritySchemes ?? new Dictionary<string, IOpenApiSecurityScheme>()).Take(20))
		{
			string setting = scheme.Type switch
			{
				SecuritySchemeType.ApiKey when scheme.In == ParameterLocation.Header && scheme.Name is { } header
					=> Key(headers, header, "Auth:Header", report),
				SecuritySchemeType.ApiKey when scheme.In == ParameterLocation.Query && scheme.Name is { } parameter
					=> Key(parameters, parameter, "Auth:QueryParameter", report),
				SecuritySchemeType.Http when "bearer".Equals(scheme.Scheme, StringComparison.OrdinalIgnoreCase)
					=> "set Auth:Kind=Bearer and Auth:Token.",
				SecuritySchemeType.Http when "basic".Equals(scheme.Scheme, StringComparison.OrdinalIgnoreCase)
					=> "set Auth:Kind=Basic, Auth:UserName and Auth:Password.",
				SecuritySchemeType.OAuth2 or SecuritySchemeType.OpenIdConnect
					=> "set Auth:Kind=OAuth2, Auth:TokenUrl, Auth:ClientId and Auth:ClientSecret.",
				_ => "no connection setting does this, such as a key in a cookie.",
			};
			report.Hints.Add($"Security scheme '{report.Name(name)}': {setting}");
		}

		return (headers, parameters);
	}

	private static string Key(HashSet<string> names, string name, string setting, OpenApiReport report)
	{
		_ = names.Add(name);
		return $"set Auth:Kind=ApiKey, {setting}={report.Name(name)} and Auth:Key.";
	}
}
