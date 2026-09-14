// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// Huawei VRPv8 driver for devices with two-stage configuration: lines go to a candidate that a commit activates.
/// </summary>
/// <remarks>
/// <para>
/// The platform is described by data (see the Huawei VRPv8 platform description): the prompt with its state mark, the views, the save, the rejection of a line, the commit line with its quoted comment, the refusal
/// of a comment that holds a quote, a backslash, a question mark or a control character, the markers of a refused commit, and the waits. The class adds what data cannot say: after the login nothing is written before the device shows
/// its first prompt, as on <see cref="HuaweiDriver"/>.
/// </para>
/// <para>
/// Serves <c>huawei_vrpv8</c>, over SSH only. The candidate belongs to the session: a commit leaves the system view, and lines that are not committed are dropped when the session leaves it.
/// </para>
/// </remarks>
internal sealed class HuaweiVrpv8Driver : DeviceDriver
{
	/// <summary>Initializes a new instance of the <see cref="HuaweiVrpv8Driver"/> class.</summary>
	public HuaweiVrpv8Driver()
		: base(HuaweiVrpv8Platform.Descriptor)
	{
	}

	/// <summary>Waits for the first prompt of the login and writes nothing.</summary>
	/// <param name="context">What the hook can do to the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the first prompt was read.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceReadTimeoutException">The prompt did not come within the read timeout of the session.</exception>
	/// <exception cref="DeviceOutputLimitExceededException">The device sent more than the output limit of the session.</exception>
	protected override ValueTask LoginAsync(DriverContext context, CancellationToken cancellationToken) => HuaweiDriver.AwaitFirstPromptAsync(context, cancellationToken);
}
