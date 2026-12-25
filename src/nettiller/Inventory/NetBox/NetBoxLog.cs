// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Log messages of the NetBox package (event ids 15100 to 15199). The templates are fixed and carry the name of the source and counts only: never a device, an address or a credential.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class NetBoxLog
{
	/// <summary>The owner of the block: the full name of this assembly.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Inventory.NetBox";

	/// <summary>The first id of the block that this package reserves.</summary>
	internal const int FIRST = 15100;

	/// <summary>The last id of the block that this package reserves.</summary>
	internal const int LAST = 15199;

	internal const int DEVICES_WITHOUT_TYPE = 15100;

	internal const int DEVICES_SKIPPED = 15101;

	internal const int LIFECYCLE_RECORDS_SKIPPED = 15102;

	/// <summary>Gets the block of the package.</summary>
	internal static LogEventRange Block { get; } = new("Inventory (NetBox source)", FIRST, LAST);

	[LoggerMessage(EventId = DEVICES_WITHOUT_TYPE, EventName = "NetBoxDevicesWithoutType", Level = LogLevel.Warning,
		Message = "The inventory source {Source} lists {Count} devices without a device type, because PlatformMap has no entry for their platform.")]
	internal static partial void DevicesWithoutType(ILogger logger, string source, int count);

	[LoggerMessage(EventId = DEVICES_SKIPPED, EventName = "NetBoxDevicesSkipped", Level = LogLevel.Warning,
		Message = "The inventory source {Source} skipped {Count} devices that it could not list. The detailed listing names each with its reason.")]
	internal static partial void DevicesSkipped(ILogger logger, string source, int count);

	[LoggerMessage(EventId = LIFECYCLE_RECORDS_SKIPPED, EventName = "NetBoxLifecycleRecordsSkipped", Level = LogLevel.Warning,
		Message = "The lifecycle source {Source} skipped {Count} records that it could not use. The detailed listing names each with its reason.")]
	internal static partial void LifecycleRecordsSkipped(ILogger logger, string source, int count);
}
