// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// Adds the access policy to a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshAccessPolicyBuilderExtensions
{
	/// <summary>Adds one <see cref="SshAccessPolicy"/> as authorization, path and forwarding policy.</summary>
	/// <remarks>
	/// Registering all three together keeps a part from being decided by no policy of the application. A held request
	/// needs an approver, which <c>UseApprover</c> selects. A server does not start with a rule that cannot be read.
	/// Calling it again with the same owner and name adds further rules. Every denial, and every allowance, is in the
	/// audit trail of the server.
	/// </remarks>
	/// <param name="builder">The server builder.</param>
	/// <param name="owner">The name of the caller, under which the registrations are recorded.</param>
	/// <param name="name">The name of the policy.</param>
	/// <param name="configure">Adds the rules.</param>
	/// <returns>The same builder.</returns>
	/// <exception cref="ArgumentException">Thrown when the builder is <see langword="null"/>, or the owner or name is blank.</exception>
	public static ISshServerBuilder AddAccessPolicy(this ISshServerBuilder builder, string owner, string name, Action<SshAccessPolicyOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(configure);

		// The length keeps two pairs of names from making one key.
		string key = $"GoldBull.Ssh.Server.Policy:{builder.Name?.Length ?? -1}:{builder.Name}{name}";
		// The start of the server makes the policy, which reads the options and so validates them.
		_ = builder.Services.AddOptions<SshAccessPolicyOptions>(key).Configure(configure);
		_ = builder.Services.AddSingleton<IValidateOptions<SshAccessPolicyOptions>>(new SshAccessPolicyValidation(key));
		builder.Services.TryAddKeyedSingleton(
			key,
			static (provider, key) => new SshAccessPolicy(provider.GetRequiredService<IOptionsMonitor<SshAccessPolicyOptions>>().Get((string)key!)));

		SshAccessPolicy Policy(IServiceProvider provider) => provider.GetRequiredKeyedService<SshAccessPolicy>(key);

		_ = builder.AddAuthorizationPolicy(owner, name, Policy);
		_ = builder.AddPathPolicy(owner, name, Policy);
		_ = builder.ConfigureForwarding(forwarding => forwarding.AddForwardingPolicy(owner, name, provider =>
			Policy(provider) is { GrantsForwarding: true } policy ? policy : new SshAccessPolicyForwardingRefusals(Policy(provider))));

		return builder;
	}
}
