// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tells whether a TLS failure is the alert of a server that refuses the client certificate (RFC 9846 section 6.2).
/// </summary>
/// <remarks>
/// No public member of .NET gives the alert, so the inner exception is read: the Schannel code on Windows, the reason text of OpenSSL elsewhere. Anything else, a generic handshake failure included, is not taken for a refusal,
/// so that it never counts toward the lockout of an account.
/// </remarks>
internal static class NetConfTlsAlert
{
	// SEC_E_UNTRUSTED_ROOT (unknown_ca), SEC_E_CERT_UNKNOWN (bad or unknown certificate), SEC_E_CERT_EXPIRED, CRYPT_E_REVOKED, SEC_E_LOGON_DENIED (access_denied).
	private static readonly int[] _schannelCodes = [unchecked((int)0x80090325), unchecked((int)0x80090327), unchecked((int)0x80090328), unchecked((int)0x80092010), unchecked((int)0x8009030C)];

	private static readonly string[] _openSslReasons =
	[
		"alert unknown ca", "alert bad certificate", "alert certificate unknown", "alert certificate expired", "alert certificate revoked", "alert unsupported certificate", "alert certificate required", "alert access denied",
		"alert decrypt error",
	];

	internal static bool RefusesTheClientCertificate(Exception exception)
	{
		for (Exception? current = exception; current is not null; current = current.InnerException)
		{
			if ((current is Win32Exception native && _schannelCodes.Contains(native.NativeErrorCode))
				|| _openSslReasons.Any(reason => current.Message.Contains(reason, StringComparison.Ordinal)))
			{
				return true;
			}
		}

		return false;
	}

	// The server judged the certificate, so the attempt counts toward the lockout of the account.
	internal static DeviceAuthenticationException Refusal() => new("The NETCONF server refused the client certificate.") { IsDeviceRefusal = true, DeviceStateImpact = DeviceStateImpact.None };
}
