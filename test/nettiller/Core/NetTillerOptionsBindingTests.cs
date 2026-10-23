// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests that the session pool and the session log directory can be set from configuration, like every other option, and that the validator judges them there; and that the configuration keys of the connect retry options, which
/// left the core, are ignored without a failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsBindingTests
{
	private static ServiceProvider Build(params (string Key, string Value)[] values)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>($"NetTiller:{v.Key}", v.Value))).Build());
		_ = services.AddNetTiller("NetTiller");
		return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
	}

	/// <summary>
	/// Verifies that every member of the pool options and the session log directory is bound from its configuration section.
	/// </summary>
	[Fact]
	public void AddNetTiller_FromConfiguration_BindsThePoolAndSessionLogOptions()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nettiller-binding-logs");
		using ServiceProvider provider = Build(
			("SessionPoolEnabled", "true"),
			("SessionPoolMaxIdleSessions", "3"),
			("SessionPoolIdleTimeout", "00:00:30"),
			("SessionPoolMaxLifetime", "00:10:00"),
			("SessionLogDirectory", directory));

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.True(options.SessionPoolEnabled);
		Assert.Equal(3, options.SessionPoolMaxIdleSessions);
		Assert.Equal(TimeSpan.FromSeconds(30), options.SessionPoolIdleTimeout);
		Assert.Equal(TimeSpan.FromMinutes(10), options.SessionPoolMaxLifetime);
		Assert.Equal(directory, options.SessionLogDirectory);
	}

	/// <summary>
	/// Verifies that options that are not set keep the defaults that switch everything off.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutTheSections_KeepsTheDefaults()
	{
		// Arrange
		using ServiceProvider provider = Build(("Host", "device.example.com"));

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.False(options.SessionPoolEnabled);
		Assert.Null(options.SessionLogDirectory);
	}

	/// <summary>
	/// Verifies that the validator judges the bound values: a bad pool value is reported with its member, and a relative session log directory is refused.
	/// </summary>
	[Fact]
	public void AddNetTiller_FromConfiguration_ReportsEveryProblemOfTheNewOptions()
	{
		// Arrange
		using ServiceProvider provider = Build(("SessionPoolMaxIdleSessions", "0"), ("SessionLogDirectory", "relative/logs"));

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(2, failure.Failures.Count());
		Assert.Contains(failure.Failures, static message => message.StartsWith("SessionPoolMaxIdleSessions ", StringComparison.Ordinal));
		Assert.Contains(failure.Failures, static message => message.StartsWith("SessionLogDirectory", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the configuration keys of the connect retry options, which moved to the resilience package, are a silent no-op in the core: binding values that would have been invalid, or valid, neither fails the
	/// validation of the options nor changes any other option, and the credential domain keeps the policy of one attempt.
	/// </summary>
	[Fact]
	public void AddNetTiller_FromConfiguration_IgnoresTheRetiredConnectRetryKeys()
	{
		// Arrange
		using ServiceProvider retired = Build(
			("Host", "device.example.com"),
			("ConnectRetryMaxAttempts", "99"),
			("ConnectRetryInitialDelay", "-00:00:01"),
			("ConnectRetryMaxDelay", "01:00:00"),
			("ConnectRetryJitterPercent", "200"));
		using ServiceProvider plain = Build(("Host", "device.example.com"));

		// Act
		NetTillerOptions withKeys = retired.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions withoutKeys = plain.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal("device.example.com", withKeys.Host);
		Assert.Equal(withoutKeys.SessionPoolEnabled, withKeys.SessionPoolEnabled);
		Assert.Equal(withoutKeys.ConnectionTimeout, withKeys.ConnectionTimeout);
		Assert.Equal(1, retired.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
		Assert.Equal(1, plain.GetRequiredService<IConnectRetryPolicy>().MaxAttempts);
	}

	/// <summary>
	/// Verifies that the time bound of the calls to gates and guards is bound from its configuration key, is off when the key is absent, and that a zero value is reported with its member.
	/// </summary>
	[Fact]
	public void AddNetTiller_FromConfiguration_BindsTheGovernanceCallTimeout_AndJudgesIt()
	{
		// Arrange
		using ServiceProvider bound = Build(("GovernanceCallTimeout", "00:00:05"));
		using ServiceProvider unset = Build(("Host", "device.example.com"));
		using ServiceProvider zero = Build(("GovernanceCallTimeout", "00:00:00"));

		// Act
		TimeSpan? configured = bound.GetRequiredService<IOptions<NetTillerOptions>>().Value.GovernanceCallTimeout;
		TimeSpan? absent = unset.GetRequiredService<IOptions<NetTillerOptions>>().Value.GovernanceCallTimeout;
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => zero.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(5), configured);
		Assert.Null(absent);
		Assert.StartsWith("GovernanceCallTimeout must be at least one millisecond", Assert.Single(failure.Failures), StringComparison.Ordinal);
	}
}
