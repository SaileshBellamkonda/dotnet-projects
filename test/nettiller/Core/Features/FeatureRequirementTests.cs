// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="FeatureRequirementExtensions.RequireFeature"/>: a package states which feature it needs, and the options of NetTiller fail to validate, with fixed text, while the feature is missing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FeatureRequirementTests
{
	private const string REQUIRED_SSH_FEATURE_MESSAGE = "The NetTiller feature 'ssh' of the seam 'session-protocol' is required and is not registered. Call the verb of the package that supplies it, or remove the package that requires it.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static OptionsValidationException FirstUseFails(ServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
	}

	#region The helper

	/// <summary>
	/// Verifies that the helper returns the builder it was called on, so it chains, and that it is a requirement and not a feature: it records nothing in the history.
	/// </summary>
	[Fact]
	public void RequireFeature_ReturnsTheBuilder_AndRecordsNoFeature()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		INetTillerBuilder returned = builder.RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");

		// Assert
		Assert.Same(builder, returned);
		Assert.Empty(FeatureLog.For(services).History);
		Assert.Empty(FeatureLog.For(services).Findings);
	}

	/// <summary>
	/// Verifies that a seam or key outside the name grammar is refused when the requirement is made, with fixed text that does not repeat the value, and that the arguments are checked.
	/// </summary>
	[Fact]
	public void RequireFeature_WithBadArguments_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act
		ArgumentException seam = Assert.Throws<ArgumentException>(() => builder.RequireFeature("bad seam!", "ssh"));
		ArgumentException key = Assert.Throws<ArgumentException>(() => builder.RequireFeature(FeatureSeams.SESSION_PROTOCOL, "bad key!"));

		// Assert
		Assert.Equal(("seam", "key"), (seam.ParamName, key.ParamName));
		Assert.DoesNotContain("bad", seam.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("bad", key.Message, StringComparison.Ordinal);
		_ = Assert.Throws<ArgumentNullException>(static () => FeatureRequirementExtensions.RequireFeature(null!, FeatureSeams.SESSION_PROTOCOL, "ssh"));
		_ = Assert.Throws<ArgumentNullException>(() => builder.RequireFeature(null!, "ssh"));
		_ = Assert.Throws<ArgumentNullException>(() => builder.RequireFeature(FeatureSeams.SESSION_PROTOCOL, null!));
	}

	#endregion

	#region Validation of the options

	/// <summary>
	/// Verifies that a missing feature fails the validation of the options with the fixed text, which names the seam and the key and nothing else.
	/// </summary>
	[Fact]
	public void Validation_WhenTheFeatureIsMissing_FailsWithTheFixedText()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");

		// Act
		OptionsValidationException failure = FirstUseFails(services);

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the message is built by one function of the validator and holds the seam and the key as given.
	/// </summary>
	[Fact]
	public void MissingFeatureMessage_NamesTheSeamAndTheKey()
	{
		// Act
		string message = FeatureRequirementValidator.MissingFeatureMessage("session-protocol", "ssh");

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, message);
	}

	/// <summary>
	/// Verifies that a feature that is present passes the validation.
	/// </summary>
	[Fact]
	public void Validation_WhenTheFeatureIsPresent_Passes()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().UseAcmeProtocol("ssh").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.NotNull(options);
	}

	/// <summary>
	/// Verifies that the order does not matter: a package states its requirement before the host selects the feature, which is how a satellite package works.
	/// </summary>
	[Fact]
	public void Validation_WhenTheFeatureIsRecordedAfterTheRequirement_Passes()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
		_ = builder.UseAcmeProtocol("ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.NotNull(options);
	}

	/// <summary>
	/// Verifies that a feature that was removed again does not satisfy the requirement, and that a feature of another item does not either.
	/// </summary>
	[Fact]
	public void Validation_WhenTheFeatureWasRemovedOrAnotherWasSelected_Fails()
	{
		// Arrange
		ServiceCollection removed = new();
		INetTillerBuilder removedBuilder = removed.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.DRIVER, "linux");
		_ = removedBuilder.RecordFeature(FeatureSeams.DRIVER, "linux", FeatureAction.Added, FeatureScope.Container, AcmeFeatureVerbs.OWNER);
		_ = removedBuilder.RecordFeature(FeatureSeams.DRIVER, "linux", FeatureAction.Removed, FeatureScope.Container, AcmeFeatureVerbs.OWNER);
		ServiceCollection replaced = new();
		_ = replaced.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh").UseAcmeProtocol("ssh").UseAcmeProtocol("telnet");

		// Act
		OptionsValidationException removedFailure = FirstUseFails(removed);
		OptionsValidationException replacedFailure = FirstUseFails(replaced);

		// Assert
		Assert.Equal(FeatureRequirementValidator.MissingFeatureMessage("driver", "linux"), Assert.Single(removedFailure.Failures));
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(replacedFailure.Failures));
	}

	/// <summary>
	/// Verifies that the requirement belongs to the credential domain of the builder: a protocol selected in another domain does not satisfy it, while a container-scope feature does.
	/// </summary>
	[Fact]
	public void Validation_IsPerCredentialDomain_ForDomainScopeFeatures_AndAnyDomainForContainerScope()
	{
		// Arrange
		ServiceCollection otherDomain = new();
		_ = otherDomain.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
		_ = otherDomain.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").UseAcmeProtocol("ssh");
		ServiceCollection container = new();
		_ = container.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RequireFeature(FeatureSeams.LEASE_COORDINATOR, AcmeFeatureVerbs.LEASES_KEY);
		_ = container.AddNetTillerWithoutDefaultRecords().UseAcmeLeases();
		ServiceCollection sameDomain = new();
		_ = sameDomain.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh").UseAcmeProtocol("ssh");

		// Act
		OptionsValidationException failure = FirstUseFails(otherDomain);

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
		using ServiceProvider containerProvider = container.BuildServiceProvider();
		using ServiceProvider sameProvider = sameDomain.BuildServiceProvider();
		Assert.NotNull(containerProvider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.NotNull(sameProvider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));
	}

	/// <summary>
	/// Verifies that the problems belong to the container: the options of every credential domain report all of them, the default and the named instance alike.
	/// </summary>
	[Fact]
	public void Validation_ReportsEveryRequirementOfTheContainer_ToEveryCredentialDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
		_ = services.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.DRIVER, "linux");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException unnamed = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		OptionsValidationException named = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));

		// Assert
		string[] expected = [REQUIRED_SSH_FEATURE_MESSAGE, FeatureRequirementValidator.MissingFeatureMessage("driver", "linux")];
		Assert.Equal(expected, unnamed.Failures);
		Assert.Equal(expected, named.Failures);
	}

	/// <summary>
	/// Verifies that the same requirement made twice, with the case of the names changed, is reported once.
	/// </summary>
	[Fact]
	public void Validation_RepeatedRequirement_IsReportedOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords()
			.RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh")
			.RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh")
			.RequireFeature("SESSION-PROTOCOL", "SSH");

		// Act
		OptionsValidationException failure = FirstUseFails(services);

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the validator is registered once however many requirements and credential domains there are.
	/// </summary>
	[Fact]
	public void RequireFeature_RegistersTheValidatorOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh").RequireFeature(FeatureSeams.DRIVER, "linux");
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").RequireFeature(FeatureSeams.DRIVER, "linux");

		// Assert
		Assert.Single(services, static descriptor => descriptor.ImplementationType == typeof(FeatureRequirementValidator));
	}

	#endregion

	#region Start of the host

	/// <summary>
	/// Verifies that a host that validates on start fails to start while the feature is missing, with the fixed text.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithAMissingFeature_FailsTheStartOfTheHost()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Host"] = "device.example.com" }).Build();
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				_ = services.AddNetTillerWithoutDefaultRecords("NetTiller", validateOptionsOnStart: true).RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that stating a requirement is enough to fail the start of a host: the host did not ask for start-up validation of the options, and the default overloads do not either.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RequireFeature_WithAMissingFeature_FailsTheStartOfTheHost_WithoutValidateOptionsOnStart()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Host"] = "device.example.com" }).Build();
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				_ = services.AddNetTillerWithoutDefaultRecords("NetTiller").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh");
			})
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the programmatic overload, which has no switch for start-up validation, fails the start of a host for a missing feature too.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RequireFeature_OnTheProgrammaticOverload_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => _ = services.AddNetTillerWithoutDefaultRecords(static options => options.Host = "device.example.com").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh"))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a requirement stated on the builder of a keyed credential domain fails the start of a host that has no default registration.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RequireFeature_OnAKeyedBuilder_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => _ = services.AddNetTillerWithoutDefaultRecords(static options => options.Host = "device.example.com", serviceKey: "lab").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh"))
			.Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal(REQUIRED_SSH_FEATURE_MESSAGE, Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a host that did not ask for start-up validation starts when the required feature is present.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task RequireFeature_WithThePresentFeature_StartsTheHost_WithoutValidateOptionsOnStart()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices(static (context, services) => _ = services.AddNetTillerWithoutDefaultRecords(static options => options.Host = "device.example.com").RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh").UseAcmeProtocol("ssh"))
			.Build();

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		Assert.True(host.Services.GetRequiredService<FeatureCatalog>().Has(FeatureSeams.SESSION_PROTOCOL, "ssh"));
	}

	/// <summary>
	/// Verifies that the same host starts when the feature is present.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithThePresentFeature_StartsTheHost()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Host"] = "device.example.com" }).Build();
		using IHost host = Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				_ = services.AddNetTillerWithoutDefaultRecords("NetTiller", validateOptionsOnStart: true).RequireFeature(FeatureSeams.SESSION_PROTOCOL, "ssh").UseAcmeProtocol("ssh");
			})
			.Build();

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		Assert.NotNull(host.Services.GetRequiredService<FeatureCatalog>());
	}

	#endregion
}
