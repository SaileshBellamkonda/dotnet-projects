// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The operations of <see cref="INetTillerClient"/> that an <see cref="INetTillerOperationFilter"/> sees, one value per client member.
/// </summary>
/// <remarks>
/// <para>
/// The set is closed: a filter can switch over it without a default branch that hides a new member. An operation that a later release adds to the client gets a value of its own, so a filter that
/// must refuse every operation it does not know can do that by listing the ones it knows.
/// </para>
/// </remarks>
public enum DeviceOperationKind
{
	/// <summary>One command (<see cref="INetTillerClient.SendCommandAsync"/>).</summary>
	SendCommand = 0,

	/// <summary>Several commands over one connection (<see cref="INetTillerClient.SendCommandsAsync"/>).</summary>
	SendCommands = 1,

	/// <summary>Configuration lines (<see cref="INetTillerClient.SendConfigAsync"/>).</summary>
	SendConfig = 2,

	/// <summary>Reading the configuration (<see cref="INetTillerClient.GetConfigAsync(DeviceTarget, ConfigSource, CancellationToken)"/>).</summary>
	GetConfig = 3,

	/// <summary>Transferring a file (<see cref="INetTillerClient.TransferFileAsync"/>).</summary>
	TransferFile = 4,

	/// <summary>Probing a connection (<see cref="INetTillerClient.TestConnectionAsync"/>).</summary>
	TestConnection = 5,

	/// <summary>A caller-defined operation on one connection (<see cref="INetTillerClient.ExecuteAsync{T}"/>).</summary>
	Execute = 6,

	/// <summary>Detecting the device type (<see cref="INetTillerClient.DetectDeviceTypeAsync"/>).</summary>
	DetectDeviceType = 7,

	/// <summary>
	/// Opening a session that the caller then holds (<see cref="INetTillerDeviceClient.OpenAsync"/>). A filter sees the open and nothing of what the caller does with the session afterwards.
	/// </summary>
	Open = 8,

	/// <summary>A typed operation of a management protocol that is not a command line: the call names the operation and the kind of access it needs (<see cref="DeviceOperationContext.OperationName"/>, <see cref="DeviceOperationContext.Access"/>) and carries no command text.</summary>
	Management = 9,
}
