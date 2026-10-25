// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Harness;

/// <summary>
/// What a <see cref="FakeDevice"/> reports to the activity after it was asked to commit.
/// </summary>
/// <remarks>
/// A hook that returns <see cref="Unconfirmed"/> decides for itself what really happened on the device (it commits the candidate, commits it
/// later, changes something else, or does nothing), which is how the tests model the three ways a commit whose outcome is unknown can end.
/// </remarks>
internal enum FakeCommitResult
{
	/// <summary>The candidate is committed and the activity reports it.</summary>
	Confirmed = 0,

	/// <summary>The activity fails with <c>CommitOutcomeUnknown</c>; the device state is whatever the hook left.</summary>
	Unconfirmed = 1,

	/// <summary>
	/// The candidate is committed, and the activity then fails with <c>CommitOutcomeUnknown</c> and the reason of a commit that completed before a
	/// later step of the same call (leaving configuration mode, saving) failed, which is how the Core session reports it.
	/// </summary>
	ConfirmedThenLaterStepFailed = 2,
}
