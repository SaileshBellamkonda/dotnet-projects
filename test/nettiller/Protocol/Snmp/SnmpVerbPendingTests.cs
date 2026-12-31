// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>
/// The options behaviour of the verbs, not delivered yet.
/// </summary>
[Trait("Category", "Pending")]
public sealed class SnmpVerbPendingTests
{
	private static SnmpOptions OptionsOf(ServiceProvider provider) => provider.GetRequiredService<IOptionsMonitor<SnmpOptions>>().CurrentValue;

	[Fact]
	public void UseSnmpProtocol_WithACallback_ConfiguresTheOptions()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().UseSnmpProtocol(static options => options.Retries = 4);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(4, OptionsOf(provider).Retries);
	}

	[Fact]
	public void UseSnmpProtocol_WithASection_BindsTheOptions()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection([new("NetTiller:Snmp:Retries", "4")]).Build());

		_ = services.AddNetTiller().UseSnmpProtocol("NetTiller:Snmp");

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(4, OptionsOf(provider).Retries);
	}

	[Fact]
	public void UpdateSnmpProtocol_ChangesTheOptionsOfTheRegisteredProtocol()
	{
		ServiceCollection services = new();

		_ = services.AddNetTiller().UseSnmpProtocol().UpdateSnmpProtocol(static options => options.Retries = 4);

		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Equal(4, OptionsOf(provider).Retries);
	}
}
