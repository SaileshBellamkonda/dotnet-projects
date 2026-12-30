// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>A message the broker delivered, copied out of the buffers of the client.</summary>
/// <remarks>Not a record: the text of a record would hold the headers.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal sealed class RabbitMqDelivery
{
	private const string REASON_HEADER = "goldbull-dead-letter-reason";

	// The broker routes a publish to these as well
	private static readonly string[] _routingHeaders = ["CC", "BCC"];

	/// <summary>Gets the tag that settles the delivery.</summary>
	public required ulong Tag { get; init; }

	/// <summary>Gets what the trigger processor is given.</summary>
	public required WorkflowTriggerMessage Message { get; init; }

	/// <summary>Gets the properties the message came with, which a dead letter keeps.</summary>
	public required IReadOnlyBasicProperties Properties { get; init; }

	/// <summary>Copies a delivery.</summary>
	/// <param name="tag">The delivery tag.</param>
	/// <param name="routingKey">The routing key, which becomes the subject.</param>
	/// <param name="properties">The properties of the message.</param>
	/// <param name="body">The body, in a buffer the client reuses.</param>
	/// <returns>The delivery, with its headers decoded as UTF-8 text.</returns>
	public static RabbitMqDelivery From(ulong tag, string routingKey, IReadOnlyBasicProperties properties, ReadOnlyMemory<byte> body)
		=> new()
		{
			Tag = tag,
			Properties = new BasicProperties(properties),
			Message = new WorkflowTriggerMessage(
				properties.MessageId,
				routingKey.Length == 0 ? null : routingKey,
				properties.ContentType,
				body.ToArray(),
				Text(properties.Headers),
				properties.IsTimestampPresent() ? Time(properties.Timestamp.UnixTime) : null),
		};

	/// <summary>Gets the properties of the dead letter of this delivery.</summary>
	/// <param name="reason">The reason code.</param>
	/// <returns>A copy of <see cref="Properties"/> with the reason, without what would route, expire or refuse the copy.</returns>
	public BasicProperties DeadLetterProperties(string reason)
	{
		BasicProperties copy = new(Properties) { Persistent = true };
		copy.ClearUserId();
		copy.ClearExpiration();

		Dictionary<string, object?> headers = copy.Headers is { } present ? new(present, StringComparer.Ordinal) : new(StringComparer.Ordinal);
		foreach (string routing in _routingHeaders)
		{
			_ = headers.Remove(routing);
		}

		headers[REASON_HEADER] = reason;
		copy.Headers = headers;
		return copy;
	}

	private static DateTimeOffset? Time(long unixSeconds)
		=> unixSeconds >= DateTimeOffset.MinValue.ToUnixTimeSeconds() && unixSeconds <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
			? DateTimeOffset.FromUnixTimeSeconds(unixSeconds)
			: null;

	// A string of an AMQP header arrives as bytes; tables and lists have no text form
	private static Dictionary<string, string> Text(IDictionary<string, object?>? headers)
	{
		Dictionary<string, string> text = new(StringComparer.Ordinal);
		foreach ((string key, object? value) in headers ?? new Dictionary<string, object?>())
		{
			string? read = value switch
			{
				byte[] bytes => Encoding.UTF8.GetString(bytes),
				string already => already,
				bool or IFormattable => Convert.ToString(value, CultureInfo.InvariantCulture),
				_ => null,
			};
			if (read is not null)
			{
				text[key] = read;
			}
		}

		return text;
	}
}
