// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// The options of a PAN-OS <c>commit</c> that <see cref="CommitRequest"/> cannot carry: a forced commit and a partial commit with its scopes and virtual system.
/// </summary>
/// <remarks>
/// <para>
/// A plain commit and a commit with a comment are requests every platform with a candidate understands. PAN-OS takes more at once: <see cref="Force"/> adds a word to the line, and <see cref="Partial"/> turns the commit into
/// a partial one that can name a <see cref="Vsys">virtual system</see>, leave out the device and network scope (<see cref="ExcludeDeviceAndNetwork"/>) and the policy and objects scope (<see cref="ExcludePolicyAndObjects"/>), and set the option for no virtual system (<see cref="NoVsys"/>).
/// </para>
/// <para>
/// The scopes, the virtual system and <see cref="NoVsys"/> only make sense for a partial commit, so they are refused without <see cref="Partial"/>. A partial commit that names nothing is refused. The word <c>excluded</c> follows each scope that is left out.
/// </para>
/// </remarks>
internal sealed record PaloAltoPanosCommitOptions
{
	// Members: the flags first (alphabetical), then the strings (alphabetical), then the timeout.

	/// <summary>Gets whether a partial commit leaves out the device and network scope.</summary>
	/// <value><see langword="false"/> by default. Requires <see cref="Partial"/>.</value>
	public bool ExcludeDeviceAndNetwork { get; init; }

	/// <summary>Gets whether the commit is forced (<c>force</c>).</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Force { get; init; }

	/// <summary>Gets whether the option for no virtual system is named in a partial commit.</summary>
	/// <value><see langword="false"/> by default. Requires <see cref="Partial"/>; it may be combined with <see cref="Vsys"/>.</value>
	public bool NoVsys { get; init; }

	/// <summary>Gets whether the commit is a partial commit (<c>partial</c>).</summary>
	/// <value><see langword="false"/> by default. It is required by every other option that shapes a partial commit.</value>
	public bool Partial { get; init; }

	/// <summary>Gets whether a partial commit leaves out the policy and objects scope.</summary>
	/// <value><see langword="false"/> by default. Requires <see cref="Partial"/>.</value>
	public bool ExcludePolicyAndObjects { get; init; }

	/// <summary>Gets the commit comment (<c>description "..."</c>).</summary>
	/// <value>A single-line comment without double quotes, backslashes, or control characters, or <see langword="null"/> or the empty string for none. A comment of white space only is written as it is, inside the quotes.</value>
	public string? Comment { get; init; }

	/// <summary>Gets the virtual system a partial commit names.</summary>
	/// <value>A name of ASCII letters, digits, dots, underscores, and hyphens, of any length, or <see langword="null"/> or the empty string for none. A non-empty name requires <see cref="Partial"/>.</value>
	public string? Vsys { get; init; }

	/// <summary>Gets the maximum time to wait for the whole commit job, counted from the commit line.</summary>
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
