// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The parts a test of one health check needs: a fake clock, a source of snapshots that the test writes, and the options as the container serves them (validated, by name).
/// </summary>
/// <remarks>
/// <para>
/// A check is built from <see cref="Source"/> and <see cref="Options"/>, run with <see cref="Run"/>, and the result is read as it is: the status, the fixed description and the data. The numbers the check judges are the ones a test
/// puts in <see cref="TestHealthSource.Snapshot"/>. Nothing here starts a host.
/// </para>
/// </remarks>
internal sealed class HealthCheckRig : IDisposable
{
	private readonly ServiceProvider _provider;

	/// <summary>Initializes a new instance of the <see cref="HealthCheckRig"/> class.</summary>
	/// <param name="configure">Changes the options without a name, which the checks of the process read.</param>
	/// <param name="named">The options of a credential domain: its key and what to change.</param>
	public HealthCheckRig(Action<NetTillerHealthOptions>? configure = null, (string Key, Action<NetTillerHealthOptions> Configure)? named = null)
	{
		Time = new ManualTimeProvider();
		Source = new TestHealthSource(Time);
		ServiceCollection services = new();
		OptionsBuilder<NetTillerHealthOptions> defaults = services.AddOptions<NetTillerHealthOptions>();
		if (configure is not null)
		{
			_ = defaults.Configure(configure);
		}

		if (named is { } domain)
		{
			_ = services.AddOptions<NetTillerHealthOptions>(domain.Key).Configure(domain.Configure);
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<NetTillerHealthOptions>, NetTillerHealthOptionsValidator>());
		_provider = services.BuildServiceProvider();
		Options = _provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>();
	}

	/// <summary>Gets the fake clock.</summary>
	public ManualTimeProvider Time { get; }

	/// <summary>Gets the source that hands the checks the snapshot of the test.</summary>
	public TestHealthSource Source { get; }

	/// <summary>Gets the options as the container serves them.</summary>
	public IOptionsMonitor<NetTillerHealthOptions> Options { get; }

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();

	/// <summary>Runs a check the way a health check service does, with the registration of the check in the context.</summary>
	/// <param name="check">The check.</param>
	/// <param name="failureStatus">The failure status of the registration, or <see langword="null"/> for the default.</param>
	/// <returns>The result.</returns>
	public static async Task<HealthCheckResult> Run(IHealthCheck check, HealthStatus? failureStatus = null)
	{
		HealthCheckContext context = new() { Registration = new HealthCheckRegistration("test", check, failureStatus, null) };
		return await check.CheckHealthAsync(context, TestContext.Current.CancellationToken);
	}
}
