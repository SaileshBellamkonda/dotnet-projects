// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>Reads the body of an answer of the Slack Web API.</summary>
internal static class SlackAnswer
{
	/// <summary>Reads a body as an answer.</summary>
	/// <typeparam name="TReply">The shape of the answer.</typeparam>
	/// <param name="body">The bytes of the body.</param>
	/// <param name="type">How the shape is read.</param>
	/// <returns>The answer, or <see langword="null"/> when the body is not of that shape.</returns>
	public static TReply? Read<TReply>(byte[] body, JsonTypeInfo<TReply> type)
		where TReply : SlackReply
	{
		try
		{
			return JsonSerializer.Deserialize(body, type);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// Such as the page of a proxy. The message is not kept: it can quote the body.
			return null;
		}
	}
}
