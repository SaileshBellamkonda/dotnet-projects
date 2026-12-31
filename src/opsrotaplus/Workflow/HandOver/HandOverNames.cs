// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Workflow.HandOver;

/// <summary>The names the notifier and the hand-over workflow share.</summary>
internal static class HandOverNames
{
	/// <summary>The name the workflow is registered under.</summary>
	public const string HAND_OVER_WORKFLOW = "OpsRotaPlus/NotifyHandOver";

	/// <summary>The version of the workflow.</summary>
	public const string VERSION = "V1";

	/// <summary>Gets the instance id of the notice of an override, which adding and cancelling have one each of.</summary>
	/// <param name="overrideId">The id of the override.</param>
	/// <param name="cancelled">Whether the notice is about the cancellation.</param>
	/// <returns>The instance id.</returns>
	public static string InstanceId(Guid overrideId, bool cancelled)
		=> cancelled ? $"opsrotaplus-override-{overrideId:N}-cancelled" : $"opsrotaplus-override-{overrideId:N}";
}
