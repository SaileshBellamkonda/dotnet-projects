// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core;

public sealed partial class CoreNetTillerServiceCollectionExtensionsTests
{
	#region Argument validation

	/// <summary>
	/// Verifies argument validation of the registration and builder extensions.
	/// </summary>
	[Fact]
	public void Extensions_WithInvalidArguments_Throw()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!).UseSshLikeProtocol());
		Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!, "NetTiller").UseSshLikeProtocol());
		Assert.Throws<ArgumentException>(() => services.AddNetTiller(" ").UseSshLikeProtocol());
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.ConfigureDrivers(null!, static _ => { }));
		Assert.Throws<ArgumentNullException>(() => builder.ConfigureDrivers(null!));
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseOutputParser<FakeParser>(null!));
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseCredentialProvider<StaticCredentialProvider>(null!));
	}

	#endregion

	#region Options validation

	/// <summary>
	/// Verifies that the validator is registered exactly once and rejects invalid options when they are first read.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithInvalidOptions_FailsWhenTheClientIsResolved()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(o => o.Port = 0).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<INetTillerClient>);

		// Assert
		Assert.Single(provider.GetServices<IValidateOptions<NetTillerOptions>>().OfType<NetTillerOptionsValidator>());
		Assert.Contains("Port", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a keyed domain names the key.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithKeyAndInvalidOptions_NamesTheKeyInTheFailure()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(o => o.MaxConcurrentSessionsPerDevice = 0, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab"));

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	#endregion

	#region Configuration binding

	/// <summary>
	/// Verifies that the section overload binds every kind of option of the core: scalars, time spans and the pattern list.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithSectionName_BindsTheOptionsFromConfiguration()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(
			("NetTiller:Host", HOST),
			("NetTiller:Port", "2222"),
			("NetTiller:DeviceType", "linux"),
			("NetTiller:Username", "netops"),
			("NetTiller:Password", "pw"),
			("NetTiller:ConnectionTimeout", "00:00:12"),
			("NetTiller:SessionCloseTimeout", "00:00:20"),
			("NetTiller:MaxConcurrentSessionsPerDevice", "3"),
			("NetTiller:SessionAcquireTimeout", "00:00:07"),
			("NetTiller:SecretLinePatterns:0", @"^\s*snmp-server community \S+")));
		services.AddNetTiller("NetTiller").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(HOST, options.Host);
		Assert.Equal(2222, options.Port);
		Assert.Equal("linux", options.DeviceType);
		Assert.Equal("netops", options.Username);
		Assert.Equal(TimeSpan.FromSeconds(12), options.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromSeconds(20), options.SessionCloseTimeout);
		Assert.Equal(3, options.MaxConcurrentSessionsPerDevice);
		Assert.Equal(TimeSpan.FromSeconds(7), options.SessionAcquireTimeout);
		Assert.Equal([@"^\s*snmp-server community \S+"], options.SecretLinePatterns);
	}

	/// <summary>
	/// Verifies that a keyed section registration binds into the named options and stays separate from the default ones.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithSectionNameAndKey_BindsTheNamedOptionsAndConnectsWithThem()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(
			("NetTiller:Username", "default-user"),
			("NetTiller:Password", "default-pw"),
			("NetTiller:DeviceType", "linux"),
			("NetTiller:Lab:Username", "lab-user"),
			("NetTiller:Lab:Password", "lab-pw"),
			("NetTiller:Lab:DeviceType", "linux"),
			("NetTiller:Lab:Port", "22")));
		services.AddNetTillerWithDefaultDrivers("NetTiller").UseSshLikeProtocol();
		services.AddNetTiller("NetTiller:Lab", "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);
		NetTillerOptions defaults = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal("lab-user", _farm.Factory.Connections[0].Username);
		Assert.Equal("lab-pw", _farm.Factory.Connections[0].Password);
		Assert.Equal("default-user", defaults.Username);
	}

	#endregion

	#region ValidateOnStart

	/// <summary>
	/// Verifies that the start-up validator can also be run directly, without any host.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithValidateOnStart_ExposesAStartupValidator()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(("NetTiller:Port", "0")));
		services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act & Assert
		IStartupValidator validator = provider.GetRequiredService<IStartupValidator>();
		Assert.Throws<OptionsValidationException>(validator.Validate);
	}

	/// <summary>
	/// Verifies that invalid options fail the start of a Generic Host when start-up validation is requested, listing every problem.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithValidateOnStartAndInvalidConfiguration_FailsHostStart()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Port", "0"),
			("NetTiller:MaxConcurrentSessionsPerDevice", "0")).Build();

		// Act
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));

		// Assert
		Assert.Equal(2, exception.Failures.Count());
	}

	/// <summary>
	/// Verifies that the keyed variant fails host start too, and names the key.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithKeyAndValidateOnStartAndInvalidConfiguration_FailsHostStartNamingTheKey()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller:Lab", "lab", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Lab:Port", "70000")).Build();

		// Act
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that valid options let the host start and stop.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithValidateOnStartAndValidConfiguration_StartsTheHost()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Port", "2222"),
			("NetTiller:HostKeyVerification", "AcceptAny")).Build();

		// Act
		await host.StartAsync(Ct);
		INetTillerClient client = host.Services.GetRequiredService<INetTillerClient>();
		await host.StopAsync(Ct);

		// Assert
		Assert.NotNull(client);
	}

	/// <summary>
	/// Verifies that without start-up validation the host starts and the error surfaces when the options are first used.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithoutValidateOnStart_StartsTheHostAndFailsOnFirstUse()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller").UseSshLikeProtocol(),
			("NetTiller:Port", "0")).Build();

		// Act
		await host.StartAsync(Ct);

		// Assert
		Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<INetTillerClient>);
		await host.StopAsync(Ct);
	}

	#endregion

	#region Configuration retrieval

	/// <summary>
	/// Verifies end to end that a snapshot is redacted according to the options of the credential domain of the client that read it: the default domain
	/// masks, and a keyed domain that turned redaction off returns the text as the device printed it, with the same hash.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_RedactsAccordingToTheOptionsOfTheClientsCredentialDomain()
	{
		// Arrange
		_farm.ConfigureLinux = static shell => shell.Outputs["cat /etc/app.conf"] = ["mode = fast", "monitoring-token abc123def"];
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(o =>
		{
			Domain("default-user")(o);
			o.SecretLinePatterns.Add(@"^monitoring-token\s+(?<secret>\S+)");
		}).UseSshLikeProtocol();
		services.AddNetTiller(
			o =>
			{
				Domain("lab-user")(o);
				o.RedactConfigSecrets = false;
				o.SecretLinePatterns.Add(@"^monitoring-token\s+(?<secret>\S+)");
			},
			"lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		DeviceTarget target = new(HOST);
		ConfigRetrievalOptions retrieval = new() { Command = "cat /etc/app.conf" };

		// Act
		ConfigSnapshot masked = await provider.GetRequiredService<INetTillerClient>().GetConfigAsync(target, ConfigSource.Running, retrieval, Ct);
		ConfigSnapshot raw = await provider.GetRequiredKeyedService<INetTillerClient>("lab").GetConfigAsync(target, ConfigSource.Running, retrieval, Ct);

		// Assert
		Assert.True(masked.IsRedacted);
		Assert.DoesNotContain("abc123def", masked.Text, StringComparison.Ordinal);
		Assert.Contains("mode = fast", masked.Text, StringComparison.Ordinal);
		Assert.False(raw.IsRedacted);
		Assert.Contains("monitoring-token abc123def", raw.Text, StringComparison.Ordinal);
		Assert.Equal(raw.Sha256, masked.Sha256);
	}

	#endregion
}
