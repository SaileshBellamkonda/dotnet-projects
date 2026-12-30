// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>What the name and the address of a queue may look like, so that a request reaches the queue that was allowed and no other.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SqsQueueNames
{
	/// <summary>The end of the name of a FIFO queue.</summary>
	public const string FIFO_SUFFIX = ".fifo";

	private const int MAX_LENGTH = 80;

	private static readonly SearchValues<char> _characters = SearchValues.Create("-0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ_abcdefghijklmnopqrstuvwxyz");

	/// <summary>Says whether a text can be the name of a queue, as the service defines it.</summary>
	/// <param name="queue">The text.</param>
	/// <returns><see langword="true"/> for up to 80 letters, digits, hyphens and underscores, with or without <c>.fifo</c> at the end.</returns>
	public static bool IsName(string queue)
	{
		ReadOnlySpan<char> name = queue.EndsWith(FIFO_SUFFIX, StringComparison.Ordinal) ? queue.AsSpan(..^FIFO_SUFFIX.Length) : queue;
		return queue.Length <= MAX_LENGTH && !name.IsEmpty && !name.ContainsAnyExcept(_characters);
	}

	/// <summary>Makes the address of a queue from the one the service gave, at the address of the connection.</summary>
	/// <param name="endpoint">The address of the service of the connection.</param>
	/// <param name="queueUrl">The address the service gave for the queue.</param>
	/// <param name="queue">The name that was asked for and allowed.</param>
	/// <returns>The path of <paramref name="queueUrl"/> at <paramref name="endpoint"/>, so that no other host is named.</returns>
	/// <exception cref="InvalidOperationException">The service gave no address of a queue of that name.</exception>
	public static string QueueUrl(Uri endpoint, string? queueUrl, string queue)
		=> Uri.TryCreate(queueUrl, UriKind.Absolute, out Uri? address)
			&& address.AbsolutePath.EndsWith($"/{queue}", StringComparison.Ordinal)
			? endpoint.GetLeftPart(UriPartial.Authority) + address.AbsolutePath
			: throw new InvalidOperationException($"The service gave an address for the queue '{queue}' that names another queue.");
}
