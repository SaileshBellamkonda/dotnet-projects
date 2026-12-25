// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Features;
using GoldBull.Ssh.Protocol.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Adds session recording to a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshRecordingBuilderExtensions
{
	// The key of the selection among session recorders.
	private const string BUILT_IN = "built-in";

	/// <summary>Adds the built-in recorder. It records nothing until the settings turn it on.</summary>
	/// <remarks>
	/// The recorder is a singleton <see cref="SshSessionRecorder"/> of the container, registered as the session recorder
	/// with the audit pipeline of the server; it is keyed with the name of a named builder. The storage is checked when
	/// the host starts, and the start fails with an options validation error that names the directory when it cannot be
	/// written. A server records its shells and commands, not its subsystems; a client records nothing.
	/// </remarks>
	/// <param name="scope">The observability scope of the builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns>The same scope.</returns>
	/// <exception cref="ArgumentException">Thrown when the scope is <see langword="null"/> or the owner is blank.</exception>
	public static ISshObservabilityBuilder AddSessionRecording(this ISshObservabilityBuilder scope, string owner, Action<SshRecordingOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		IServiceCollection services = scope.Services;
		string? name = scope.Name;
		string optionsName = name ?? Options.DefaultName;
		OptionsBuilder<SshRecordingOptions> options = services.AddOptions<SshRecordingOptions>(optionsName).ValidateOnStart();

		if (configure is not null)
		{
			_ = options.Configure(configure);
		}

		services.TryAddEnumerable(ServiceDescriptor.Singleton<IValidateOptions<SshRecordingOptions>, SshRecordingStartupCheck>());
		services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, SshRecordingStorageCheck>());

		if (!services.Any(descriptor => descriptor.ImplementationInstance is SshRecordingRegistration added && added.OptionsName == optionsName))
		{
			_ = services.AddSingleton(new SshRecordingRegistration(optionsName));
		}

		SshSessionRecorder Make(IServiceProvider provider) => new(
			provider.GetRequiredService<IOptionsMonitor<SshRecordingOptions>>().Get(optionsName),
			provider.GetSshAuditRecorder(name),
			provider.GetService<TimeProvider>());

		if (name is null)
		{
			services.TryAddSingleton(Make);

			return scope.UseSessionRecorder(owner, BUILT_IN, static provider => provider.GetRequiredService<SshSessionRecorder>());
		}

		services.TryAddKeyedSingleton(name, (provider, _) => Make(provider));

		return scope.UseSessionRecorder(owner, BUILT_IN, provider => provider.GetRequiredKeyedService<SshSessionRecorder>(name));
	}
}
