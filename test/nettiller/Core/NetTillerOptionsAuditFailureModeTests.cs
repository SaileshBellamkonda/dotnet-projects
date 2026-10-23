// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="NetTillerOptions.AuditFailureMode"/>: its default, the rule of <see cref="NetTillerOptionsValidator"/> for it, the rule that a domain that fails closed needs an audit sink, and its binding from configuration.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerOptionsAuditFailureModeTests
{
	private static readonly NetTillerOptionsValidator _validator = new();

	private static ValidateOptionsResult Validate(Action<NetTillerOptions>? configure = null, string? name = null)
	{
		// The baseline is valid without addressing any device.
		NetTillerOptions options = new();
		configure?.Invoke(options);
		return _validator.Validate(name, options);
	}

	private static string[] FailuresOf(ValidateOptionsResult result) => [.. result.Failures ?? []];

	/// <summary>
	/// Verifies that the audit fails open unless the option says otherwise, and that both defined modes are accepted.
	/// </summary>
	[Fact]
	public void Validate_WithTheDefinedModes_Succeeds()
	{
		// Act & Assert
		Assert.Equal(AuditFailureMode.FailOpen, new NetTillerOptions().AuditFailureMode);
		Assert.True(Validate().Succeeded);
		Assert.True(Validate(o => o.AuditFailureMode = AuditFailureMode.FailOpen).Succeeded);
		Assert.True(Validate(o => o.AuditFailureMode = AuditFailureMode.FailClosed).Succeeded);
	}

	/// <summary>
	/// Verifies that a value outside the enumeration is rejected and named in the failure, prefixed with a keyed domain: a mode that is neither open nor closed must not be read as one of them.
	/// </summary>
	/// <param name="value">The undefined value.</param>
	[Theory]
	[InlineData(2)]
	[InlineData(-1)]
	[InlineData(99)]
	public void Validate_WithAnUndefinedMode_Fails(int value)
	{
		// Act
		ValidateOptionsResult unkeyed = Validate(o => o.AuditFailureMode = (AuditFailureMode)value);
		ValidateOptionsResult keyed = Validate(o => o.AuditFailureMode = (AuditFailureMode)value, "lab");

		// Assert
		Assert.True(unkeyed.Failed);
		Assert.Equal("AuditFailureMode must be FailOpen or FailClosed.", Assert.Single(FailuresOf(unkeyed)));
		Assert.Equal("[lab] AuditFailureMode must be FailOpen or FailClosed.", Assert.Single(FailuresOf(keyed)));
	}

	/// <summary>
	/// Verifies that a domain that fails closed is refused when the container has no audit sink: the mode would otherwise do nothing, and every operation would run unaudited with no signal. The failure is the validation
	/// failure of the options, so a host that validates on start does not start, and names the mode and the way out without quoting anything of the host.
	/// </summary>
	[Fact]
	public void FailClosed_WithoutAnAuditSink_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.AuditFailureMode = AuditFailureMode.FailClosed);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		string message = Assert.Single(failure.Failures);
		Assert.Contains("AuditFailureMode", message, StringComparison.Ordinal);
		Assert.Contains("FailClosed", message, StringComparison.Ordinal);
		Assert.Contains("audit sink", message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a keyed domain that fails closed without a sink is prefixed with the domain, as every other failure of the options is.
	/// </summary>
	[Fact]
	public void FailClosed_WithoutAnAuditSink_ForAKeyedDomain_NamesTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.AuditFailureMode = AuditFailureMode.FailClosed, "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a domain that fails closed with a sink registered, and a domain that fails open with none, are valid: only the combination that does nothing is refused.
	/// </summary>
	/// <param name="mode">The mode of the domain.</param>
	/// <param name="withSink">Whether an audit sink is registered.</param>
	[Theory]
	[InlineData(AuditFailureMode.FailClosed, true)]
	[InlineData(AuditFailureMode.FailOpen, true)]
	[InlineData(AuditFailureMode.FailOpen, false)]
	public void TheAuditMode_WithAMatchingSetup_IsValid(AuditFailureMode mode, bool withSink)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(options => options.AuditFailureMode = mode);
		if (withSink)
		{
			_ = builder.ConfigureGovernance(static governance => governance.AddAuditSink(new RecordingAuditSink()));
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(mode, options.AuditFailureMode);
	}

	/// <summary>
	/// Verifies that the check does not construct the sinks: a sink that reads the options in its constructor (as a sink of a host can) is no obstacle to the validation of those very options.
	/// </summary>
	[Fact]
	public void FailClosed_WithASinkThatReadsTheOptions_DoesNotLoopWhenTheOptionsAreValidated()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services
			.AddNetTillerWithDefaultDrivers(static options => options.AuditFailureMode = AuditFailureMode.FailClosed)
			.ConfigureGovernance(static governance => governance.AddAuditSink<OptionsReadingSink>());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(AuditFailureMode.FailClosed, options.AuditFailureMode);
	}

	/// <summary>An audit sink whose constructor reads the options of NetTiller.</summary>
	/// <param name="options">The options.</param>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class OptionsReadingSink(IOptions<NetTillerOptions> options) : RecordingAuditSink
	{
		/// <summary>Gets the mode that the sink read when it was created.</summary>
		public AuditFailureMode Mode { get; } = options.Value.AuditFailureMode;
	}

	/// <summary>
	/// Verifies that the mode binds from configuration by the name of its member, and keeps the default for a key that is not set.
	/// </summary>
	[Fact]
	public void AuditFailureMode_BindsFromConfiguration()
	{
		// Arrange
		ServiceCollection bound = new();
		_ = bound.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:AuditFailureMode"] = "FailClosed" }).Build());
		_ = bound.AddNetTiller("NetTiller").ConfigureGovernance(static governance => governance.AddAuditSink(new RecordingAuditSink()));
		ServiceCollection unbound = new();
		_ = unbound.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Port"] = "2222" }).Build());
		_ = unbound.AddNetTiller("NetTiller");
		using ServiceProvider boundProvider = bound.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
		using ServiceProvider unboundProvider = unbound.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

		// Act
		NetTillerOptions fromKey = boundProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions fromDefault = unboundProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(AuditFailureMode.FailClosed, fromKey.AuditFailureMode);
		Assert.Equal(AuditFailureMode.FailOpen, fromDefault.AuditFailureMode);
	}
}
