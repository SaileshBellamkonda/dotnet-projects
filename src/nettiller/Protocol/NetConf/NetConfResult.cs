// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The answer of a device to a NETCONF call.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 6241 sections 4 and 8.4.</para>
/// <para>The reply and the persist token are secrets of the call, so the text of the record shows neither.</para>
/// </remarks>
public sealed record NetConfResult
{
	/// <summary>Gets the XML of the data of the reply.</summary>
	/// <value><see langword="null"/> when the reply holds no data.</value>
	public string? Xml { get; init; }

	/// <summary>Gets a value indicating whether <see cref="Xml"/> was cut.</summary>
	/// <value>Always <see langword="false"/> for a structured reply: one that is over the limit fails the call instead.</value>
	public bool Truncated { get; init; }

	/// <summary>Gets the <c>rpc-error</c> elements of a reply that succeeded.</summary>
	/// <value>Warnings only, as a reply with an error fails the call; empty by default.</value>
	public IReadOnlyList<NetConfRpcError> Errors { get; init; } = [];

	/// <summary>Gets the plan of a dry run.</summary>
	/// <value><see langword="null"/> for a call that was sent.</value>
	public string? PlannedText { get; init; }

	/// <summary>Gets the token that confirms or cancels a confirmed commit, also from another session.</summary>
	/// <value><see langword="null"/> for every other call.</value>
	public string? PersistId { get; init; }

	/// <inheritdoc/>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfResult {{ Length = {Xml?.Length ?? 0}, Truncated = {Truncated}, Errors = {Errors.Count} }}");
}
