// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// A warning that the device sent with a change, or that the client added about the clean up of a change.
/// </summary>
/// <param name="Tag">The <c>error-tag</c> of the warning, or <see langword="null"/>.</param>
/// <param name="Message">The message, without the secrets of the credential domain and bounded, or <see langword="null"/>. It is device text.</param>
public sealed record NetConfActivityWarningV1(string? Tag = null, string? Message = null)
{
	/// <summary>
	/// Returns a description without the message, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => $"NetConfActivityWarningV1 {{ MessageLength = {Message?.Length ?? 0} }}";
}
