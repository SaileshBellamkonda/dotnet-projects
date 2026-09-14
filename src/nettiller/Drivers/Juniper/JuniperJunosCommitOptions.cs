// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The options of a Junos <c>commit</c> that <see cref="CommitRequest"/> cannot carry: a trial commit without a delay, a trial commit that also carries a comment, and a commit that leaves the configuration mode.
/// </summary>
/// <remarks>
/// <para>
/// A plain commit, a commit with a comment, a check, and a trial commit with a delay are requests every platform with a candidate understands. Junos takes more at once: <see cref="Confirm"/> without a
/// <see cref="ConfirmDelay"/> uses the delay of the device, a <see cref="Comment"/> may be added to a trial commit, and <see cref="AndQuit"/> ends the configuration mode when the commit succeeds.
/// </para>
/// <para>
/// A <see cref="Check"/> only validates the candidate and applies nothing, so it cannot carry <see cref="Confirm"/> or a <see cref="Comment"/>. A <see cref="ConfirmDelay"/> needs <see cref="Confirm"/>
/// and must be positive; the delay is sent as it is, in minutes, and the device judges its range. The words of the commit line follow one fixed order: the form of the commit, the delay, the comment, and then
/// <c>and-quit</c>.
/// </para>
/// </remarks>
internal sealed record JuniperJunosCommitOptions
{
	// Members: the flags first, then the values; each group in alphabetical order.

	/// <summary>Gets whether the commit leaves the configuration mode when it succeeds (<c>and-quit</c>).</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool AndQuit { get; init; }

	/// <summary>Gets whether the candidate is only validated (<c>commit check</c>).</summary>
	/// <value><see langword="false"/> by default. A check cannot be combined with <see cref="Confirm"/> or a <see cref="Comment"/>.</value>
	public bool Check { get; init; }

	/// <summary>Gets whether the commit is a trial commit that the device rolls back unless it is confirmed (<c>commit confirmed</c>).</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Confirm { get; init; }

	/// <summary>Gets the commit comment (<c>comment "..."</c>).</summary>
	/// <value>A single-line comment without double quotes, backslashes, or control characters, or <see langword="null"/> or the empty string for none.</value>
	public string? Comment { get; init; }

	/// <summary>Gets the delay of a trial commit, in minutes.</summary>
	/// <value>A positive number sent unchanged after <c>confirmed</c>, or <see langword="null"/> for the delay of the device. Requires <see cref="Confirm"/>.</value>
	public int? ConfirmDelay { get; init; }

	/// <summary>Gets the maximum time to wait for each reply of the commit.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>; two minutes by default. <see cref="TimeSpan.Zero"/> waits without a limit.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative; <see cref="ArgumentException.ParamName"/> is <c>ReadTimeout</c>. It is refused when it is set, because a negative wait would otherwise fail after the commit line is on the device, as an unclassified error instead of an unknown commit outcome.</exception>
	public TimeSpan ReadTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(ReadTimeout));
			field = value;
		}
	} = TimeSpan.FromMinutes(2);
}
