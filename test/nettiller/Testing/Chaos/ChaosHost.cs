// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <summary>
/// Builds the hosts of the chaos scenarios the way a consumer of the test-support package does (the lab platform of the consumer samples, the in-memory device as the session protocol, a manual clock), with the gates of this folder in front of the transports and,
/// when a scenario asks for it, the faults of the package and a transcript sink.
/// </summary>
internal static class ChaosHost
{
	/// <summary>Builds a host.</summary>
	/// <param name="clock">The manual clock of the host.</param>
	/// <param name="faults">The faults to put into every connection, or <see langword="null"/> for a healthy device.</param>
	/// <param name="configure">Optional changes to the options of the host.</param>
	/// <param name="transcripts">A sink for the transcripts of the sessions, or <see langword="null"/> for none.</param>
	/// <returns>The container, which the caller disposes, and the gates that stand in front of its transports.</returns>
	internal static (ServiceProvider Provider, DeviceGates Gates) Build(ManualTimeProvider clock, FaultPlan? faults = null, Action<NetTillerOptions>? configure = null, ISessionTranscriptSink? transcripts = null)
	{
		(ServiceCollection services, INetTillerBuilder builder) = LabHost.Register(clock, sessionLogDirectory: null, configure);
		_ = builder.UseFakeDeviceProtocol();
		DeviceGates gates = StandInFront(services);
		if (faults is not null)
		{
			_ = builder.ConfigureDecorators(decorators => _ = decorators.AddFaultInjection(faults));
		}

		if (transcripts is not null)
		{
			_ = builder.ConfigureObservability(scope => _ = scope.AddTranscriptSink(transcripts));
		}

		return (LabHost.BuildProvider(services), gates);
	}

	/// <summary>Creates the target of a call to the lab device on a port.</summary>
	/// <param name="port">The port, or <see langword="null"/> for the default one.</param>
	/// <param name="deviceKey">The stable key of the device, or <see langword="null"/> to identify it by its endpoint.</param>
	/// <param name="host">The host of the call: the host of the lab, or another one that the in-memory device directory serves as a device of its own.</param>
	/// <returns>A target that names the host and the device type of the lab platform.</returns>
	internal static DeviceTarget Target(int? port = null, string? deviceKey = null, string host = LabHost.DEVICE_HOST) =>
		new(host, port, LabDriver.DEVICE_TYPE, DeviceKey: deviceKey);

	// Puts the gates in front of the factory that the verb of the fake-device protocol registered for the default credential domain, the way a test puts a probe in front of a factory.
	private static DeviceGates StandInFront(ServiceCollection services)
	{
		ServiceDescriptor registered = services.Last(static descriptor => descriptor.ServiceType == typeof(IDeviceTransportFactory) && descriptor.ServiceKey is null);
		_ = services.Remove(registered);
		DeviceGates gates = new();
		_ = services.AddSingleton<IDeviceTransportFactory>(provider =>
		{
			gates.StandInFrontOf((IDeviceTransportFactory)registered.ImplementationFactory!(provider));
			return gates;
		});
		return gates;
	}
}
