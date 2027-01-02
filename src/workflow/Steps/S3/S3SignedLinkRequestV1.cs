// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.S3;

/// <summary>The input of <c>S3/SignedLink</c>.</summary>
/// <param name="Connection">The name of a connection of type <c>s3</c>.</param>
/// <param name="Bucket">The bucket.</param>
/// <param name="Key">The key of the object. It does not start with <c>/</c> and has no <c>..</c> segment.</param>
/// <param name="Write">Whether the link writes the object instead of reading it, which <see cref="S3StepOptions.AllowWriteLinks"/> has to allow.</param>
/// <param name="LifetimeSeconds">How long the link works, at most <see cref="S3StepOptions.MaxLinkLifetime"/>, or <see langword="null"/> for <see cref="S3StepOptions.DefaultLinkLifetime"/>.</param>
public sealed record S3SignedLinkRequestV1(
	[ConnectionName("s3")] string Connection,
	string Bucket,
	string Key,
	bool Write = false,
	int? LifetimeSeconds = null) : BaseInput;
