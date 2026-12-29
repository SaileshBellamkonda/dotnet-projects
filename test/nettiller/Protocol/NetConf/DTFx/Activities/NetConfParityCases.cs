// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx.Activities;

/// <summary>
/// The failures of the client and the code that each must be reported with. The table is one data file that the workflow tests and the Durable Task tests both read, so a code cannot differ between the two layers.
/// </summary>
internal static class NetConfParityCases
{
	internal static IReadOnlyDictionary<string, string> Codes { get; } =
		JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Parity", "NetConfFailureCodes.json")))!;

	internal static NetTillerException Raise(string type) => type switch
	{
		nameof(DeviceAuthorizationException) => new DeviceAuthorizationException("refused"),
		nameof(DeviceProtocolException) => new DeviceProtocolException("refused"),
		nameof(DeviceBusyException) => new DeviceBusyException("refused"),
		nameof(DeviceConfigException) => new DeviceConfigException("refused"),
		nameof(DeviceUnsupportedException) => new DeviceUnsupportedException("refused"),
		nameof(DeviceOutputLimitExceededException) => new DeviceOutputLimitExceededException("refused"),
		nameof(DeviceCommitOutcomeUnknownException) => new DeviceCommitOutcomeUnknownException("refused"),
		nameof(DeviceAuthenticationException) => new DeviceAuthenticationException("refused"),
		nameof(DeviceConnectionException) => new DeviceConnectionException("refused"),
		_ => new DeviceConnectTimeoutException("refused"),
	};
}
