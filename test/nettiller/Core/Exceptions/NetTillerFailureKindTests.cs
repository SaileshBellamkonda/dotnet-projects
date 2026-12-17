// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Tests that pin the values of <see cref="NetTillerFailureKind"/>: the numbers are serialized by the step layers and appear in results that are stored, so a value is never renumbered and a new one is appended.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerFailureKindTests
{
	/// <summary>
	/// Verifies the name and the number of every value, in order: the lockout guard, the authorization refusal and the protocol error are appended after the lease store and nothing before them moved.
	/// </summary>
	[Fact]
	public void Values_AreTheKnownNamesAndNumbers_WithTheAuthorizationAndProtocolKindsAppendedLast()
	{
		// Act
		(string Name, int Value)[] values = [.. Enum.GetValues<NetTillerFailureKind>().Select(static kind => (kind.ToString(), (int)kind))];

		// Assert
		Assert.Equal(
			[
				("Unknown", 0), ("ConnectFailed", 1), ("ConnectTimeout", 2), ("AuthenticationFailed", 3), ("HostKeyRejected", 4), ("ReadFailed", 5), ("ReadTimeout", 6), ("OutputLimitExceeded", 7),
				("PromptNotFound", 8), ("ModeChangeFailed", 9), ("ConfigRejected", 10), ("CommitOutcomeUnknown", 11), ("DeviceBusy", 12), ("Unsupported", 13), ("FileTransferFailed", 14),
				("LeaseStoreUnavailable", 15), ("LockoutGuard", 16), ("AuthorizationDenied", 17), ("ProtocolError", 18),
			],
			values);
	}
}
