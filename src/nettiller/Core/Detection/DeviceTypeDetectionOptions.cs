// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>Tuning options for <see cref="INetTillerClient.DetectDeviceTypeAsync"/>.</summary>
/// <remarks>
/// <para>
/// The record is immutable; derive a variation with a <see langword="with"/> expression. A reply is looked at each time the device has been quiet for <see cref="QuietPeriod"/>, so a device that answers in
/// milliseconds is not held to a fixed delay: an echoed reply is complete when it holds a match or ends at a prompt, and any other is followed for as long as the device goes on printing. Detection is bounded three ways: each
/// probe by <see cref="ProbeTimeout"/>, the output of each probe by <see cref="MaxProbeOutputLength"/>, and the whole run by <see cref="TotalTimeout"/>. A probe that runs out of any of them is judged on what was
/// read and detection moves on; it never fails the run.
/// </para>
/// </remarks>
public sealed record DeviceTypeDetectionOptions
{
	/// <summary>Gets the quiet period after which what a probe has read so far is judged.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the default of 500 milliseconds.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan? QuietPeriod
	{
		get;
		init
		{
			if (value is { } quiet)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(quiet, TimeSpan.Zero, nameof(QuietPeriod));
			}

			field = value;
		}
	} = TimeSpan.FromMilliseconds(500);

	/// <summary>Gets the most time one probe's reply is waited for; what was read by then is judged and detection moves on.</summary>
	/// <value>A non-negative <see cref="TimeSpan"/>, or <see langword="null"/> for the default of 10 seconds. Zero is the same as the default.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan? ProbeTimeout
	{
		get;
		init
		{
			if (value is { } timeout)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(timeout, TimeSpan.Zero, nameof(ProbeTimeout));
			}

			field = value;
		}
	} = TimeSpan.FromSeconds(10);

	/// <summary>Gets the most time the whole run may take.</summary>
	/// <value>A positive <see cref="TimeSpan"/>. Defaults to 60 seconds. When it runs out, the probes that have not been sent are skipped and the result holds what matched so far.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is zero or negative.</exception>
	public TimeSpan TotalTimeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero, nameof(TotalTimeout));
			field = value;
		}
	} = TimeSpan.FromSeconds(60);

	/// <summary>Gets the most characters one probe's reply may hold.</summary>
	/// <value>A count of at least 1024. Defaults to 65536. A reply that is longer is cut and judged as far as it goes.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is less than 1024.</exception>
	public int MaxProbeOutputLength
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1024, nameof(MaxProbeOutputLength));
			field = value;
		}
	} = 65_536;

	/// <summary>Gets the accuracy at which detection stops trying further commands.</summary>
	/// <value>An integer from 1 to 99. Defaults to 90 (<see cref="DetectionSignature.SPECIFIC_PRIORITY"/>), so the first platform whose own fingerprint matches ends the run. The signatures that share the reply of a command are all judged before detection stops.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is not between 1 and 99.</exception>
	public int EarlyStopAccuracy
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, 1, nameof(EarlyStopAccuracy));
			ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 99, nameof(EarlyStopAccuracy));
			field = value;
		}
	} = DetectionSignature.SPECIFIC_PRIORITY;
}
