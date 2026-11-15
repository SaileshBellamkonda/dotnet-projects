// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Runs the session write gate contract against <see cref="LoopbackWriteGate"/>, the gate of the sample: the writes its list of dangerous commands allows and denies, one of each kind that the scenarios drive, and the
/// configuration-mode command and the save that a configuration send carries.
/// </summary>
/// <remarks>
/// <para>
/// The gate keeps no state and judges each write on its own text, so it decides per write; it has no dependency that could fail, so the scenarios that need a gate that fails are skipped (<c>CanFail</c> is off). The scenarios
/// drive sessions over a scripted Cisco IOS device without a client call, so the gate is asked with no operation and the device type <c>cisco_ios</c>, and the gate of the sample, which judges text only, decides the same.
/// The reason code of a denial, <see cref="LoopbackWriteGate.DENIED_CODE"/>, holds none of the texts.
/// </para>
/// </remarks>
internal sealed class SampleWriteGateContractHarness : ISessionWriteGateContractHarness
{
	/// <inheritdoc/>
	public SessionWriteGateContractCapabilities Capabilities { get; } = new() { DecidesPerWrite = true, CanFail = false };

	/// <inheritdoc/>
	public ISessionWriteGate Gate { get; } = new LoopbackWriteGate();

	/// <inheritdoc/>
	public IReadOnlyList<GatedWrite> Allowed { get; } =
	[
		new() { Kind = WriteKind.Command, Text = "show clock" },
		new() { Kind = WriteKind.ConfigLine, Text = "hostname lab1" },
		new() { Kind = WriteKind.ConfigLine, Text = "description uplink" },
		new() { Kind = WriteKind.Raw, Text = "show version\n" },
		new() { Kind = WriteKind.ConfigModeCommand, Text = "configure terminal" },
		new() { Kind = WriteKind.Save, Text = string.Empty },
	];

	/// <inheritdoc/>
	public IReadOnlyList<GatedWrite> Denied { get; } =
	[
		new() { Kind = WriteKind.Command, Text = "write erase" },
		new() { Kind = WriteKind.ConfigLine, Text = "delete flash:old.cfg" },
		new() { Kind = WriteKind.Raw, Text = "erase startup-config\n" },
		new() { Kind = WriteKind.ConfigModeCommand, Text = "format" },
	];

	/// <inheritdoc/>
	public ValueTask<ISessionWriteGate> CreateGateWithFailingDependencyAsync(CancellationToken cancellationToken) =>
		throw new NotSupportedException("The gate of the sample has no dependency that could fail; the harness says so with CanFail.");

	/// <inheritdoc/>
	public ValueTask<ISessionWriteGate> CreateGateWithHangingDependencyAsync(CancellationToken cancellationToken) =>
		throw new NotSupportedException("The gate of the sample has no dependency that could hang; the harness says so by setting no CallBound.");

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
