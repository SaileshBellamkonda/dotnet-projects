// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// The hash function of an <c>HmacHeader</c> signature.
/// </summary>
public enum WorkflowWebhookHmacAlgorithm
{
	/// <summary>HMAC-SHA256.</summary>
	Sha256 = 0,

	/// <summary>HMAC-SHA384.</summary>
	Sha384 = 1,

	/// <summary>HMAC-SHA512.</summary>
	Sha512 = 2,
}
