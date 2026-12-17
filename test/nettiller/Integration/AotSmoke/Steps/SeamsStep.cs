// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0002 // The smoke host covers the experimental state-source seam, which a host adds by type.

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// What the verbs of the host registered in the container, resolved through the closed-generic lookups the lease uses: the capability providers of the facilities of the host and of the SSH package, the transport factory of
/// the credential domain that selected a protocol, the state sources in registration order, and the refusals of a state source preference.
/// </summary>
internal static class SeamsStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		cancellationToken.ThrowIfCancellationRequested();

		SmokeOutput.Section("seams");
		ServiceProvider provider = host.Provider;

		SmokeOutput.Fact("providers of ISmokeFacility", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<ISmokeFacility>>().Count()));
		SmokeOutput.Fact("providers of ISmokeBrokenFacility", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<ISmokeBrokenFacility>>().Count()));
		SmokeOutput.Fact("providers of ISmokeCircularFacility", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<ISmokeCircularFacility>>().Count()));
		SmokeOutput.Fact("providers of ISshChannelProvider", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<ISshChannelProvider>>().Count()));
		SmokeOutput.Fact("providers of IFileTransferProvider", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<IFileTransferProvider>>().Count()));
		SmokeOutput.Fact("providers of ISmokeUnofferedFacility", SmokeOutput.Number(provider.GetServices<IDeviceCapabilityProvider<ISmokeUnofferedFacility>>().Count()));

		string[] factories = [.. provider.GetKeyedServices<IDeviceTransportFactory>(SmokeHost.SLOT_KEY).Select(static factory => factory.Name).Order(StringComparer.Ordinal)];
		SmokeOutput.Fact("transport factories of the slot domain", string.Join(',', factories));
		SmokeOutput.Check("a credential domain has the one transport factory of its protocol", factories.Length == 1);

		IStateSource[] sources = [.. provider.GetServices<IStateSource>()];
		SmokeOutput.Fact("state sources in registration order", string.Join(',', sources.Select(static source => source.Name)));
		SmokeOutput.Check("the state sources are singletons", sources.SequenceEqual(provider.GetServices<IStateSource>()));
		SmokeOutput.Fact("facility events", string.Join(',', provider.GetRequiredService<SmokeFacilityLog>().Events));

		ReportRefusal("a state source preference without a name", PreferenceRefusal(["bad name"]));
		ReportRefusal("a state source preference without sources", PreferenceRefusal([]));
		return Task.CompletedTask;
	}

	private static void ReportRefusal(string what, string refusal)
	{
		SmokeOutput.Fact(what + " is refused", refusal);
		SmokeOutput.Check(what + " is refused with a message", refusal.Length > 0);
	}

	private static string PreferenceRefusal(string[] names)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddDefaultDrivers());

		try
		{
			_ = builder.ConfigureState(state => state.UpdateStateSourceOrder("cisco_ios", names));
			return string.Empty;
		}
		catch (ArgumentException ex)
		{
			return ex.GetType().Name + ": " + ex.Message;
		}
	}
}
