// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf.Workflow;

/// <summary>
/// Represents what a device says it supports over RESTCONF, the answer to a <see cref="RestConfGetCapabilitiesStepRequestV1"/>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8040 sections 3.3.3 and 9, and RFC 8525 section 3. The texts are those of the device, scrubbed of the secrets of the credential domain. A list is cut when the device reports more than the library keeps, and
/// <see cref="Truncated"/> says so. The step fails with <c>[NT:OutputLimitExceeded]</c> when the whole answer is larger than the largest output length of the credential domain (<c>NetTillerStepOptions.MaxOutputLength</c>).
/// </para>
/// </remarks>
/// <seealso cref="RestConfGetCapabilitiesStepRequestV1"/>
public sealed record RestConfGetCapabilitiesStepResultV1 : BaseResult
{
	/// <summary>
	/// Gets the capability URIs of the server.
	/// </summary>
	/// <value>The URIs as the device lists them; empty when it lists none.</value>
	public IReadOnlyList<string> Capabilities { get; init; } = [];

	/// <summary>
	/// Gets the YANG modules of the device.
	/// </summary>
	/// <value>The modules of the YANG library; empty when the device has none.</value>
	public IReadOnlyList<RestConfStepModuleV1> Modules { get; init; } = [];

	/// <summary>
	/// Gets the datastores that the YANG library lists.
	/// </summary>
	/// <value>Identities with their module name, such as <c>ietf-datastores:operational</c>; empty when the library lists none.</value>
	public IReadOnlyList<string> Datastores { get; init; } = [];

	/// <summary>
	/// Gets the revision of the YANG library of the device.
	/// </summary>
	/// <value>The <c>yang-library-version</c>, or <see langword="null"/> when it was not read.</value>
	public string? YangLibraryVersion { get; init; }

	/// <summary>
	/// Gets whether a list was cut because the device reports more than is kept.
	/// </summary>
	/// <value><see langword="true"/> when something was left out; defaults to <see langword="false"/>.</value>
	public bool Truncated { get; init; }

	/// <summary>
	/// Returns the numbers of capabilities, modules and datastores, never their texts, which are device data.
	/// </summary>
	/// <returns>The description.</returns>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RestConfGetCapabilitiesStepResultV1 {{ Capabilities = {Capabilities?.Count ?? 0}, Modules = {Modules?.Count ?? 0}, Datastores = {Datastores?.Count ?? 0}, Truncated = {Truncated} }}");
}
