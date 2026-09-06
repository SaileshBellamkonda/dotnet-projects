// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// One pattern a read waits for: a regular expression as text, the options to evaluate it with, and what a match means.
/// </summary>
/// <remarks>
/// <para>
/// The pattern is data, not a compiled <see cref="Regex"/>, so a platform description can carry it and the engine decides how to compile and bound it. It is a .NET regular expression
/// evaluated against the text received since the read started. A pattern that matches the empty string is invalid, because it would end every read at once.
/// </para>
/// <para>
/// A read carries an ordered list of patterns; when several match the same text, the one listed first wins.
/// </para>
/// <para>
/// A pattern may name its own <see cref="Settle">settle time</see>, for a read whose patterns need different ones: the question of a device that waits for its answer needs no quiet window, while the prompt
/// in the same read keeps the window in which a later prompt wins.
/// </para>
/// </remarks>
public sealed record ReadPattern
{
	/// <summary>Gets the regular expression.</summary>
	/// <value>A .NET regular expression that does not match the empty string.</value>
	public required string Pattern { get; init; }

	/// <summary>Gets the options the expression is evaluated with.</summary>
	/// <value><see cref="RegexOptions.None"/> by default.</value>
	public RegexOptions Options { get; init; } = RegexOptions.None;

	/// <summary>Gets what a match of this pattern means to the reader.</summary>
	/// <value><see cref="ReadPatternRole.Expect"/> by default.</value>
	public ReadPatternRole Role { get; init; } = ReadPatternRole.Expect;

	/// <summary>Gets how long the channel must stay silent after a match of this pattern before the read returns.</summary>
	/// <value>
	/// A non-negative duration, or <see langword="null"/> (the default) for the settle time of the read (<see cref="DriverRead.Settle"/>). Zero ends the read at the match. When text that arrives during the
	/// settle time brings a later match, the settle time of the pattern of that match applies from then on.
	/// </value>
	/// <remarks>
	/// The settle time protects the next write from a device that is still drawing, and lets a prompt that the device draws again a moment later win. A question that the device asks and then waits on
	/// (a password prompt that answers a line the session typed) has neither: the device prints nothing more until it is answered.
	/// </remarks>
	public TimeSpan? Settle { get; init; }

	/// <summary>Gets whether the expression is made for this one read and not kept by the session.</summary>
	/// <value><see langword="false"/> by default: the session keeps the expression of a pattern, so the patterns of a platform are built once. <see langword="true"/> for a pattern made from a command or a line (the echo), which is read once and never again.</value>
	internal bool OneShot { get; init; }
}
