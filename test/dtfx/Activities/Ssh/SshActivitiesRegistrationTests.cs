// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DTFx.Activities.Ssh.Internal;

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Tests of <see cref="DTFxActivitiesSshDurableTaskWorkerBuilderExtensions.AddSshActivities(IDurableTaskWorkerBuilder, string?)"/>:
/// which activities it registers under which names, and which service each registration resolves.
/// </summary>
/// <remarks>
/// The activities themselves run against a live SSH server and are not run here: this project reaches no socket.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshActivitiesRegistrationTests
{
	private const string SERVICE_KEY = "jumpbox";

	private static readonly string[] _names =
	[
		"Sftp/Download",
		"Sftp/Upload",
		"Ssh/ExecuteCommand",
		"Ssh/ExecuteScript",
		"Ssh/TestConnection",
	];

	/// <summary>
	/// Verifies that the five activities of both interfaces are registered under their own names without a service key, all at version V1, and that the builder is returned for chaining.
	/// </summary>
	[Fact]
	public void AddSshActivities_WithoutAServiceKey_RegistersTheFiveActivitiesUnderTheirNames()
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		IDurableTaskWorkerBuilder returned = builder.AddSshActivities();

		// Assert
		Assert.Same(builder, returned);
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(_names, actual);
		Assert.All(builder.Activities, static a => Assert.Equal("V1", a.Version));
	}

	/// <summary>
	/// Verifies that a service key prefixes every activity name, so several credential domains can be registered side by side.
	/// </summary>
	[Fact]
	public void AddSshActivities_WithAServiceKey_PrefixesEveryActivityName()
	{
		// Arrange
		RecordingWorkerBuilder builder = new(new ServiceCollection());

		// Act
		builder.AddSshActivities(SERVICE_KEY);

		// Assert
		string[] expected = [.. _names.Select(static name => $"{SERVICE_KEY}/{name}")];
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies that a blank service key is treated as no service key.
	/// </summary>
	/// <param name="serviceKey">The blank service key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddSshActivities_WithABlankServiceKey_RegistersLikeNoServiceKey(string serviceKey)
	{
		// Arrange
		ServiceCollection services = [];
		RecordingWorkerBuilder builder = new(services);

		// Act
		builder.AddSshActivities(serviceKey);

		// Assert
		string[] actual = [.. builder.Activities.Select(static a => a.Name).Order(StringComparer.Ordinal)];
		Assert.Equal(_names, actual);
		Assert.Contains(services, static d => d.ServiceType == typeof(ISshActivities) && d.ServiceKey is null);
		Assert.Contains(services, static d => d.ServiceType == typeof(ISftpActivities) && d.ServiceKey is null);
	}

	/// <summary>
	/// Verifies that a null builder is rejected.
	/// </summary>
	[Fact]
	public void AddSshActivities_WithANullBuilder_ThrowsArgumentNullException()
	{
		// Arrange
		IDurableTaskWorkerBuilder builder = null!;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => builder.AddSshActivities());

		// Assert
		Assert.Equal("builder", exception.ParamName);
	}

	/// <summary>
	/// Verifies that without a service key both interfaces are unkeyed transient services built from the default options.
	/// </summary>
	[Fact]
	public void AddSshActivities_WithoutAServiceKey_RegistersUnkeyedTransientServices()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddOptions<SshOptions>().Configure(static options => options.Host = "ssh.example.test");
		new RecordingWorkerBuilder(services).AddSshActivities();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISshActivities ssh = provider.GetRequiredService<ISshActivities>();
		ISftpActivities sftp = provider.GetRequiredService<ISftpActivities>();

		// Assert
		Assert.IsType<SshActivities>(ssh);
		Assert.IsType<SftpActivities>(sftp);
		Assert.NotSame(ssh, provider.GetRequiredService<ISshActivities>());
		Assert.Null(provider.GetKeyedService<ISshActivities>(SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that with a service key both interfaces are keyed transient services and no unkeyed one is registered.
	/// </summary>
	[Fact]
	public void AddSshActivities_WithAServiceKey_RegistersKeyedTransientServicesOnly()
	{
		// Arrange
		ServiceCollection services = [];
		services.AddOptions<SshOptions>(SERVICE_KEY).Configure(static options => options.Host = "ssh.example.test");
		new RecordingWorkerBuilder(services).AddSshActivities(SERVICE_KEY);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ISshActivities ssh = provider.GetRequiredKeyedService<ISshActivities>(SERVICE_KEY);
		ISftpActivities sftp = provider.GetRequiredKeyedService<ISftpActivities>(SERVICE_KEY);

		// Assert
		Assert.IsType<SshActivities>(ssh);
		Assert.IsType<SftpActivities>(sftp);
		Assert.NotSame(ssh, provider.GetRequiredKeyedService<ISshActivities>(SERVICE_KEY));
		Assert.Null(provider.GetService<ISshActivities>());
		Assert.Null(provider.GetService<ISftpActivities>());
	}

	/// <summary>
	/// Verifies which options instance the services read: the default one without a service key, the one of the key with it.
	/// </summary>
	/// <param name="serviceKey">The service key of the registration, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddSshActivities_ReadsTheOptionsOfItsOwnRegistration(string? serviceKey)
	{
		// Arrange: reading the other instance fails
		ServiceCollection services = [];
		string otherName = serviceKey is null ? SERVICE_KEY : Microsoft.Extensions.Options.Options.DefaultName;
		services.AddOptions<SshOptions>(otherName).Validate(static _ => false);
		new RecordingWorkerBuilder(services).AddSshActivities(serviceKey);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.NotNull(provider.GetRequiredKeyedService<ISshActivities>(serviceKey));
		Assert.NotNull(provider.GetRequiredKeyedService<ISftpActivities>(serviceKey));
	}
}
