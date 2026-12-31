// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>An object that is gone, whether or not it was there before.</summary>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object.</param>
public sealed record S3DeleteResultV1(
	string Bucket,
	string Key) : BaseResult;
