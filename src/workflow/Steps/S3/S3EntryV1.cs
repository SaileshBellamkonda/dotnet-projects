// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>An object found by <c>S3/List</c>.</summary>
/// <param name="Key">The key of the object.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="ModifiedAt">When the object was last written.</param>
public sealed record S3EntryV1(
	string Key,
	long Size,
	DateTimeOffset ModifiedAt);
