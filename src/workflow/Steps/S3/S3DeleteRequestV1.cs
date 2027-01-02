// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The input of <c>S3/Delete</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>s3</c>.</param>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
public sealed record S3DeleteRequestV1(
	[ConnectionName("s3")] string Connection,
	string Bucket,
	string Key) : BaseInput;
