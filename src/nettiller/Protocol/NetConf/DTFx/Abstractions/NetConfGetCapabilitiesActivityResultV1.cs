// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.NetConf.DTFx;

/// <summary>
/// Represents the capabilities of a device.
/// </summary>
/// <seealso cref="NetConfGetCapabilitiesActivityRequestV1"/>
public sealed record NetConfGetCapabilitiesActivityResultV1 : BaseResult
{
	/// <summary>
	/// Gets the capability URIs that the device sent.
	/// </summary>
	/// <value>The URIs, without the secrets of the credential domain.</value>
	public IReadOnlyList<string> Capabilities { get; init; } = [];

	/// <summary>
	/// Gets the data models that the capabilities name.
	/// </summary>
	/// <value>The models.</value>
	public IReadOnlyList<NetConfActivityModuleV1> Modules { get; init; } = [];

	/// <summary>
	/// Gets whether the device has the <c>:candidate</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsCandidate { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:writable-running</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsWritableRunning { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:confirmed-commit:1.1</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsConfirmedCommit { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:validate:1.1</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsValidate { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:rollback-on-error</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsRollbackOnError { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:startup</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsStartup { get; init; }

	/// <summary>
	/// Gets whether the device has the <c>:xpath</c> capability.
	/// </summary>
	/// <value><see langword="true"/> when it does.</value>
	public bool SupportsXPath { get; init; }

	/// <summary>
	/// Gets whether the client dropped entries of the capability list, which it bounds.
	/// </summary>
	/// <value><see langword="true"/> when the lists are not complete.</value>
	public bool Truncated { get; init; }

	/// <summary>
	/// Returns the sizes and the settings of the record, never its texts, which can hold device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"NetConfGetCapabilitiesActivityResultV1 {{ Capabilities = {Capabilities?.Count ?? 0}, Modules = {Modules?.Count ?? 0}, Truncated = {Truncated} }}");
}
