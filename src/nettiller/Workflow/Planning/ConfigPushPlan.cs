// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Captures the parts of a configuration change that decide which steps a push takes.
/// </summary>
/// <param name="HasGuard">Whether the change has a guard, so a guard step runs first.</param>
/// <param name="BackupBeforeChange">Whether the configuration is read before the change.</param>
/// <param name="HasVerify">Whether the change has a verification.</param>
/// <param name="HasRollback">Whether rollback commands exist.</param>
/// <param name="SaveAfterVerify">Whether the running configuration is saved once the change is verified.</param>
/// <param name="VerifyTimeout">How long verification may keep re-checking.</param>
/// <param name="VerifySchedule">The waits between verification checks; required when <paramref name="HasVerify"/> is set.</param>
/// <param name="SaveIfSupported">
/// Whether a save that fails as unsupported still ends the push as applied (a device type without a save command). Meaningful only
/// with <paramref name="SaveAfterVerify"/>.
/// </param>
/// <param name="ReconcileTimeout">How long the device is read back after a commit that was not confirmed, before the planner decides.</param>
/// <param name="ReconcileSchedule">The waits between those reads; required to wait at all, and when it is <see langword="null"/> the first read decides.</param>
/// <remarks>
/// Reading the device back needs evidence: the hash read before the change (<paramref name="BackupBeforeChange"/>) proves that the
/// change is not in effect, and the verification (<paramref name="HasVerify"/>) proves that it is. With neither, a commit that was not
/// confirmed cannot be resolved.
/// </remarks>
internal readonly record struct ConfigPushPlan(
	bool HasGuard,
	bool BackupBeforeChange,
	bool HasVerify,
	bool HasRollback,
	bool SaveAfterVerify,
	TimeSpan VerifyTimeout,
	BackoffSchedule? VerifySchedule,
	bool SaveIfSupported = false,
	TimeSpan ReconcileTimeout = default,
	BackoffSchedule? ReconcileSchedule = null);
