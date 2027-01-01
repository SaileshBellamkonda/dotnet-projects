// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Sample.AppConfig;

/// <summary>
/// Where the service runs. A document writes the member name as a string.
/// </summary>
internal enum DeploymentStage
{
	/// <summary>A developer's machine.</summary>
	Development,

	/// <summary>The test stage.</summary>
	Staging,

	/// <summary>The live stage.</summary>
	Production,
}

/// <summary>
/// The logging section of the settings.
/// </summary>
/// <param name="Level">The lowest level that is logged.</param>
/// <param name="IncludeScopes">Whether scopes are logged.</param>
internal sealed record LoggingSettings(string Level, bool IncludeScopes = false);

/// <summary>
/// The settings of the service. A key is the member name in camel case. A member with a default value or a nullable type
/// may be left out of the file; every other one is required.
/// </summary>
/// <param name="ServiceName">The name of the service.</param>
/// <param name="Stage">Where the service runs.</param>
/// <param name="RequestTimeout">A duration literal, such as <c>1min30s</c>.</param>
/// <param name="StartsAt">A timestamp literal with its offset.</param>
/// <param name="MaintenanceDay">A date literal.</param>
/// <param name="SigningKey">A bytes literal, <c>b"..."</c> in base64.</param>
/// <param name="Logging">The logging section.</param>
/// <param name="MaxUploadBytes">The largest upload accepted.</param>
/// <param name="MaxConnections">The connection limit.</param>
/// <param name="RetryDelay">The pause between attempts, or none.</param>
internal sealed record AppSettings(
	string ServiceName,
	DeploymentStage Stage,
	TimeSpan RequestTimeout,
	DateTimeOffset StartsAt,
	DateOnly MaintenanceDay,
	ReadOnlyMemory<byte> SigningKey,
	LoggingSettings Logging,
	long MaxUploadBytes = 1_048_576,
	int MaxConnections = 100,
	TimeSpan? RetryDelay = null);

/// <summary>
/// The serializer metadata of <see cref="AppSettings"/>. The source generator writes the rest of this class at build time,
/// so no reflection is used.
/// </summary>
[LodeSerializable(typeof(AppSettings))]
internal sealed partial class SettingsContext : LodeSerializerContext;
