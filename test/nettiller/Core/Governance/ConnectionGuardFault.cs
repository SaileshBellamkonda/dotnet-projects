// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// A way in which <see cref="ReferenceConnectionGuard"/> is made to break the connection guard contract, so that a scenario of the contract suite can be seen to fail for it.
/// </summary>
internal enum ConnectionGuardFault
{
	/// <summary>The guard keeps the contract.</summary>
	None,

	/// <summary>It refuses every attempt, also the first one for a device that it has no history with.</summary>
	AlwaysRefuses,

	/// <summary>It refuses every attempt after the first of a connect, so a connect retry ends at the second attempt.</summary>
	RefusesRepeatedAttempts,

	/// <summary>It throws instead of answering with a decision.</summary>
	ThrowsOnEvaluate,

	/// <summary>It answers nothing.</summary>
	AnswersNothing,

	/// <summary>It never refuses, however far it was driven.</summary>
	NeverRefuses,

	/// <summary>It refuses by throwing an exception instead of answering with a refusal.</summary>
	RefusesByThrowing,

	/// <summary>It refuses with the reason code of an allowance, because it did not name a code of its own.</summary>
	RefusesWithTheCodeOfAnAllowance,

	/// <summary>It refuses with the other kind of refusal than the one that its harness declares.</summary>
	RefusesWithTheWrongKind,

	/// <summary>It keeps one state for every device, so what it learns about one device decides for all.</summary>
	SharesOneStateAcrossDevices,

	/// <summary>One state for every protocol of a device.</summary>
	SharesOneStateAcrossProtocols,

	/// <summary>Refuses an attempt of an endpoint.</summary>
	RefusesAnEndpoint,

	/// <summary>It forgets every other device when a device connects, so it keeps what it learned about the device that connected last and nothing else.</summary>
	RemembersOnlyTheLastDevice,

	/// <summary>It throws when it is told an outcome.</summary>
	ThrowsOnObserve,

	/// <summary>It throws when it is told that an attempt it allowed was never made.</summary>
	ThrowsOnObservingNotAttempted,

	/// <summary>It keeps what it holds for an attempt that it allowed and that was never made, so the next attempt is refused as in flight.</summary>
	KeepsTheReservationAfterNotAttempted,

	/// <summary>It keeps what it holds for an attempt that the caller cancelled, so the next attempt is refused as in flight.</summary>
	KeepsTheReservationAfterCancellation,

	/// <summary>It refuses the connection that carries the bytes of a file transfer.</summary>
	RefusesTheFileChannel,

	/// <summary>It throws when it is asked about the connection that carries the bytes of a file transfer.</summary>
	ThrowsForTheFileChannel,
}
