// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample.DTFx;

/// <summary>
/// Represents the answer of the device of the sample to the text of an <see cref="EchoActivityRequestV1"/>.
/// </summary>
/// <remarks>
/// <para>
/// The text has been scrubbed of the secrets of the credential domain and cut to the largest output length that the options of the domain allow, so it can be kept in the orchestration history.
/// </para>
/// </remarks>
/// <seealso cref="EchoActivityRequestV1"/>
public sealed record EchoActivityResultV1 : BaseResult
{
	/// <summary>
	/// Gets the output that the device printed for the text.
	/// </summary>
	/// <value>The scrubbed and bounded output; empty when the device printed nothing.</value>
	public required string Text { get; init; }

	/// <summary>
	/// Gets whether <see cref="Text"/> was cut to the largest output length.
	/// </summary>
	/// <value><see langword="true"/> when the output of the device was longer than the limit and <see cref="Text"/> holds its beginning; otherwise <see langword="false"/>.</value>
	public bool Truncated { get; init; }
}
