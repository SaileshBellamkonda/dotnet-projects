// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// How an <c>HmacHeader</c> signature is written.
/// </summary>
public enum WorkflowWebhookHmacEncoding
{
	/// <summary>Hexadecimal digits, in either case.</summary>
	Hex = 0,

	/// <summary>Base64.</summary>
	Base64 = 1,
}
