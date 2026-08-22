// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.History;

/// <summary>The start of a payload and the size of the whole of it.</summary>
public sealed record RunGraphPayloadSummary
{
	/// <summary>Gets the start of the serialized payload; it is not necessarily JSON.</summary>
	public required string Preview { get; init; }

	/// <summary>Gets the size of the whole payload in UTF-8 bytes, when it is known.</summary>
	public long? Size { get; init; }

	/// <summary>Gets whether <see cref="Preview"/> leaves part of the payload out, as far as <see cref="Size"/> tells.</summary>
	public bool IsPartial => Size is { } size && size > Encoding.UTF8.GetByteCount(Preview);
}
