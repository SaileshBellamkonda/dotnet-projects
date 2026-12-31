// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The input of <c>S3/List</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>s3</c>.</param>
/// <param name="Bucket">The bucket.</param>
/// <param name="Prefix">What the keys start with; <c>{Bucket}/{Prefix}</c> has to be an allowed destination.</param>
/// <param name="MaxEntries">The most entries to return, at most <see cref="S3StepOptions.MaxListEntries"/>.</param>
/// <param name="ContinuationToken">The token of the result before, or <see langword="null"/> to start at the first key.</param>
public sealed record S3ListRequestV1(
	[ConnectionName("s3")] string Connection,
	string Bucket,
	string Prefix = "",
	int? MaxEntries = null,
	string? ContinuationToken = null) : BaseInput;
