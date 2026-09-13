// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The options of an IOS XR <c>commit</c> that <see cref="CommitRequest"/> cannot carry: a label and a commit that replaces the running configuration.
/// </summary>
/// <remarks>
/// <para>
/// The commit line is composed as <c>commit [replace] [label L] [confirmed N] [comment C]</c>, in that order of words; the comment is last, because everything after <c>comment</c> is its text. A plain commit and a
/// trial commit (<see cref="ConfirmDelay"/>) each take a label, a comment, both, or neither. <see cref="Replace"/> may be added to any of them and makes the commit answer the question the router asks before it
/// replaces the running configuration.
/// </para>
/// <para>
/// The options are checked before anything is sent: a delay that is not above zero, a label that is not one word without control characters, a comment with a control character, and a question mark in either text
/// (the router reads it as a request for help) are refused with an <see cref="ArgumentException"/> that names the rule and never quotes the label or the comment. No limit is placed on the length of a label or a comment or on the character
/// a label starts with.
/// </para>
/// </remarks>
internal sealed record CiscoXrCommitOptions
{
	/// <summary>Gets the number of seconds after which a trial commit rolls back unless it is confirmed (<c>commit confirmed</c>).</summary>
	/// <value>
	/// A number above zero, or <see langword="null"/> (the default) for a commit that is not a trial. The unit is seconds. The vendor documents a range of 30 to 300 seconds
	/// (the Cisco 8000 Series system management command reference, configuration management commands); the driver does not enforce it and sends the number as it is, so the router decides.
	/// </value>
	public int? ConfirmDelay { get; init; }

	/// <summary>Gets the commit comment (<c>commit comment</c>).</summary>
	/// <value>
	/// A one-line text without control characters and question marks, or <see langword="null"/> or the empty string for none. White space at the end is cut off; white space at the start is kept.
	/// </value>
	public string? Comment { get; init; }

	/// <summary>Gets the commit label (<c>commit label</c>).</summary>
	/// <value>One word without white space, control characters and question marks, or <see langword="null"/> or the empty string for none.</value>
	public string? Label { get; init; }

	/// <summary>Gets whether the commit replaces the running configuration with the candidate (<c>commit replace</c>).</summary>
	/// <value><see langword="false"/> by default. When it is <see langword="true"/> the question the router asks is answered with <c>yes</c>.</value>
	public bool Replace { get; init; }

	/// <summary>Gets the maximum time to wait for each reply of the commit, and so for the answer to a question.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>; 120 seconds by default. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative; <see cref="ArgumentException.ParamName"/> is <c>ReadTimeout</c>. It is refused when it is set, because a negative wait would otherwise fail after the commit line is on the device, as an unclassified error instead of an unknown commit outcome.</exception>
	public TimeSpan ReadTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(ReadTimeout));
			field = value;
		}
	} = TimeSpan.FromSeconds(120);
}
