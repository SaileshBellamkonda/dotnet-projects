// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// The device refused a YANG Patch (RFC 8072 section 2.3).
/// </summary>
/// <remarks>
/// The message names at most eight error tags with the identifiers of their edits, and nothing else that the device sent. A status that says more than a refused patch, such as a busy device or a
/// failed server, is thrown as that failure instead.
/// </remarks>
public sealed class RestConfPatchException : DeviceConfigException
{
	/// <summary>Initializes a new instance of the <see cref="RestConfPatchException"/> class.</summary>
	public RestConfPatchException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConfPatchException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public RestConfPatchException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="RestConfPatchException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public RestConfPatchException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>Gets what the device reported for the edits.</summary>
	/// <value>Empty when the device reported nothing for an edit, as for an error of the whole patch.</value>
	public IReadOnlyList<RestConfEditStatus> EditStatuses { get; init; } = [];
}
