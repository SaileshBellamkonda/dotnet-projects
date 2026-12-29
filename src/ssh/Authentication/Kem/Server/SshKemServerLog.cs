// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem.Server;

/// <summary>The log messages of the server half, with the event ids from 17150 on.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static partial class SshKemServerLog
{
	public const string CATEGORY = "GoldBull.Ssh.Authentication.Kem.Server";

	[LocalizedLoggerMessage(17150, LogLevel.Warning, "The platform cannot encapsulate with ML-KEM, so publickey-kem is not offered.")]
	public static partial void NotOffered(ILogger? logger);
}
