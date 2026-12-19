// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The one table that classifies every <see cref="NetTillerException"/>: its <see cref="NetTillerFailureKind"/>, whether repeating the operation can succeed, and what it did to the device.
/// </summary>
/// <remarks>
/// <para>
/// The table is a type-pattern <see langword="switch"/>, most derived type first (the compiler rejects an arm that a previous arm already covers). It is evaluated when a property of
/// <see cref="NetTillerException"/> is read, not when the exception is constructed, because the data a few arms look at (<see cref="DeviceModeException.Kind"/>,
/// <see cref="DeviceCommitOutcomeUnknownException.CommitConfirmed"/>, <see cref="DeviceConfigException.RetainedLineCount"/>) is set after construction. A type that is not listed (a subclass in
/// another assembly) takes the row of its nearest listed base type. Nothing here uses reflection.
/// </para>
/// <para>
/// Defaults are conservative where the type alone cannot tell: <see cref="DeviceConnectionException"/> is raised both while connecting and when an established connection drops, so its
/// impact is <see cref="DeviceStateImpact.Unknown"/>; the connect path of a transport refines it to <see cref="DeviceStateImpact.None"/> at its throw site. Retriability agrees with the
/// classification of the workflow steps (<c>DeviceErrorCodes</c>) except for an unclassified exception, which is not retriable here (fail closed).
/// </para>
/// <para>
/// A kind that no exception type stands for has no arm. <see cref="NetTillerFailureKind.LockoutGuard"/> is a refinement of <see cref="DeviceAuthenticationException"/> that a throw site sets with an
/// object initializer: the row of the type (not retriable, the device untouched) stays, and only the kind a caller reads differs.
/// </para>
/// </remarks>
internal static class NetTillerFailureTable
{
	/// <summary>
	/// The simple names of every exception type that has a row (or is the fallback row), kept in step with the <c>switch</c> below by a test that scans the exception sources.
	/// </summary>
	/// <remarks>Adding a <see cref="NetTillerException"/> subclass to the <c>Exceptions</c> folder without adding it here and to the <c>switch</c> fails that test.</remarks>
	internal static readonly string[] ClassifiedTypeNames =
	[
		nameof(NetTillerException),
		nameof(DeviceAuthenticationException),
		nameof(DeviceBusyException),
		nameof(DeviceCommitOutcomeUnknownException),
		nameof(DeviceConfigException),
		nameof(DeviceConnectionException),
		nameof(DeviceConnectTimeoutException),
		nameof(DeviceFileTransferException),
		nameof(DeviceHostKeyException),
		nameof(DeviceModeException),
		nameof(DeviceOutputLimitExceededException),
		nameof(DevicePromptNotFoundException),
		nameof(DeviceReadException),
		nameof(DeviceReadTimeoutException),
		nameof(DeviceUnsupportedException),
		nameof(DeviceLeaseStoreException),
		nameof(DeviceAuthorizationException),
		nameof(DeviceProtocolException),
	];

	/// <summary>Classifies an exception.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>The row for <paramref name="exception"/>.</returns>
	internal static FailureRow Of(NetTillerException exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception switch
		{
			DeviceAuthenticationException => new FailureRow(NetTillerFailureKind.AuthenticationFailed, IsRetriable: false, DeviceStateImpact.None),
			DeviceHostKeyException => new FailureRow(NetTillerFailureKind.HostKeyRejected, IsRetriable: false, DeviceStateImpact.None),
			DeviceConnectTimeoutException => new FailureRow(NetTillerFailureKind.ConnectTimeout, IsRetriable: true, DeviceStateImpact.None),
			DeviceConnectionException => new FailureRow(NetTillerFailureKind.ConnectFailed, IsRetriable: true, DeviceStateImpact.Unknown),
			DeviceOutputLimitExceededException => new FailureRow(NetTillerFailureKind.OutputLimitExceeded, IsRetriable: false, DeviceStateImpact.Unknown),
			DeviceReadTimeoutException => new FailureRow(NetTillerFailureKind.ReadTimeout, IsRetriable: true, DeviceStateImpact.Unknown),
			DeviceReadException => new FailureRow(NetTillerFailureKind.ReadFailed, IsRetriable: true, DeviceStateImpact.Unknown),
			DevicePromptNotFoundException => new FailureRow(NetTillerFailureKind.PromptNotFound, IsRetriable: true, DeviceStateImpact.None),
			DeviceCommitOutcomeUnknownException { CommitConfirmed: true } => new FailureRow(NetTillerFailureKind.CommitOutcomeUnknown, IsRetriable: false, DeviceStateImpact.Changed),
			DeviceCommitOutcomeUnknownException => new FailureRow(NetTillerFailureKind.CommitOutcomeUnknown, IsRetriable: false, DeviceStateImpact.Unknown),
			DeviceModeException { Kind: DeviceModeKind.Enable } => new FailureRow(NetTillerFailureKind.AuthenticationFailed, IsRetriable: false, DeviceStateImpact.None),
			DeviceModeException => new FailureRow(NetTillerFailureKind.ModeChangeFailed, IsRetriable: false, DeviceStateImpact.Unknown),
			DeviceConfigException { RetainedLineCount: 0 } => new FailureRow(NetTillerFailureKind.ConfigRejected, IsRetriable: false, DeviceStateImpact.None),
			DeviceConfigException { RetainedLineCount: > 0 } => new FailureRow(NetTillerFailureKind.ConfigRejected, IsRetriable: false, DeviceStateImpact.Changed),
			DeviceConfigException => new FailureRow(NetTillerFailureKind.ConfigRejected, IsRetriable: false, DeviceStateImpact.Unknown),
			DeviceBusyException => new FailureRow(NetTillerFailureKind.DeviceBusy, IsRetriable: true, DeviceStateImpact.None),
			DeviceUnsupportedException => new FailureRow(NetTillerFailureKind.Unsupported, IsRetriable: false, DeviceStateImpact.None),
			DeviceFileTransferException => new FailureRow(NetTillerFailureKind.FileTransferFailed, IsRetriable: true, DeviceStateImpact.Unknown),
			DeviceLeaseStoreException => new FailureRow(NetTillerFailureKind.LeaseStoreUnavailable, IsRetriable: true, DeviceStateImpact.None),
			DeviceAuthorizationException => new FailureRow(NetTillerFailureKind.AuthorizationDenied, IsRetriable: false, DeviceStateImpact.None),
			DeviceProtocolException => new FailureRow(NetTillerFailureKind.ProtocolError, IsRetriable: false, DeviceStateImpact.Unknown),
			_ => new FailureRow(NetTillerFailureKind.Unknown, IsRetriable: false, DeviceStateImpact.Unknown),
		};
	}

	/// <summary>The classification of one exception.</summary>
	/// <param name="Kind">The failure category.</param>
	/// <param name="IsRetriable">Whether repeating the operation can succeed.</param>
	/// <param name="Impact">What the failure did to the device.</param>
	internal readonly record struct FailureRow(NetTillerFailureKind Kind, bool IsRetriable, DeviceStateImpact Impact);
}
