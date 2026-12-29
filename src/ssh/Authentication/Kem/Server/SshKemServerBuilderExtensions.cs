// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Authentication.Kem.Server;

/// <summary>
/// Turns KEM authentication on for a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// The server asks the public key verifier it uses for <c>publickey</c> whether a key may log the user in, before it
/// encapsulates and again when the response arrives, and applies the restrictions of the key as it does for
/// <c>publickey</c>. A server with no verifier and no authorized keys store accepts no key. A client needs no verb: it
/// puts a <see cref="SshKemAuthenticationMethod"/> into its credentials.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 and 4.2.
/// </para>
/// </remarks>
public static class SshKemServerBuilderExtensions
{
	private const int MOST_ATTEMPTS = 100;

	private static readonly TimeSpan LongestChallenge = TimeSpan.FromHours(1);

	/// <summary>Adds the <c>publickey-kem</c> method.</summary>
	/// <param name="builder">The server.</param>
	/// <param name="owner">The assembly or package that turns it on.</param>
	/// <param name="configure">Changes the bounds.</param>
	/// <returns><paramref name="builder"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="builder"/> or the owner is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the owner is blank.</exception>
	public static ISshServerBuilder AddKemAuthentication(
		this ISshServerBuilder builder,
		string owner,
		Action<SshKemAuthenticationOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string? name = builder.Name;
		OptionsBuilder<SshKemAuthenticationOptions> options = builder.Services.AddOptions<SshKemAuthenticationOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			options.Configure(configure);
		}

		options.Validate(IsInRange, "A setting of KEM authentication is out of range.").ValidateOnStart();
		builder.Services.TryAddSingleton<ISshKemProvider>(static _ => new SshKemProvider());

		return builder.AddAuthenticationMethod(owner, SshKemAlgorithmNames.METHOD, services => Create(services, name));
	}

	private static bool IsInRange(SshKemAuthenticationOptions settings) =>
		settings.MaximumAttempts is > 0 and <= MOST_ATTEMPTS
		&& settings.ChallengeTimeout > TimeSpan.Zero
		&& settings.ChallengeTimeout <= LongestChallenge;

	private static SshKemServerMethod Create(IServiceProvider services, string? name)
	{
		ISshKemProvider provider = (name is null ? null : services.GetKeyedService<ISshKemProvider>(name))
			?? services.GetRequiredService<ISshKemProvider>();

		if (!provider.IsSupported)
		{
			SshKemServerLog.NotOffered(services.GetService<ILoggerFactory>()?.CreateLogger(SshKemServerLog.CATEGORY));
		}

		return new SshKemServerMethod(
			provider,
			services.GetRequiredService<IOptionsMonitor<SshKemAuthenticationOptions>>().Get(name ?? Options.DefaultName),
			services.GetService<TimeProvider>() ?? TimeProvider.System);
	}
}
