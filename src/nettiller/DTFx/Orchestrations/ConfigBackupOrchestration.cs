// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME"/>: reads a device's configuration, hashes it,
/// and reports whether it differs from the previous backup.
/// </summary>
/// <remarks>
/// Every source is read with the read-only <c>NetTiller/Config/Get</c> activity, retried with durable timers on transient
/// failures. The returned hash is computed by the activity over the normalized text before redaction, so it is stable
/// across runs and can be stored as the next <see cref="ConfigBackupInputV2.PreviousSha256"/>. A device-level failure is
/// returned as <see cref="DeviceOutcome.Failed"/> with an error code, never thrown.
/// </remarks>
/// <seealso cref="ConfigBackupInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME, Version = NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class ConfigBackupOrchestration : OrchestrationBase<ConfigBackupInputV2, ConfigBackupResultV2>
{
	/// <inheritdoc/>
	protected override async Task<ConfigBackupResultV2> ExecuteAsync(EOrchestrationContext context, ConfigBackupInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateBackup(input), nameof(input));

		INetTillerConfigActivities activities = NetTillerOrchestrationSupport.CreateConfigReader(context, input.Target, input.Retry);
		DeviceConnectionOverrideV2 connection = NetTillerOrchestrationSupport.ToConnection(input.Target);
		List<ConfigBackupSnapshotV2> snapshots = [];
		bool allKeyed = true;

		foreach (DeviceConfigSource source in input.Sources)
		{
			try
			{
				DeviceConfigSnapshotV2 snapshot = await activities.GetConfigV2Async(new DeviceGetConfigRequestV2(connection) { Source = source, KeyedHash = input.KeyedHash }).ConfigureAwait(true);
				allKeyed &= snapshot.KeyedHash;
				snapshots.Add(new ConfigBackupSnapshotV2(source, snapshot.Sha256)
				{
					Length = snapshot.Length,
					Truncated = snapshot.Truncated,
					Text = input.IncludeText ? snapshot.Text : null,
				});
			}
			catch (DurableTaskFailedException exception)
			{
				(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
				return new ConfigBackupResultV2(input.Target.Name, DeviceOutcome.Failed)
				{
					ErrorCode = code,
					Error = message,
					PreviousSha256 = input.PreviousSha256,
					Snapshots = snapshots,
				};
			}
		}

		string sha256 = snapshots[0].Sha256;
		return new ConfigBackupResultV2(input.Target.Name, DeviceOutcome.Succeeded)
		{
			Sha256 = sha256,
			PreviousSha256 = input.PreviousSha256,
			Changed = !string.Equals(sha256, input.PreviousSha256, StringComparison.OrdinalIgnoreCase),
			KeyedHash = input.KeyedHash && allKeyed,
			Snapshots = snapshots,
		};
	}
}
