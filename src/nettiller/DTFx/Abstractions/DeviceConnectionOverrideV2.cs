// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents an optional, per-request override of the device connection target.
/// </summary>
/// <param name="Host">The hostname or IP address to connect to, overriding the configured host. <see langword="null"/> to use the configured host.</param>
/// <param name="Port">The TCP port to connect to, overriding the configured port. <see langword="null"/> to use the configured port.</param>
/// <param name="DeviceType">The device type key (for example <c>cisco_ios</c>), overriding the configured device type. <see langword="null"/> to use the configured device type.</param>
/// <remarks>
/// <para>
/// <see cref="EnterSequence"/> is the key the session sends for Enter, for a router that does not take a line feed: <c>CR</c>, <c>LF</c> or <c>CRLF</c> (any case), or one or two carriage return or line feed characters.
/// <see langword="null"/> (the default) leaves it to the configuration of the worker and the driver. It is an override like the others: a value that differs from the configured one is refused while overrides are disabled.
/// </para>
/// <para>
/// This type deliberately carries only <see cref="Host"/>, <see cref="Port"/>, <see cref="DeviceType"/>, and <see cref="EnterSequence"/>. The account
/// a session authenticates as, and every credential used to authenticate it, come exclusively from the worker's
/// configured options (selected by the activity registration's service key) and are never accepted from an
/// orchestration request. A request can therefore redirect <em>where</em> a command runs, but never <em>who</em> it
/// runs as, and no credential can ever be written into the DTFx orchestration history.
/// </para>
/// <para>
/// Whether an override is honored at all is itself a configuration decision; see the option that controls it on the
/// infrastructure side. When it is disabled, a request that carries any override value fails with
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/>.
/// </para>
/// </remarks>
public sealed record DeviceConnectionOverrideV2(string? Host = null, int? Port = null, string? DeviceType = null)
{
	/// <summary>Gets the key that the session sends for Enter.</summary>
	/// <value><c>CR</c>, <c>LF</c> or <c>CRLF</c> (any case), or one or two carriage return or line feed characters, or <see langword="null"/> (the default) to use the configured one.</value>
	public string? EnterSequence { get; init; }
}
