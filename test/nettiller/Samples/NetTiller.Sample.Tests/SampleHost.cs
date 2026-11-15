// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The host of the tests that look at the seams of the sample: the container a host writes, with the template sources the sample needs, and the verbs of the sample.
/// </summary>
internal static class SampleHost
{
	/// <summary>The host name of the sample device; the loopback device has no address, but the client needs one.</summary>
	internal const string HOST = "loopback.example.com";

	/// <summary>The port of the sample device; the sample has no default port, so the client refuses a target without one.</summary>
	internal const int PORT = 4000;

	/// <summary>The password of the tests that look at what a transcript holds: a literal the session masks before it hands text to a sink.</summary>
	internal const string PASSWORD = "Sup3rS3cret!";

	/// <summary>Gets the token of the cancellation of the running test.</summary>
	internal static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Creates a target for the sample device.</summary>
	/// <param name="password">The password of the target, or <see langword="null"/> for a target without credentials.</param>
	/// <returns>The target.</returns>
	internal static DeviceTarget Target(string? password = null) => new(HOST, Port: PORT, DeviceType: SampleNames.DEVICE_TYPE, Credentials: password is null ? null : new DeviceCredentials(Password: password));

	/// <summary>Builds the container of a host that adds the sample.</summary>
	/// <param name="parts">The parts of the sample, which hold the device and the records of the sinks.</param>
	/// <returns>The container; the caller disposes it.</returns>
	/// <remarks>
	/// The sample adds a template provider, and a provider needs the template engine of the host: <c>UseTextExtractTemplates</c> is the host's call, in either order with the verbs of the sample, never theirs.
	/// </remarks>
	internal static ServiceProvider Build(SampleParts parts)
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSampleParts(parts);
		return services.BuildServiceProvider();
	}

	/// <summary>Gets the client of a container.</summary>
	/// <param name="provider">The container.</param>
	/// <returns>The client of the default credential domain.</returns>
	internal static INetTillerClient Client(ServiceProvider provider) => provider.GetRequiredService<INetTillerClient>();
}
