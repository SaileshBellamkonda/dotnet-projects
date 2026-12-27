// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>The Crypto steps as a host registers them, with keys that are read from configuration through secret references.</summary>
internal sealed class CryptoStepsHost : IDisposable
{
	private readonly ServiceProvider _provider;

	public CryptoStepsHost(int? maxInputBytes = null, params (string Name, CryptoKeyUsage Usage, string? Value)[] keys)
	{
		Dictionary<string, string?> values = keys.ToDictionary(static key => $"TestKeys:{key.Name}", static key => key.Value);
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
		services.AddConnectionSecrets();
		services.Configure<CryptoStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, options =>
		{
			foreach ((string name, CryptoKeyUsage usage, string? _) in keys)
			{
				options.Keys.Add(name, new CryptoKeyOptions { Secret = $"secret:config:TestKeys:{name}", Usage = usage });
			}

			options.MaxInputBytes = maxInputBytes ?? options.MaxInputBytes;
		});
		new RecordingStepWorkerBuilder(services).AddCryptoSteps();
		_provider = services.BuildServiceProvider();
		Steps = _provider.GetRequiredService<ICryptoSteps>();
	}

	public ICryptoSteps Steps { get; }

	public static CancellationToken Token => TestContext.Current.CancellationToken;

	public void Dispose() => _provider.Dispose();
}
