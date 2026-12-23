// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Agent;

/// <summary>The message numbers and signature flags of the agent protocol.</summary>
/// <remarks>Specification: RFC 9987 sections 5, 8.1 and 8.3.</remarks>
internal static class SshAgentMessages
{
	public const byte FAILURE = 5;
	public const byte REQUEST_IDENTITIES = 11;
	public const byte IDENTITIES_ANSWER = 12;
	public const byte SIGN_REQUEST = 13;
	public const byte SIGN_RESPONSE = 14;

	public const uint RSA_SHA2_256_FLAG = 0x02;
	public const uint RSA_SHA2_512_FLAG = 0x04;
}
