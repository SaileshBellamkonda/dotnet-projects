// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// One error that a device reported in the <c>errors</c> body of an answer (RFC 8040 section 7.1).
/// </summary>
/// <remarks>
/// <para>
/// Read the errors of a failed call with <see cref="RestConfExceptionExtensions.GetRestConfErrors(Exception)"/>. The texts are those of the device, with the secrets of the call and the key values of secret lists masked
/// and the length bounded. A device can name data in them, so treat them as data of the device.
/// </para>
/// </remarks>
public sealed record RestConfError
{
	/// <summary>Gets the layer that reported the error.</summary>
	/// <value><c>transport</c>, <c>rpc</c>, <c>protocol</c> or <c>application</c>; <see langword="null"/> when the device names none of them.</value>
	public string? Type { get; init; }

	/// <summary>Gets the error tag.</summary>
	/// <value>A tag of RFC 8040 section 7, or <c>unknown</c>.</value>
	public required string Tag { get; init; }

	/// <summary>Gets the error tag of the application.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public string? AppTag { get; init; }

	/// <summary>Gets the data that the error is about.</summary>
	/// <value>The instance identifier of <c>error-path</c>, or <see langword="null"/>.</value>
	public string? Path { get; init; }

	/// <summary>Gets the text of the device.</summary>
	/// <value>The <c>error-message</c>, or <see langword="null"/>.</value>
	public string? Message { get; init; }

	/// <summary>Returns the tag, and nothing else that the device sent.</summary>
	/// <returns>The description.</returns>
	public override string ToString() => $"RestConfError {{ Tag = {Tag} }}";
}
