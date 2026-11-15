// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// The host of the tests: the container that a host writes for the workflow satellite of the sample, with the loopback device behind the sample transport and the credential domain that the steps reach it through.
/// </summary>
internal static class SampleHost
{
	/// <summary>The host name that the credential domain is configured with; the loopback device has no address, but the client needs one.</summary>
	internal const string HOST = "loopback.example.com";

	/// <summary>The port that the credential domain is configured with; the sample has no default port, so the client refuses a target without one.</summary>
	internal const int PORT = 4000;

	/// <summary>The service key of a keyed credential domain.</summary>
	internal const string KEY = "lab";

	/// <summary>The password that the credential domain is configured with; a literal that no output may carry.</summary>
	internal const string PASSWORD = "Sup3rS3cret!";

	/// <summary>A secret that a contributor of the credential domain supplies; a literal that no output may carry.</summary>
	internal const string CONTRIBUTED_SECRET = "Contributed-Tok3n-77";

	/// <summary>Builds the collection of a host: the Core registration of a credential domain, with the transport and the platform of the sample, and a contributor of a secret.</summary>
	/// <param name="device">The loopback device that the transport connects to.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <param name="configure">Changes the options of the credential domain after the host set them, or <see langword="null"/>.</param>
	/// <param name="time">The time provider of the host, or <see langword="null"/> for the real one.</param>
	/// <returns>The collection; the satellite is not added yet.</returns>
	internal static ServiceCollection Services(LoopbackDevice device, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null)
	{
		ArgumentNullException.ThrowIfNull(device);

		ServiceCollection services = new();
		if (time is not null)
		{
			_ = services.AddSingleton(time);
		}

		INetTillerBuilder netTiller = services.AddNetTillerWithDefaultDrivers(
			options =>
			{
				options.Host = HOST;
				options.Port = PORT;
				options.DeviceType = SampleNames.DEVICE_TYPE;
				options.Password = PASSWORD;
				configure?.Invoke(options);
			},
			key);
		_ = netTiller.UseSampleProtocol(device).AddSampleDriver();
		if (key is null)
		{
			_ = services.AddSingleton<ISecretsContributor>(new FixedSecretsContributor(CONTRIBUTED_SECRET));
		}
		else
		{
			_ = services.AddKeyedSingleton<ISecretsContributor>(key, new FixedSecretsContributor(CONTRIBUTED_SECRET));
		}

		return services;
	}

	/// <summary>Adds the satellite to a collection the way a host does: the verb on the worker builder of the workflow engine.</summary>
	/// <param name="services">The collection.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The collection.</returns>
	internal static ServiceCollection WithSampleSteps(this ServiceCollection services, string? key = null)
	{
		ArgumentNullException.ThrowIfNull(services);

		_ = services.AddWorkflowWorker(builder => builder.AddNetTillerSampleSteps(key));
		return services;
	}

	/// <summary>Resolves the step of the satellite from the container, the way the worker resolves it for each run.</summary>
	/// <param name="provider">The container.</param>
	/// <param name="key">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	/// <returns>The step.</returns>
	internal static ISampleSteps Steps(IServiceProvider provider, string? key = null)
	{
		ArgumentNullException.ThrowIfNull(provider);

		return key is null ? provider.GetRequiredService<ISampleSteps>() : provider.GetRequiredKeyedService<ISampleSteps>(key);
	}

	/// <summary>Reads the configuration that a host binds the options of a credential domain from.</summary>
	/// <param name="values">The keys and values.</param>
	/// <returns>The configuration.</returns>
	internal static IConfiguration Configuration(params IEnumerable<(string Key, string Value)> values)
		=> new ConfigurationBuilder().AddInMemoryCollection(values.Select(static value => new KeyValuePair<string, string?>(value.Key, value.Value))).Build();
}
