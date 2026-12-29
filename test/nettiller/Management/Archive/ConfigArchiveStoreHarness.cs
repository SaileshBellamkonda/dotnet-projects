// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The harness of <see cref="InMemoryConfigArchiveStore"/>, with a small cap so that the scenario of the cap stays cheap.
/// </summary>
/// <param name="fault">What the store does wrong.</param>
internal sealed class ConfigArchiveStoreHarness(ConfigArchiveStoreFault fault = ConfigArchiveStoreFault.None) : IConfigArchiveStoreContractHarness
{
	private const int CAP = 1024;

	/// <inheritdoc/>
	public IConfigArchiveStore Store { get; } = new InMemoryConfigArchiveStore(CAP, fault);

	/// <inheritdoc/>
	public int MaxTextChars => CAP;

	/// <inheritdoc/>
	public string UnknownVersionId => "999999";

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
