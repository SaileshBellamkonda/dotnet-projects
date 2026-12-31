// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>An object that is stored.</summary>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="Sha256">The SHA-256 digest of the content in lower case hex.</param>
public sealed record S3PutResultV1(
	string Bucket,
	string Key,
	long Size,
	string Sha256) : BaseResult;
