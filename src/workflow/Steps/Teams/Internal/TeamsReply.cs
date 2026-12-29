// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>An answer: the id of the message that was posted or changed, or why the request was refused.</summary>
/// <param name="Id">The id of the message.</param>
/// <param name="Error">Why the request was refused.</param>
internal sealed record TeamsReply(string? Id, TeamsError? Error)
{
	/// <summary>Reads a body as an answer.</summary>
	/// <param name="body">The bytes of the body.</param>
	/// <returns>The answer, or <see langword="null"/> when the body is not of that shape.</returns>
	public static TeamsReply? Read(byte[] body)
	{
		try
		{
			return JsonSerializer.Deserialize(body, TeamsJsonContext.Default.TeamsReply);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Such as the page of a proxy. The message is not kept: it can quote the body.
			return null;
		}
	}
}
