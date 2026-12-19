// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// One write that an operation is going to make, stated before anything is sent, so that policies, approval hooks and write gates can judge it.
/// </summary>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed record DeviceWriteIntent
{
	/// <summary>Gets the kind of the write.</summary>
	public required WriteKind Kind { get; init; }

	/// <summary>Gets the canonical summary of the write: one line of at most 2,048 characters that holds no secret (see <see cref="DeviceIntentText"/>).</summary>
	public required string Text { get; init; }

	/// <summary>Gets the details of a commit, set only when <see cref="Kind"/> is <see cref="WriteKind.Commit"/>.</summary>
	public CommitDetail? Commit { get; init; }
}
