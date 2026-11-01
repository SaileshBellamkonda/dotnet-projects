// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// Tests an end-to-end invariant: what the detection reports does not depend on the order in which the host adds the drivers. Every order of the four drivers gives the same candidates, in the same order, for each device.
/// </summary>
/// <remarks>
/// <para>
/// The order of registration never reaches the detector. The registry lists its device types in ordinal order (<c>DeviceDriverRegistry.DeviceTypes</c>), the detector builds its plan from a table sorted by platform name, and it ranks its candidates by accuracy and then by device type, again
/// in ordinal order. Each of the three keeps the result free of the order of registration on its own, so a change that removes only one of them cannot be seen here; a change that removes the registry sort together with the detector sorts can, and only through the rows that tie two platforms.
/// </para>
/// <para>
/// A real device scores each platform at its own accuracy, so for the rows of the real devices the candidates differ in accuracy and cannot show the order of equal candidates; those rows hold that no order of registration changes which platforms are reported or at which accuracy. Only the constructed
/// device with two greetings (see <see cref="ShellDevices"/>) scores two platforms alike, so only its rows can fail on the order of equal candidates, and they are the only evidence of that.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectionRegistrationOrderTests
{
	private static readonly string[] _drivers = ["linux", "frr", "vyos", "nokia"];

	/// <summary>
	/// Verifies that every order of adding the four drivers reports the same exact candidates for the device, with the run unhinted and hinted with <c>linux</c>: registering the Vyos driver before the Linux driver and after it give equal results, and so do the other 22 orders.
	/// </summary>
	/// <param name="device">The name of the device that answers.</param>
	/// <param name="hint">The device type the caller expects, or an empty text for none.</param>
	/// <param name="expected">The expected candidates, as device type and accuracy, comma separated, in order.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("linux", "", "linux:75")]
	[InlineData("linux", "linux", "linux:75")]
	[InlineData("vyos", "", "vyos:90")]
	[InlineData("vyos", "linux", "vyos:90,linux:75")]
	[InlineData("vyos-greeting", "linux", "vyos:90")]
	[InlineData("vyos-greeting-only", "linux", "vyos:90")]
	[InlineData("constructed-two-greetings", "", "frr:90,vyos:90")]
	[InlineData("constructed-two-greetings", "linux", "frr:90,vyos:90")]
	[InlineData("frr", "", "frr:90")]
	[InlineData("frr", "linux", "frr:90")]
	[InlineData("srl", "", "nokia_srl:90")]
	[InlineData("srl", "linux", "nokia_srl:90")]
	public async Task Detect_ADeviceWithTheDriversAddedInAnyOrder_ReportsTheSameCandidates(string device, string hint, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(device);
		ArgumentNullException.ThrowIfNull(hint);
		ArgumentNullException.ThrowIfNull(expected);
		List<string> orders = [.. Permutations(_drivers).Select(static order => string.Join(',', order))];

		// Act
		List<string> reported = [];
		foreach (string order in orders)
		{
			using ServiceProvider host = DetectionRig.HostOf(order, out DeviceDriverRegistry registry);
			DeviceTypeDetectionResult result = await DetectionRig.DetectAsync(registry, device, hint.Length == 0 ? null : hint);
			reported.Add(order + " => " + DetectionRig.Describe(result));
		}

		// Assert
		Assert.Equal(24, orders.Count);
		Assert.Equal(24, orders.Distinct(StringComparer.Ordinal).Count());
		Assert.Equal([.. orders.Select(order => order + " => " + expected)], reported);
	}

	private static IEnumerable<string[]> Permutations(string[] items)
	{
		if (items.Length <= 1)
		{
			yield return items;
			yield break;
		}

		for (int index = 0; index < items.Length; index++)
		{
			string[] rest = [.. items.Where((_, position) => position != index)];
			foreach (string[] tail in Permutations(rest))
			{
				yield return [items[index], .. tail];
			}
		}
	}
}
