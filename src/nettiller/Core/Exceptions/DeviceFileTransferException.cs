// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// A file transfer or its verification failed.
/// </summary>
/// <remarks>
/// <para>
/// Raised by SCP transfers (<see cref="INetTillerClient.TransferFileAsync(DeviceTarget, FileTransferRequest, CancellationToken)"/>) when the transfer or its verification
/// fails, and when a local path is refused: local paths are disabled because no <see cref="NetTillerOptions.FileTransferRoot"/> is configured, the path escapes the root,
/// it is a directory, or its directory does not exist. Messages carry neither file content nor credentials.
/// </para>
/// <para>
/// A failure of the connection itself keeps its connection type (<see cref="DeviceConnectionException"/>, <see cref="DeviceHostKeyException"/>,
/// <see cref="DeviceAuthenticationException"/>). The workflow steps report this type with the transfer code, which is retriable.
/// </para>
/// </remarks>
public class DeviceFileTransferException : NetTillerException
{
	/// <summary>Initializes a new instance of the <see cref="DeviceFileTransferException"/> class.</summary>
	public DeviceFileTransferException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceFileTransferException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public DeviceFileTransferException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="DeviceFileTransferException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public DeviceFileTransferException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
