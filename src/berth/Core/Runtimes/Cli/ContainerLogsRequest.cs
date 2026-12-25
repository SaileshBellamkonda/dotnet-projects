#nullable enable

using System;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Describes which part of the logs of a container to read.
/// </summary>
internal sealed record ContainerLogsRequest
{
	/// <summary>
	/// Gets the time from which on lines are read.
	/// </summary>
	/// <value>The time, or <see langword="null" /> for the beginning.</value>
	public DateTimeOffset? Since { get; init; }

	/// <summary>
	/// Gets the time up to which lines are read.
	/// </summary>
	/// <value>The time, or <see langword="null" /> for no limit.</value>
	public DateTimeOffset? Until { get; init; }

	/// <summary>
	/// Gets a value indicating whether each line starts with its time.
	/// </summary>
	/// <value>The default is <see langword="false" />.</value>
	public bool Timestamps { get; init; }

	/// <summary>
	/// Gets a value indicating whether new lines are read until the container stops.
	/// </summary>
	/// <value>The default is <see langword="false" />.</value>
	public bool Follow { get; init; }

	/// <summary>
	/// Gets the number of earlier lines to copy.
	/// </summary>
	/// <value>The number, or <see langword="null"/> for all of them.</value>
	public int? Tail { get; init; }
}
