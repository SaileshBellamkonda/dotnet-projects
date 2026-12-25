// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Recording;

/// <summary>One builder that session recording was added to.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed record SshRecordingRegistration(string OptionsName);

/// <summary>Fails the start when recording is turned on with settings that cannot work.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshRecordingStartupCheck : IValidateOptions<SshRecordingOptions>
{
	public ValidateOptionsResult Validate(string? name, SshRecordingOptions options)
	{
		if (!options.Enabled)
		{
			return ValidateOptionsResult.Success;
		}

		List<string> failures = options.Problems();

		return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
	}
}

/// <summary>Checks, before anything starts, that the storage can be written, and warns about an open directory.</summary>
/// <remarks>
/// <para>
/// It is not part of the validation of the settings: the factory of the recorder reads them, and a check of the whole
/// server would report the same failure a second time.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container makes it.")]
internal sealed class SshRecordingStorageCheck(
	IEnumerable<SshRecordingRegistration> registrations,
	IOptionsMonitor<SshRecordingOptions> options,
	ILoggerFactory? loggerFactory = null)
	: IHostedLifecycleService
{
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A storage is a plug-in; any failure of its check fails the start.")]
	public async Task StartingAsync(CancellationToken cancellationToken)
	{
		foreach (SshRecordingRegistration registration in registrations)
		{
			SshRecordingOptions settings = options.Get(registration.OptionsName);

			if (!settings.Enabled)
			{
				continue;
			}

			ISshRecordingStorage storage = settings.Storage ?? new SshRecordingDirectory(settings.Directory!);

			try
			{
				await storage.VerifyAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
			{
				throw new OptionsValidationException(registration.OptionsName, typeof(SshRecordingOptions), [exception.Message]);
			}

			if (storage is SshRecordingDirectory directory && directory.OpenToOthers() is (string path, UnixFileMode mode))
			{
				SshRecordingLog.DirectoryOpenToOthers(
					loggerFactory?.CreateLogger("GoldBull.Ssh.Recording"), path, Convert.ToString((int)mode, 8));
			}
		}
	}

	public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StartedAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppingAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public Task StoppedAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
