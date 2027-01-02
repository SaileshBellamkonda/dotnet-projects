// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs.Internal;

/// <summary>What a connection of type <c>sqs</c> says about its service, with the secret references read.</summary>
/// <remarks>Not a record: the text of a record would hold the secret key.</remarks>
internal sealed class SqsConnectionSettings
{
	/// <summary>Gets the region, or <see langword="null"/> when only an address is set.</summary>
	public string? Region { get; init; }

	/// <summary>Gets the address of the service, or <see langword="null"/> for that of the region.</summary>
	public string? ServiceUrl { get; init; }

	/// <summary>Gets the access key id, or <see langword="null"/> for the default credential chain.</summary>
	public string? AccessKeyId { get; init; }

	/// <summary>Gets the secret access key, or <see langword="null"/> for the default credential chain.</summary>
	public string? SecretAccessKey { get; init; }
}
