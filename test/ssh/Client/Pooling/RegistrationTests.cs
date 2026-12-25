// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Adding clients, their pools and their session clients to a container.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class RegistrationTests
{
	private const string OWNER = "Contoso.Ssh.Tests";

	[Fact]
	[Trait("Case", "TC-CLIENT-031")]
	public async Task AddingTheClientTwice_RegistersItOnce()
	{
		ServiceCollection services = new();
		services.AddSshClient();
		int registrations = services.Count;

		services.AddSshClient();

		Assert.Equal(registrations, services.Count);
		await using ServiceProvider provider = services.BuildServiceProvider();
		Assert.NotNull(provider.GetRequiredService<ISshClient>());
		Assert.NotNull(provider.GetRequiredService<ISshConnectionPool>());
		Assert.NotNull(provider.GetRequiredService<ISshSessionClient>());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-032")]
	public async Task NamedClients_HaveClientsAndPoolsOfTheirOwn()
	{
		ServiceCollection services = new();
		services.AddSshClient("first");
		services.AddSshClient("second");

		await using ServiceProvider provider = services.BuildServiceProvider();

		Assert.NotSame(provider.GetRequiredKeyedService<ISshClient>("first"), provider.GetRequiredKeyedService<ISshClient>("second"));
		Assert.NotSame(provider.GetRequiredKeyedService<ISshConnectionPool>("first"), provider.GetRequiredKeyedService<ISshConnectionPool>("second"));
		Assert.NotSame(provider.GetRequiredKeyedService<ISshSessionClient>("first"), provider.GetRequiredKeyedService<ISshSessionClient>("second"));
		Assert.Null(provider.GetService<ISshClient>());
	}

	[Theory]
	[InlineData("pool")]
	[InlineData("keepalive")]
	[InlineData("reconnect")]
	[InlineData("authentication")]
	[Trait("Case", "TC-CLIENT-033")]
	public async Task SettingsOutOfRange_AreRefused(string settings)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();

		_ = settings switch
		{
			"pool" => builder.UpdatePoolOptions(OWNER, static options => options.MaximumLeasesPerConnection = 0),
			"keepalive" => builder.UpdateKeepaliveOptions(OWNER, static options => options.Interval = TimeSpan.FromSeconds(-1)),
			"authentication" => builder.UpdateAuthenticationOptions(OWNER, static options => options.MaximumPrompts = -1),
			_ => builder.UpdateReconnectOptions(OWNER, static options => options.FirstDelay = TimeSpan.FromSeconds(-1)),
		};

		await using ServiceProvider provider = services.BuildServiceProvider();
		// A host runs this check when it starts.
		Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		if (settings != "authentication")
		{
			Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<ISshConnectionPool>());
		}
	}
}
