// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json;

using Refit;

namespace GoldBull.OpsRotaPlus.Ui.Services;

/// <summary>Reads why the API refused a request.</summary>
internal static class ApiProblem
{
	/// <summary>
	/// Gets the reason of a refusal: the messages of its errors, else its title. Only the problem body of a refused request,
	/// or of one the host cannot serve, is read, so another failure says nothing about its inside.
	/// </summary>
	/// <returns>The reason, or <see langword="null"/> when the API gave none.</returns>
	public static string? Reason(IApiResponse? response)
	{
		if (response is not { StatusCode: { } status, Error: ApiException { Content: { Length: > 0 } content } } || ((int)status is < 400 or >= 500 && status != HttpStatusCode.ServiceUnavailable))
		{
			return null;
		}

		try
		{
			using JsonDocument problem = JsonDocument.Parse(content);

			if (problem.RootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}

			if (problem.RootElement.TryGetProperty("errors", out JsonElement errors) && errors.ValueKind == JsonValueKind.Object)
			{
				string messages = string.Join(' ', errors.EnumerateObject()
					.Where(static member => member.Value.ValueKind == JsonValueKind.Array)
					.SelectMany(static member => member.Value.EnumerateArray())
					.Where(static message => message.ValueKind == JsonValueKind.String)
					.Select(static message => message.GetString()));

				if (messages.Length > 0)
				{
					return messages;
				}
			}

			return problem.RootElement.TryGetProperty("title", out JsonElement title) && title.ValueKind == JsonValueKind.String
				? title.GetString()
				: null;
		}
		catch (JsonException)
		{
			return null;
		}
	}
}
