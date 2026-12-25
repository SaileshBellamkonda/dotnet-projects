// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>The refusals of certificate keys. A record names the certificate and the address, never a user or host name.</summary>
/// <remarks>Specification: RFC 6187 section 5.</remarks>
internal static partial class SshX509Log
{
	[LocalizedLoggerMessage(17500, LogLevel.Warning, "The host key certificate from {RemoteEndPoint} was refused at {Time}: {Reason}. Issuer: {Issuer}. Serial number: {SerialNumber}.")]
	public static partial void HostKeyRefused(ILogger? logger, string remoteEndPoint, string time, string reason, string issuer, string serialNumber);

	[LocalizedLoggerMessage(17501, LogLevel.Warning, "The user certificate from {RemoteEndPoint} was refused at {Time}: {Reason}. Issuer: {Issuer}. Serial number: {SerialNumber}.")]
	public static partial void UserKeyRefused(ILogger? logger, string remoteEndPoint, string time, string reason, string issuer, string serialNumber);

	[LocalizedLoggerMessage(17502, LogLevel.Warning, "A certificate key from {RemoteEndPoint} could not be checked at {Time}: {ErrorType}.")]
	public static partial void CheckFailed(ILogger? logger, string remoteEndPoint, string time, string errorType);
}
