// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx;

/// <summary>
/// Represents a request to send a line of text to the device of the sample and read it back.
/// </summary>
/// <remarks>
/// <para>
/// The request is credential-free by construction: the account and every secret come from the options of the credential domain that the activities are registered for, and the optional <see cref="Connection"/> can only redirect where the
/// command runs (see <see cref="DeviceConnectionOverrideV2"/>). <see cref="Text"/> is kept verbatim in the orchestration history, so never put a secret in it.
/// </para>
/// </remarks>
/// <seealso cref="EchoActivityResultV1"/>
public sealed record EchoActivityRequestV1 : BaseInput
{
	/// <summary>
	/// Gets the text to send: one line of printable characters, at most 256 of them.
	/// </summary>
	/// <value>The text; the activity refuses a blank text, a longer one and one that holds a control character.</value>
	public required string Text { get; init; }

	/// <summary>
	/// Gets the optional override of the connection target.
	/// </summary>
	/// <value>The host, port and device type to use instead of the configured ones, or <see langword="null"/> to use the configured target. The host of the credential domain may refuse an override.</value>
	public DeviceConnectionOverrideV2? Connection { get; init; }
}
