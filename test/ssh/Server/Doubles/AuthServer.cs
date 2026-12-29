// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// A <see cref="ServerHost"/> with no verifier but those a test adds. Unless told otherwise every request is allowed,
/// and the lockout of a source is out of the way of tests that fail many times.
/// </summary>
internal static class AuthServer
{
	public const string USER = "alice";

	public static Task<ServerHost> StartAsync(
		CancellationToken cancellationToken,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null,
		ILoggerFactory? log = null,
		bool allowAll = true)
	{
		void Configure(ISshServerBuilder builder)
		{
			builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.LockoutFailures = 1000);

			if (allowAll)
			{
				builder.AddAuthorizationPolicy(ServerHost.OWNER, "test", new ServerHost.AllowEverything());
			}

			configure?.Invoke(builder);
		}

		return ServerHost.StartBareAsync(cancellationToken, Configure, timeProvider, log);
	}

	/// <summary>Accepts the keys of <paramref name="store"/> with the built-in verifier.</summary>
	public static ISshServerBuilder WithKeys(this ISshServerBuilder builder, ISshAuthorizedKeyStore store) =>
		builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(ServerHost.OWNER, store));

	public static ISshServerBuilder WithPasswords(this ISshServerBuilder builder, ISshPasswordVerifier passwords) =>
		builder.UsePasswordVerifier(ServerHost.OWNER, passwords);

	public static ISshServerBuilder Requiring(this ISshServerBuilder builder, ISshAuthenticationPolicy policy) =>
		builder.UseAuthenticationPolicy(ServerHost.OWNER, policy);

	public static ISshServerBuilder WithLimits(this ISshServerBuilder builder, Action<SshLimits> update) =>
		builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, update));
}
