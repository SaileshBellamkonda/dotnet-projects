// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

// What negotiated algorithms protect in both directions.
// Specification: RFC 4253 sections 6.3 and 6.4; RFC 5647 section 5.1.
internal static class SshNegotiatedProtection
{
	private const string NONE = "none";

	public static SshTransportProtections Of(ISshRegistry registry, SshNegotiatedAlgorithms algorithms)
	{
		SshTransportProtections protections = SshTransportProtections.None;

		if (algorithms.CipherClientToServer != NONE && algorithms.CipherServerToClient != NONE)
		{
			protections |= SshTransportProtections.Confidentiality;
		}

		if (Authenticates(algorithms.CipherClientToServer, algorithms.MacClientToServer)
			&& Authenticates(algorithms.CipherServerToClient, algorithms.MacServerToClient))
		{
			protections |= SshTransportProtections.Integrity;
		}

		return protections;

		bool Authenticates(string cipherName, string? macName)
		{
			ISshCipherAlgorithm cipher = SshTransport.Find(registry.Ciphers, cipherName);

			return cipher.MacMode == SshCipherMacMode.Separate
				? macName != NONE && SshTransport.Find(registry.Macs, macName!).TagLength > 0
				: cipher.TagLength > 0;
		}
	}
}
