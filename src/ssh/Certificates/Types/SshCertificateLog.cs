// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>The log messages of certificates, with the event ids from 17000 on.</summary>
/// <remarks>
/// <para>
/// No record names a person: the server logs the login itself, and the audit of the login holds the identifier of the
/// certificate.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshCertificateLog
{
	[LocalizedLoggerMessage(17000, LogLevel.Warning, "The user certificate from {RemoteEndPoint} was refused: {Reason}. Serial number: {SerialNumber}. Authority: {Authority}.")]
	public static partial void UserCertificateRefused(ILogger? logger, string remoteEndPoint, string reason, ulong serialNumber, string authority);

	[LocalizedLoggerMessage(17001, LogLevel.Warning, "A user certificate from {RemoteEndPoint} could not be read: it is not well formed, or it goes beyond a limit.")]
	public static partial void UserCertificateNotRead(ILogger? logger, string remoteEndPoint);

	[LocalizedLoggerMessage(17002, LogLevel.Warning, "The host certificate from {RemoteEndPoint} was not accepted: {Reason}. Serial number: {SerialNumber}. Authority: {Authority}.")]
	public static partial void HostCertificateNotAccepted(ILogger? logger, string remoteEndPoint, string reason, ulong serialNumber, string authority);

	[LocalizedLoggerMessage(17003, LogLevel.Warning, "A host certificate from {RemoteEndPoint} could not be read: it is not well formed, or it goes beyond a limit.")]
	public static partial void HostCertificateNotRead(ILogger? logger, string remoteEndPoint);
}
