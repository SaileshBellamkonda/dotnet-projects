// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server.Proxy;

/// <summary>
/// The part of the path base that the forwarded headers of a trusted proxy supplied, kept as a feature of the request.
/// </summary>
/// <remarks>
/// <para>
/// The framework's forwarded-headers middleware replaces the path base with the value of <c>X-Forwarded-Prefix</c> and
/// leaves no mark of it. A proxy that strips the prefix and sends the header and a proxy that keeps the prefix and sends the
/// header look the same afterwards, yet the raw request target differs. The API forwarder, which builds its call from the
/// raw target, reads this record to know which prefix it may find missing.
/// </para>
/// <para>
/// Only the last value of the header is read (one proxy hop), so a header that holds two prefixes records the last one.
/// </para>
/// </remarks>
internal sealed class UiForwardedPrefix
{
	private UiForwardedPrefix(PathString before) => Before = before;

	/// <summary>Gets the path base before the forwarded headers were applied.</summary>
	/// <value>The path base; empty for none.</value>
	public PathString Before { get; }

	/// <summary>Gets the path base the forwarded headers supplied.</summary>
	/// <value>The prefix; empty when no header changed the path base.</value>
	public PathString Prefix { get; private set; }

	/// <summary>
	/// Creates the record for a prefix, as a request that a header changed would hold it.
	/// </summary>
	/// <param name="prefix">The prefix.</param>
	/// <returns>The record.</returns>
	public static UiForwardedPrefix Of(PathString prefix) => new(PathString.Empty) { Prefix = prefix };

	/// <summary>
	/// Starts a record, before the forwarded headers are applied.
	/// </summary>
	/// <param name="before">The path base as it is.</param>
	/// <returns>The record, whose prefix is empty until <see cref="Complete"/>.</returns>
	public static UiForwardedPrefix Begin(PathString before) => new(before);

	/// <summary>
	/// Finishes the record, after the forwarded headers were applied.
	/// </summary>
	/// <param name="after">The path base as it is now.</param>
	public void Complete(PathString after) => Prefix = after.HasValue && !after.Equals(Before, StringComparison.Ordinal) ? after : PathString.Empty;
}
