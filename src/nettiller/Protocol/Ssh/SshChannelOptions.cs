// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The bounds a consumer puts on one channel it opens through <see cref="ISshChannelProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every channel is bounded in time and in memory. SSH libraries differ in what they offer, and some deliver received data with no back pressure at all: a device that keeps sending would fill
/// the memory of the process. The provider therefore enforces <see cref="MaxBufferedBytes"/> itself, counting the bytes that arrived and have not been read, and when the limit is reached it
/// closes the channel; the next read then fails with a <see cref="DeviceOutputLimitExceededException"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record SshChannelOptions
{
	/// <summary>The default for <see cref="MaxBufferedBytes"/>: 16 MiB.</summary>
	public const int DEFAULT_MAX_BUFFERED_BYTES = 16 * 1024 * 1024;

	/// <summary>Gets the time the channel may take to open.</summary>
	/// <value>A positive duration; 30 seconds by default.</value>
	public TimeSpan OpenTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the most received data the provider holds for a reader that does not keep up.</summary>
	/// <value>A positive number of bytes; <see cref="DEFAULT_MAX_BUFFERED_BYTES"/> by default.</value>
	public int MaxBufferedBytes { get; init; } = DEFAULT_MAX_BUFFERED_BYTES;

	/// <summary>Finds every problem with these options.</summary>
	/// <returns>One short fixed message per problem, naming the member; empty when the options are valid. All problems are reported, not only the first.</returns>
	public IReadOnlyList<string> Validate()
	{
		List<string> problems = [];

		if (OpenTimeout <= TimeSpan.Zero)
		{
			problems.Add($"{nameof(OpenTimeout)}: must be positive.");
		}

		if (MaxBufferedBytes <= 0)
		{
			problems.Add($"{nameof(MaxBufferedBytes)}: must be positive.");
		}

		return problems;
	}
}
