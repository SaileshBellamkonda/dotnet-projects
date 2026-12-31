// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Sftp.Client.Middleware;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The verb that adds the SFTP client to a client.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshSftpClientBuilderExtensions
{
	private const string CLIENT_KEY = "sftp";

	/// <summary>Adds <see cref="ISshSftpClientFactory"/> with the settings given.</summary>
	/// <param name="scope">The scope.</param>
	/// <param name="owner">The package that adds it.</param>
	/// <param name="configure">Changes the settings; file transfer stays off unless it is enabled here.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope or the owner is <see langword="null"/>, or the owner is blank.</exception>
	public static ISshChannelsBuilder AddSftpClient(this ISshChannelsBuilder scope, string owner, Action<SshSftpClientOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string optionsName = scope.Name ?? Options.DefaultName;
		OptionsBuilder<SshSftpClientOptions> options = scope.Services.AddOptions<SshSftpClientOptions>(optionsName);

		if (SshFeatureOperations.Add(scope, owner, SshSftpFeatureSeams.CLIENT_OPTIONS, CLIENT_KEY, SshFeatureScope.Builder))
		{
			SshSftpClientFactory Create(IServiceProvider provider) => new(
				provider.GetRequiredService<IOptionsMonitor<SshSftpClientOptions>>().Get(optionsName),
				provider.GetService<TimeProvider>());

			if (scope.Name is null)
			{
				scope.Services.TryAddSingleton<ISshSftpClientFactory>(Create);
			}
			else
			{
				scope.Services.TryAddKeyedSingleton<ISshSftpClientFactory>(scope.Name, (provider, _) => Create(provider));
			}
		}

		if (scope.Role == SshBuilderRole.Client)
		{
			_ = new ClientBuilder(scope.Services, scope.Name).AddMiddlewareContext<SshSftpClientMiddlewareContext>();
		}

		if (configure is not null)
		{
			options.Configure(configure);
		}

		return scope;
	}

	// The client of the scope, for the verbs that take a client.
	private sealed record ClientBuilder(IServiceCollection Services, string? Name) : ISshClientBuilder;
}
