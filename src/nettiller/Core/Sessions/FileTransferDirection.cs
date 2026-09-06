// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The direction of an SCP file transfer.
/// </summary>
/// <remarks>
/// <para>
/// Set on <see cref="FileTransferRequest.Direction"/>, it decides which of <see cref="FileTransferRequest.LocalPath"/> and <see cref="FileTransferRequest.Content"/> is
/// valid: an upload (<see cref="Put"/>) needs exactly one of them, and a download (<see cref="Get"/>) needs a local path and no content. Other combinations are refused
/// with an <see cref="ArgumentException"/> before a transfer starts.
/// </para>
/// </remarks>
public enum FileTransferDirection
{
	/// <summary>Copy a local file or content to the device.</summary>
	Put = 0,

	/// <summary>Copy a file from the device to the local side.</summary>
	Get = 1,
}
