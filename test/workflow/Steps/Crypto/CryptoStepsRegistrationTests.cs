// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Crypto;

/// <summary>Tests of <c>AddCryptoSteps</c>: keyed and unkeyed registration, the defaults and the validation when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CryptoStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddCryptoSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<ICryptoSteps>());
		Assert.Null(provider.GetKeyedService<ICryptoSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddCryptoSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<ICryptoSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<ICryptoSteps>());
	}

	[Fact]
	public void CryptoStepOptions_Defaults_AreTheDocumentedOnes()
	{
		CryptoStepOptions options = new();

		Assert.Empty(options.Keys);
		Assert.Equal(1_048_576, options.MaxInputBytes);
		Assert.Null(new CryptoKeyOptions().Usage);
		Assert.Empty(new CryptoKeyOptions().Secret);
	}

	[Fact]
	public void AddCryptoSteps_SecretReferenceKeys_PassTheStartCheck()
	{
		using ServiceProvider provider = Register(SERVICE_KEY, static options =>
			options.Keys.Add("Partner.hmac_1-a", new CryptoKeyOptions { Secret = "secret:env:PARTNER_KEY", Usage = CryptoKeyUsage.Mac }));

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Theory]
	[InlineData("key", "a literal value", CryptoKeyUsage.Mac)]
	[InlineData("key", "", CryptoKeyUsage.Mac)]
	[InlineData("key", "SECRET:env:KEY", CryptoKeyUsage.Mac)]
	[InlineData("key", "secret:env:KEY", null)]
	[InlineData("key", "secret:env:KEY", (CryptoKeyUsage)9)]
	[InlineData("", "secret:env:KEY", CryptoKeyUsage.Mac)]
	[InlineData("two words", "secret:env:KEY", CryptoKeyUsage.Mac)]
	public void AddCryptoSteps_UnusableKey_FailsAtStart(string name, string secret, CryptoKeyUsage? usage)
	{
		using ServiceProvider provider = Register(SERVICE_KEY, options => options.Keys.Add(name, new CryptoKeyOptions { Secret = secret, Usage = usage }));

		Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void AddCryptoSteps_UnusableLimit_FailsAtStart(int maxInputBytes)
	{
		using ServiceProvider provider = Register(SERVICE_KEY, options => options.MaxInputBytes = maxInputBytes);

		Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddCryptoSteps_WithoutTheSecretReader_FailsAtStart(string? serviceKey)
	{
		ServiceCollection services = [];
		new RecordingStepWorkerBuilder(services).AddCryptoSteps(serviceKey);
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnectionSecrets", failure.Message, StringComparison.Ordinal);
	}

	// The secret reader is added after the steps, which the start check accepts
	private static ServiceProvider Register(string? serviceKey, Action<CryptoStepOptions>? configure = null)
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		if (configure is not null)
		{
			services.Configure(serviceKey, configure);
		}

		new RecordingStepWorkerBuilder(services).AddCryptoSteps(serviceKey);
		services.AddConnectionSecrets();
		return services.BuildServiceProvider();
	}
}
