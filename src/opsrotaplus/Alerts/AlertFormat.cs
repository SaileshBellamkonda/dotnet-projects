// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Alerts;

/// <summary>The payload format of a source.</summary>
public enum AlertFormat
{
	/// <summary>The webhook payload of Alertmanager, version 4.</summary>
	Alertmanager = 0,

	/// <summary>The webhook payload of Grafana alerting, version 1.</summary>
	Grafana = 1,

	/// <summary>Any JSON body, read through configured paths.</summary>
	Generic = 2
}
