// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// Why a delivery was not applied. The failure alert holds one of these and no other text about the delivery.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<IntakeFailureReasonV1>))]
public enum IntakeFailureReasonV1
{
	/// <summary>The body is not in the format of its source.</summary>
	Unreadable = 0,

	/// <summary>The hook has no source settings.</summary>
	Unconfigured = 1,

	/// <summary>A firing alert has no assignment group, or a new one names a group that does not exist.</summary>
	Unroutable = 2,

	/// <summary>The store or the engine failed, and kept failing through the retries.</summary>
	Failed = 3,
}
