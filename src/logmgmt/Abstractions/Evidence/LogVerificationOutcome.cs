// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What a verification found.</summary>
public enum LogVerificationOutcome
{
	/// <summary>A sealed window holds more rows than were sealed.</summary>
	RowsAdded,

	/// <summary>A sealed window holds fewer rows than were sealed.</summary>
	RowsMissing,

	/// <summary>A sealed window holds other rows than were sealed.</summary>
	RowsAltered,

	/// <summary>A month with sealed rows is gone without a drop in the partition history.</summary>
	MonthMissing,

	/// <summary>The chain has a gap, or a checkpoint does not follow the one before it.</summary>
	CheckpointMissing,

	/// <summary>A checkpoint was changed after it was signed.</summary>
	CheckpointAltered,

	/// <summary>A published checkpoint is not in the database.</summary>
	PublishedMissing,

	/// <summary>A published checkpoint is not the one in the database.</summary>
	PublishedDiffers,

	/// <summary>A checkpoint is signed by a key that is not among the trusted ones, so it proves nothing.</summary>
	UnknownKey,

	/// <summary>Retention dropped a month whose rows were all covered. Nothing is wrong.</summary>
	Retired,

	/// <summary>Retention dropped a month without a record that all its rows were covered.</summary>
	RetiredWithoutFullCoverage,
}
