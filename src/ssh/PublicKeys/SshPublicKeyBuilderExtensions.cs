// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Features;
using GoldBull.Ssh.Server.Accounts;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// Adds the public key subsystem to a server.
/// </summary>
/// <remarks>
/// <para>
/// Every operation acts on the authenticated user only. A user whose key carries restrictions or expires is refused the
/// subsystem, and the server's authorization decides about everyone else.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3 and 5; RFC 7076 section 3.
/// </para>
/// </remarks>
public static class SshPublicKeyBuilderExtensions
{
	/// <summary>Adds the subsystems <c>publickey</c> and <c>publickey@p6r.com</c>.</summary>
	/// <param name="scope">The channel scope.</param>
	/// <param name="owner">The assembly or package that registers them.</param>
	/// <param name="configure">Changes the settings.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshChannelsBuilder AddPublicKeySubsystem(this ISshChannelsBuilder scope, string owner, Action<SshPublicKeySubsystemOptions>? configure = null)
	{
		ArgumentNullException.ThrowIfNull(scope);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);

		string? name = scope.Name;
		OptionsBuilder<SshPublicKeySubsystemOptions> settings = scope.Services.AddOptions<SshPublicKeySubsystemOptions>(name ?? Options.DefaultName);

		if (configure is not null)
		{
			_ = settings.Configure(configure);
		}

		_ = settings.Validate(IsServable, "A limit of the public key subsystem is zero or negative.").ValidateOnStart();

		// One set of gates, so that a user's changes through the two subsystems do not cross.
		SshPublicKeyGates gates = new();
		scope.AddSubsystem(
			owner,
			SshPublicKeySubsystemNames.PUBLICKEY,
			provider => new SshPublicKeySubsystem(provider, name, SshPublicKeySubsystemNames.PUBLICKEY, 2, gates));

		_ = scope.AddSubsystem(
			owner,
			SshPublicKeySubsystemNames.PUBLICKEY_P6R,
			provider => new SshPublicKeySubsystem(provider, name, SshPublicKeySubsystemNames.PUBLICKEY_P6R, 3, gates));

		// What a server with operating system accounts runs in its own process.
		AddAccountService(scope.Services, name, SshPublicKeySubsystemNames.PUBLICKEY, 2, gates);
		AddAccountService(scope.Services, name, SshPublicKeySubsystemNames.PUBLICKEY_P6R, 3, gates);

		return scope;
	}

	private static void AddAccountService(IServiceCollection services, string? name, string subsystem, int version, SshPublicKeyGates gates)
	{
		if (name is null)
		{
			_ = services.AddSingleton<ISshAccountService>(provider => new SshPublicKeyAccountService(provider, name, subsystem, version, gates));
		}
		else
		{
			_ = services.AddKeyedSingleton<ISshAccountService>(
				name,
				(provider, _) => new SshPublicKeyAccountService(provider, name, subsystem, version, gates));
		}
	}

	private static bool IsServable(SshPublicKeySubsystemOptions options) =>
		options is { MaximumKeysPerUser: > 0, MaximumCertificatesPerUser: > 0, MaximumAttributesPerRequest: > 0, MaximumPacketLength: > 0 };
}
