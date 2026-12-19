// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests exercise the experimental endpoint options

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="EndpointPoolOptions"/>: the defaults, the binding from the <c>Endpoints</c> subsection of the section of a credential domain, and the validation.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EndpointPoolOptionsTests
{
	private static ServiceProvider Build(string? serviceKey, params (string Key, string Value)[] values)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build());
		_ = services.AddNetTiller("NetTiller", serviceKey);
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
	}

	private static EndpointPoolOptions Read(ServiceProvider provider, string? serviceKey = null) =>
		provider.GetRequiredService<IOptionsMonitor<EndpointPoolOptions>>().Get(serviceKey ?? Options.DefaultName);

	/// <summary>
	/// Verifies the values when nothing is configured.
	/// </summary>
	[Fact]
	public void Options_WithoutConfiguration_HaveNoCapacityAndOneMinuteOfIdleTime()
	{
		// Arrange
		using ServiceProvider provider = Build(null, ("NetTiller:Host", "device.example.com"));

		// Act
		EndpointPoolOptions options = Read(provider);

		// Assert
		Assert.Empty(options.Capacity);
		Assert.Equal(TimeSpan.FromMinutes(1), options.PoolIdleTimeout);
	}

	/// <summary>
	/// Verifies that each credential domain reads the subsection of its own section, and that the names of the protocols compare ignoring case.
	/// </summary>
	/// <param name="serviceKey">The key of the domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("lab")]
	public void Options_AreBoundFromTheEndpointsSubsection(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Build(serviceKey, ("NetTiller:Endpoints:Capacity:echo", "4"), ("NetTiller:Endpoints:PoolIdleTimeout", "00:00:45"));

		// Act
		EndpointPoolOptions options = Read(provider, serviceKey);

		// Assert
		Assert.Equal(4, options.Capacity["ECHO"]);
		Assert.Equal(TimeSpan.FromSeconds(45), options.PoolIdleTimeout);
	}

	/// <summary>
	/// Verifies that the options are validated, with the name of a keyed domain in front of each message.
	/// </summary>
	[Fact]
	public void Options_WithBadValues_FailTheValidation()
	{
		// Arrange
		using ServiceProvider provider = Build("lab", ("NetTiller:Endpoints:Capacity:echo", "0"), ("NetTiller:Endpoints:PoolIdleTimeout", "00:00:00"));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => Read(provider, "lab"));

		// Assert
		Assert.Equal(
			["[lab] Endpoints:Capacity['echo'] must be at least 1.", "[lab] Endpoints:PoolIdleTimeout must be from one second to 24 hours."],
			failure.Failures);
	}

	/// <summary>
	/// Verifies that a capacity must name a protocol and be at least one.
	/// </summary>
	/// <param name="protocol">The key of the entry.</param>
	/// <param name="capacity">The capacity of the entry.</param>
	/// <param name="valid">Whether the entry is accepted.</param>
	[Theory]
	[InlineData("echo", 1, true)]
	[InlineData("Echo-2", 8, true)]
	[InlineData("echo", 0, false)]
	[InlineData("echo_1", 1, false)]
	[InlineData(" ", 1, false)]
	public void Validate_WithCapacities_AcceptsNamedPositiveOnes(string protocol, int capacity, bool valid)
	{
		// Arrange
		EndpointPoolOptions options = new();
		options.Capacity[protocol] = capacity;

		// Act
		ValidateOptionsResult result = new EndpointPoolOptionsValidator().Validate(null, options);

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.StartsWith("Endpoints:Capacity", Assert.Single(result.Failures!), StringComparison.Ordinal);
		}
	}

	/// <summary>
	/// Verifies the range of the idle time, which is that of the session pool.
	/// </summary>
	/// <param name="milliseconds">The value.</param>
	/// <param name="valid">Whether it is accepted.</param>
	[Theory]
	[InlineData(999, false)]
	[InlineData(1000, true)]
	[InlineData(86_400_000, true)]
	[InlineData(86_400_001, false)]
	public void Validate_WithIdleTimes_AcceptsOneSecondToOneDay(long milliseconds, bool valid)
	{
		// Act
		ValidateOptionsResult result = new EndpointPoolOptionsValidator().Validate(Options.DefaultName, new EndpointPoolOptions { PoolIdleTimeout = TimeSpan.FromMilliseconds(milliseconds) });

		// Assert
		Assert.Equal(valid, result.Succeeded);
		if (!valid)
		{
			Assert.StartsWith("Endpoints:PoolIdleTimeout", Assert.Single(result.Failures!), StringComparison.Ordinal);
		}
	}
}
