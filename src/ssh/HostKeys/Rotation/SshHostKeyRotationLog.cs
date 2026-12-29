// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.HostKeys.Rotation;

// The log records of host key rotation. They name no user, key or address.
// Specification: none (GoldBull design).
internal static partial class SshHostKeyRotationLog
{
	public static ILogger? Create(IServiceProvider provider) =>
		provider.GetService<ILoggerFactory>()?.CreateLogger("GoldBull.Ssh.HostKeys.Rotation");

	[LocalizedLoggerMessage(17450, LogLevel.Information, "New host keys of a server were proven and recorded: {Count}.")]
	public static partial void Recorded(ILogger? logger, int count);

	[LocalizedLoggerMessage(17451, LogLevel.Warning, "A server did not prove the host keys it listed, so none of them is recorded.")]
	public static partial void NotProven(ILogger? logger);

	[LocalizedLoggerMessage(17452, LogLevel.Debug, "An advertisement of host keys was ignored: it is malformed or holds too many keys.")]
	public static partial void AdvertisementIgnored(ILogger? logger);

	[LocalizedLoggerMessage(17453, LogLevel.Warning, "The known hosts could not be brought up to date. Error type: {ErrorType}.")]
	public static partial void UpdateFailed(ILogger? logger, string errorType);

	[LocalizedLoggerMessage(17454, LogLevel.Warning, "A proof of host keys could not be signed. Error type: {ErrorType}.")]
	public static partial void SigningFailed(ILogger? logger, string errorType);
}
